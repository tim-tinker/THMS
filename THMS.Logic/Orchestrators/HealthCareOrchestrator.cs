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

        public HealthCareScreen Load() => CareLedger.Compose(
            _store.GetActivities(),
            _store.GetClaims(),
            _store.GetPayments(),
            _store.GetUncoveredExpenses(),
            _store.GetRequests());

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

        public (int Added, int Updated) ImportClaims(string path)
        {
            var incoming = ClaimSummaryImporter.Read(path);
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

        public void LinkPayment(Guid activityId, Guid transactionId, decimal amount)
        {
            RequireActivity(activityId);
            if (transactionId == Guid.Empty)
                throw new InvalidOperationException("Choose a transaction.");
            if (amount <= 0)
                throw new InvalidOperationException("The payment amount has to be greater than zero.");
            _store.SavePayment(new CarePayment
            {
                ActivityId = activityId,
                TransactionId = transactionId,
                Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero)
            });
        }

        public void RemovePayment(Guid paymentId) => _store.DeletePayment(paymentId);

        public void AddUncoveredExpense(Guid activityId, string description, decimal amount)
        {
            RequireActivity(activityId);
            description = description.Trim();
            if (description.Length == 0)
                throw new InvalidOperationException("Description is required.");
            if (amount <= 0)
                throw new InvalidOperationException("The uncovered amount has to be greater than zero.");
            _store.SaveUncoveredExpense(new CareUncoveredExpense
            {
                ActivityId = activityId,
                Description = description,
                Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero)
            });
        }

        public void RemoveUncoveredExpense(Guid expenseId) => _store.DeleteUncoveredExpense(expenseId);

        public void RequestReimbursement(Guid activityId, Guid accountId, decimal amount)
        {
            RequireActivity(activityId);
            if (accountId == Guid.Empty)
                throw new InvalidOperationException("Choose an account.");
            amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
            if (amount <= 0)
                throw new InvalidOperationException("The request amount has to be greater than zero.");

            var ready = ReadyAmount(activityId);
            if (amount > ready)
                throw new InvalidOperationException("The request is larger than the amount ready to reimburse.");

            _store.SaveRequest(new CareReimbursementRequest
            {
                ActivityId = activityId,
                AccountId = accountId,
                Amount = amount
            });
        }

        public void Reconcile(Guid requestId, Guid transactionId)
        {
            var request = RequireRequest(requestId);
            if (transactionId == Guid.Empty)
                throw new InvalidOperationException("Choose the withdrawal.");
            request.TransactionId = transactionId;
            _store.SaveRequest(request);
        }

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
