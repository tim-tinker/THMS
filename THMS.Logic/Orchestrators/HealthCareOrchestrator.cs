using System.Globalization;
using THMS.Data.Stores;
using THMS.Domain.HealthCare;
using THMS.Ingestion.Importers.Finance;
using THMS.Logic.HealthCare;
using THMS.Logic.ViewModels.HealthCare;

namespace THMS.Logic.Orchestrators
{
    public class HealthCareOrchestrator
    {
        private readonly IHealthCareStore _store;

        public HealthCareOrchestrator()
            : this(new DataStoreFactory().GetHealthCareStore())
        {
        }

        public HealthCareOrchestrator(IHealthCareStore store)
        {
            _store = store;
        }

        public HealthCareScreen Load()
        {
            StoreCostsAsNegative();
            var sites = _store.GetSites()
                .OrderBy(site => site.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(site => site.Kind)
                .ToList();
            return CareLedger.Compose(
                _store.GetActivities(),
                _store.GetClaims(),
                _store.GetPayments(),
                _store.GetUncoveredExpenses(),
                _store.GetRequests(),
                sites);
        }

        public bool AlignPaymentSigns(IReadOnlyDictionary<Guid, decimal> transactionAmounts)
        {
            var changed = false;
            foreach (var payment in _store.GetPayments())
            {
                if (!transactionAmounts.TryGetValue(payment.TransactionId, out var transactionAmount) || transactionAmount == 0)
                    continue;
                var signed = transactionAmount < 0 ? -Math.Abs(payment.Amount) : Math.Abs(payment.Amount);
                if (payment.Amount == signed)
                    continue;
                payment.Amount = signed;
                _store.SavePayment(payment);
                changed = true;
            }

            return changed;
        }

        private void StoreCostsAsNegative()
        {
            foreach (var claim in _store.GetClaims())
            {
                var billed = Cost(claim.Billed);
                var planPaid = Offset(claim.PlanPaid);
                var responsibility = Cost(claim.PatientResponsibility);
                if (billed == claim.Billed && planPaid == claim.PlanPaid && responsibility == claim.PatientResponsibility)
                    continue;
                claim.Billed = billed;
                claim.PlanPaid = planPaid;
                claim.PatientResponsibility = responsibility;
                _store.SaveClaim(claim);
            }

            foreach (var expense in _store.GetUncoveredExpenses())
            {
                var amount = Cost(expense.Amount);
                if (amount == expense.Amount)
                    continue;
                expense.Amount = amount;
                _store.SaveUncoveredExpense(expense);
            }
        }

        private static decimal Cost(decimal amount) => amount > 0 ? -amount : amount;

        private static decimal Offset(decimal amount) => amount < 0 ? -amount : amount;

        public CareActivity? GetActivity(Guid id) => _store.GetActivity(id);

        public void SaveActivity(CareActivity activity)
        {
            ArgumentNullException.ThrowIfNull(activity);
            activity.PersonName = activity.PersonName.Trim();
            activity.Description = activity.Description.Trim();
            activity.OccurredOn = activity.OccurredOn.Date;
            if (activity.PersonName.Length == 0)
                throw new InvalidOperationException("Person is required.");
            if (activity.Description.Length == 0)
                throw new InvalidOperationException("Description is required.");
            _store.SaveActivity(activity);
        }

        public void DeleteActivity(Guid id)
        {
            foreach (var claim in _store.GetClaims().Where(claim => claim.ActivityId == id))
            {
                claim.ActivityId = null;
                _store.SaveClaim(claim);
            }

            foreach (var payment in _store.GetPayments().Where(payment => payment.ActivityId == id))
                _store.DeletePayment(payment.Id);
            foreach (var expense in _store.GetUncoveredExpenses().Where(expense => expense.ActivityId == id))
                _store.DeleteUncoveredExpense(expense.Id);
            foreach (var request in _store.GetRequests().Where(request => request.ActivityId == id))
                _store.DeleteRequest(request.Id);
            _store.DeleteActivity(id);
        }

        public void SetExpectsClaim(Guid activityId, bool expectsClaim)
        {
            var activity = RequireActivity(activityId);
            activity.ExpectsClaim = expectsClaim;
            _store.SaveActivity(activity);
        }

        public CareClaimSheet ReadClaimFile(string path) => ClaimSummaryImporter.ReadSheet(path);

        public CareClaimColumnMap? GetClaimColumnMap(IReadOnlyList<string> headers) =>
            _store.GetClaimColumnMap(CareClaimColumnMapping.HeaderKey(headers));

        public CareClaimColumnMap SuggestClaimColumnMap(IReadOnlyList<string> headers) =>
            CareClaimColumnMapping.Suggest(headers);

        public void SaveClaimColumnMap(CareClaimColumnMap map)
        {
            if (string.IsNullOrWhiteSpace(map.HeaderKey))
                throw new InvalidOperationException("The file headings are missing.");
            _store.SaveClaimColumnMap(map);
        }

        public (int Added, int Updated) ImportClaims(string path) =>
            ImportParsed(ClaimSummaryImporter.Read(path));

        public (int Added, int Updated) ImportClaims(CareClaimSheet sheet, CareClaimColumnMap map) =>
            ImportParsed(ClaimSummaryImporter.Apply(sheet, map));

        private (int Added, int Updated) ImportParsed(IReadOnlyList<CareClaim> incoming)
        {
            var existing = _store.GetClaims().ToDictionary(MatchKey);
            var added = 0;
            var updated = 0;
            foreach (var claim in incoming)
            {
                var key = MatchKey(claim);
                if (!existing.TryGetValue(key, out var match))
                {
                    _store.SaveClaim(claim);
                    existing[key] = claim;
                    added++;
                    continue;
                }

                match.Status = claim.Status;
                match.PlanPaid = claim.PlanPaid;
                match.PatientResponsibility = claim.PatientResponsibility;
                _store.SaveClaim(match);
                updated++;
            }

            return (added, updated);
        }

        public Guid AddClaim(
            Guid activityId,
            DateTime serviceDate,
            string patient,
            string provider,
            string status,
            decimal billed,
            decimal planPaid,
            decimal patientResponsibility)
        {
            RequireActivity(activityId);
            patient = (patient ?? "").Trim();
            provider = (provider ?? "").Trim();
            status = (status ?? "").Trim();
            if (patient.Length == 0)
                throw new InvalidOperationException("Patient is required.");
            if (provider.Length == 0)
                throw new InvalidOperationException("Provider is required.");
            var claim = new CareClaim
            {
                ActivityId = activityId,
                ServiceDate = serviceDate.Date,
                Patient = patient,
                Provider = provider,
                Status = status.Length == 0 ? "Processed" : status,
                Billed = Cost(billed),
                PlanPaid = Offset(planPaid),
                PatientResponsibility = Cost(patientResponsibility)
            };
            _store.SaveClaim(claim);
            return claim.Id;
        }

        public void SaveSite(CareSite site)
        {
            ArgumentNullException.ThrowIfNull(site);
            site.Name = (site.Name ?? "").Trim();
            site.Url = (site.Url ?? "").Trim();
            if (site.Name.Length == 0)
                throw new InvalidOperationException("Name is required.");
            _store.SaveSite(site);
        }

        public void DeleteSite(Guid id) => _store.DeleteSite(id);

        public void LinkClaim(Guid claimId, Guid activityId)
        {
            RequireActivity(activityId);
            var claim = RequireClaim(claimId);
            claim.ActivityId = activityId;
            _store.SaveClaim(claim);
        }

        public void UnlinkClaim(Guid claimId)
        {
            var claim = RequireClaim(claimId);
            claim.ActivityId = null;
            _store.SaveClaim(claim);
        }

        public void LinkPayment(Guid activityId, Guid transactionId, decimal amount, decimal transactionAmount)
        {
            RequireActivity(activityId);
            if (transactionId == Guid.Empty)
                throw new InvalidOperationException("Choose a transaction.");
            amount = CarePaymentAllocation.Cents(amount);
            if (amount == 0)
                throw new InvalidOperationException("The payment amount cannot be zero.");
            var others = AppliedByOthers(transactionId, exceptPaymentId: null);
            EnsureWithinCharge(amount, transactionAmount, others);
            _store.SavePayment(new CarePayment
            {
                ActivityId = activityId,
                TransactionId = transactionId,
                Amount = amount
            });
        }

        public void UpdatePaymentAmount(Guid paymentId, decimal amount, decimal? transactionAmount = null)
        {
            var payment = _store.GetPayments().FirstOrDefault(item => item.Id == paymentId)
                ?? throw new InvalidOperationException("That payment is no longer here.");
            amount = CarePaymentAllocation.Cents(amount);
            if (amount == 0)
                throw new InvalidOperationException("The payment amount cannot be zero.");
            if (transactionAmount is decimal charge)
                EnsureWithinCharge(amount, charge, AppliedByOthers(payment.TransactionId, payment.Id));
            payment.Amount = amount;
            _store.SavePayment(payment);
        }

        public IReadOnlyList<CareOverAppliedPayment> OverAppliedPayments(
            DateTime from,
            DateTime through,
            Func<Guid, decimal?> transactionAmount)
        {
            var start = from.Date;
            var end = through.Date;
            if (end < start)
                (start, end) = (end, start);
            var activities = _store.GetActivities().ToDictionary(activity => activity.Id);
            var inRange = activities.Values
                .Where(activity => activity.OccurredOn.Date >= start && activity.OccurredOn.Date <= end)
                .Select(activity => activity.Id)
                .ToHashSet();
            var payments = _store.GetPayments();
            var transactionIds = payments
                .Where(payment => inRange.Contains(payment.ActivityId))
                .Select(payment => payment.TransactionId)
                .Distinct();
            var problems = new List<CareOverAppliedPayment>();
            foreach (var transactionId in transactionIds)
            {
                if (transactionAmount(transactionId) is not decimal charge)
                    continue;
                var links = payments.Where(payment => payment.TransactionId == transactionId).ToList();
                var applied = CarePaymentAllocation.Cents(links.Sum(payment => payment.Amount));
                if (!CarePaymentAllocation.Exceeds(applied, charge))
                    continue;
                var names = links
                    .Select(payment => activities.TryGetValue(payment.ActivityId, out var activity) ? activity : null)
                    .Where(activity => activity is not null)
                    .DistinctBy(activity => activity!.Id)
                    .OrderBy(activity => activity!.OccurredOn)
                    .ThenBy(activity => activity!.Description, StringComparer.OrdinalIgnoreCase)
                    .Select(activity => $"{activity!.PersonName} {activity.Description} ({activity.OccurredOn:d})")
                    .ToList();
                problems.Add(new CareOverAppliedPayment
                {
                    TransactionId = transactionId,
                    TransactionAmount = CarePaymentAllocation.Cents(charge),
                    Applied = applied,
                    Activities = names
                });
            }

            return problems
                .OrderBy(problem => problem.Activities.FirstOrDefault(), StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public void RemovePayment(Guid paymentId) => _store.DeletePayment(paymentId);

        public void AddUncoveredExpense(Guid activityId, string description, decimal amount)
        {
            RequireActivity(activityId);
            description = description.Trim();
            if (description.Length == 0)
                throw new InvalidOperationException("Description is required.");
            amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
            if (amount == 0)
                throw new InvalidOperationException("The uncovered amount cannot be zero.");
            if (amount > 0)
                amount = -amount;
            _store.SaveUncoveredExpense(new CareUncoveredExpense
            {
                ActivityId = activityId,
                Description = description,
                Amount = amount
            });
        }

        public void RemoveUncoveredExpense(Guid expenseId) => _store.DeleteUncoveredExpense(expenseId);

        public Guid RequestReimbursement(Guid activityId, Guid accountId, decimal amount, DateTime requestedOn)
        {
            RequireActivity(activityId);
            if (accountId == Guid.Empty)
                throw new InvalidOperationException("Choose an account.");
            amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
            if (amount <= 0)
                throw new InvalidOperationException("The request amount has to be greater than zero.");
            if (requestedOn == default)
                requestedOn = DateTime.Today;

            var ready = ReadyAmount(activityId);
            if (amount > ready)
                throw new InvalidOperationException("The request is larger than the amount ready to reimburse.");

            var request = new CareReimbursementRequest
            {
                ActivityId = activityId,
                AccountId = accountId,
                Amount = amount,
                RequestedOn = requestedOn.Date
            };
            _store.SaveRequest(request);
            return request.Id;
        }

        public void Reconcile(Guid requestId, Guid transactionId, decimal depositAmount)
        {
            var request = RequireRequest(requestId);
            if (transactionId == Guid.Empty || depositAmount <= 0)
                throw new InvalidOperationException("Choose the deposit.");
            var room = Unaccounted(transactionId, depositAmount, request.Id);
            if (request.Amount > room)
                throw new InvalidOperationException($"Only {room:c2} of this deposit is still unaccounted for.");
            request.TransactionId = transactionId;
            _store.SaveRequest(request);
        }

        public Guid ApplyUnaccounted(Guid transactionId, Guid activityId, decimal amount, decimal depositAmount)
        {
            RequireActivity(activityId);
            if (transactionId == Guid.Empty || depositAmount <= 0)
                throw new InvalidOperationException("Choose the deposit.");
            amount = CarePaymentAllocation.Cents(amount);
            if (amount <= 0)
                throw new InvalidOperationException("The amount has to be greater than zero.");
            var linked = _store.GetRequests().Where(request => request.TransactionId == transactionId).ToList();
            if (linked.Count == 0)
                throw new InvalidOperationException("That deposit is not a reimbursement yet.");
            var room = Unaccounted(transactionId, depositAmount, exceptRequestId: null);
            if (amount > room)
                throw new InvalidOperationException($"Only {room:c2} of this deposit is still unaccounted for.");
            var ready = ReadyAmount(activityId);
            if (amount > ready)
                throw new InvalidOperationException("The amount is larger than what that activity has ready to reimburse.");

            var request = new CareReimbursementRequest
            {
                ActivityId = activityId,
                AccountId = linked[0].AccountId,
                Amount = amount,
                RequestedOn = DateTime.Today,
                TransactionId = transactionId
            };
            _store.SaveRequest(request);
            return request.Id;
        }

        public IReadOnlyList<CareReimbursementRecord> ReimbursementDeposits(Func<Guid, CareDeposit?> deposit) =>
            CareLedger.Deposits(
                _store.GetActivities(),
                _store.GetClaims(),
                _store.GetPayments(),
                _store.GetUncoveredExpenses(),
                _store.GetRequests(),
                deposit);

        public void RemoveRequest(Guid requestId) => _store.DeleteRequest(requestId);

        public decimal ReadyAmount(Guid activityId)
        {
            var activity = RequireActivity(activityId);
            return CareLedger.Evaluate(
                    activity,
                    _store.GetClaims(),
                    _store.GetPayments(),
                    _store.GetUncoveredExpenses(),
                    _store.GetRequests())
                .Where(row => row.Kind == CareQueueKind.ReadyToReimburse)
                .Sum(row => row.Amount);
        }

        private decimal Unaccounted(Guid transactionId, decimal depositAmount, Guid? exceptRequestId)
        {
            var assigned = CarePaymentAllocation.Cents(_store.GetRequests()
                .Where(request => request.TransactionId == transactionId && request.Id != exceptRequestId)
                .Sum(request => request.Amount));
            return CarePaymentAllocation.Spendable(depositAmount, assigned);
        }

        private decimal AppliedByOthers(Guid transactionId, Guid? exceptPaymentId) =>
            CarePaymentAllocation.Cents(_store.GetPayments()
                .Where(payment => payment.TransactionId == transactionId && payment.Id != exceptPaymentId)
                .Sum(payment => payment.Amount));

        private static void EnsureWithinCharge(decimal amount, decimal transactionAmount, decimal appliedByOthers)
        {
            if (CarePaymentAllocation.Fits(amount, transactionAmount, appliedByOthers))
                return;
            var left = CarePaymentAllocation.Spendable(transactionAmount, appliedByOthers);
            throw new InvalidOperationException($"Only {left:c2} of this charge is left to apply.");
        }

        private CareActivity RequireActivity(Guid id) =>
            _store.GetActivity(id) ?? throw new InvalidOperationException("That activity is no longer here.");

        private CareClaim RequireClaim(Guid id) =>
            _store.GetClaim(id) ?? throw new InvalidOperationException("That claim is no longer here.");

        private CareReimbursementRequest RequireRequest(Guid id) =>
            _store.GetRequest(id) ?? throw new InvalidOperationException("That request is no longer here.");

        private static string MatchKey(CareClaim claim) => string.Join(
            '|',
            claim.Patient.Trim().ToUpperInvariant(),
            claim.ServiceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            claim.Provider.Trim().ToUpperInvariant(),
            claim.Billed.ToString("0.00", CultureInfo.InvariantCulture));
    }
}
