using THMS.Domain.HealthCare;

namespace THMS.Data.Stores
{
    public class InMemoryHealthCareStore : IHealthCareStore
    {
        private readonly List<CareActivity> _activities = [];
        private readonly List<CareClaim> _claims = [];
        private readonly List<CarePayment> _payments = [];
        private readonly List<CareUncoveredExpense> _uncovered = [];
        private readonly List<CareReimbursementRequest> _requests = [];
        private readonly Dictionary<string, CareClaimColumnMap> _claimMaps = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<CareSite> _sites = [];

        public IReadOnlyList<CareActivity> GetActivities() => _activities.Select(Copy).ToList();

        public CareActivity? GetActivity(Guid id) =>
            _activities.Where(item => item.Id == id).Select(Copy).FirstOrDefault();

        public void SaveActivity(CareActivity activity)
        {
            Touch(activity);
            Replace(_activities, Copy(activity), item => item.Id);
        }

        public void DeleteActivity(Guid id) => _activities.RemoveAll(item => item.Id == id);

        public IReadOnlyList<CareClaim> GetClaims() => _claims.Select(Copy).ToList();

        public CareClaim? GetClaim(Guid id) =>
            _claims.Where(item => item.Id == id).Select(Copy).FirstOrDefault();

        public void SaveClaim(CareClaim claim)
        {
            Touch(claim);
            Replace(_claims, Copy(claim), item => item.Id);
        }

        public IReadOnlyList<CarePayment> GetPayments() => _payments.Select(Copy).ToList();

        public void SavePayment(CarePayment payment)
        {
            Touch(payment);
            Replace(_payments, Copy(payment), item => item.Id);
        }

        public void DeletePayment(Guid id) => _payments.RemoveAll(item => item.Id == id);

        public IReadOnlyList<CareUncoveredExpense> GetUncoveredExpenses() => _uncovered.Select(Copy).ToList();

        public void SaveUncoveredExpense(CareUncoveredExpense expense)
        {
            Touch(expense);
            Replace(_uncovered, Copy(expense), item => item.Id);
        }

        public void DeleteUncoveredExpense(Guid id) => _uncovered.RemoveAll(item => item.Id == id);

        public IReadOnlyList<CareReimbursementRequest> GetRequests() => _requests.Select(Copy).ToList();

        public CareReimbursementRequest? GetRequest(Guid id) =>
            _requests.Where(item => item.Id == id).Select(Copy).FirstOrDefault();

        public void SaveRequest(CareReimbursementRequest request)
        {
            Touch(request);
            Replace(_requests, Copy(request), item => item.Id);
        }

        public void DeleteRequest(Guid id) => _requests.RemoveAll(item => item.Id == id);

        public CareClaimColumnMap? GetClaimColumnMap(string headerKey) =>
            _claimMaps.TryGetValue(headerKey, out var map) ? Copy(map) : null;

        public void SaveClaimColumnMap(CareClaimColumnMap map) =>
            _claimMaps[map.HeaderKey] = Copy(map);

        public IReadOnlyList<CareSite> GetSites() => _sites.Select(Copy).ToList();

        public void SaveSite(CareSite site)
        {
            Touch(site);
            var copy = Copy(site);
            var index = _sites.FindIndex(item => item.Id == copy.Id);
            if (index >= 0)
                _sites[index] = copy;
            else
                _sites.Add(copy);
        }

        public void DeleteSite(Guid id) => _sites.RemoveAll(item => item.Id == id);

        private static void Touch(BaseDomainModel model)
        {
            if (model.Id == Guid.Empty)
                model.Id = Guid.NewGuid();
            model.ModifiedOn = DateTime.UtcNow;
        }

        private static void Replace<T>(List<T> items, T copy, Func<T, Guid> id) where T : BaseDomainModel
        {
            var index = items.FindIndex(item => id(item) == copy.Id);
            if (index >= 0)
                items[index] = copy;
            else
                items.Add(copy);
            FinanceDataRevision.NoteChanged();
        }

        private static CareActivity Copy(CareActivity activity) => new()
        {
            Id = activity.Id,
            CreatedOn = activity.CreatedOn,
            ModifiedOn = activity.ModifiedOn,
            PersonName = activity.PersonName,
            OccurredOn = activity.OccurredOn,
            Kind = activity.Kind,
            Description = activity.Description,
            ExpectsClaim = activity.ExpectsClaim
        };

        private static CareClaim Copy(CareClaim claim) => new()
        {
            Id = claim.Id,
            CreatedOn = claim.CreatedOn,
            ModifiedOn = claim.ModifiedOn,
            ServiceDate = claim.ServiceDate,
            Patient = claim.Patient,
            Provider = claim.Provider,
            Status = claim.Status,
            Billed = claim.Billed,
            PlanPaid = claim.PlanPaid,
            PatientResponsibility = claim.PatientResponsibility,
            ActivityId = claim.ActivityId
        };

        private static CarePayment Copy(CarePayment payment) => new()
        {
            Id = payment.Id,
            CreatedOn = payment.CreatedOn,
            ModifiedOn = payment.ModifiedOn,
            ActivityId = payment.ActivityId,
            TransactionId = payment.TransactionId,
            Amount = payment.Amount
        };

        private static CareUncoveredExpense Copy(CareUncoveredExpense expense) => new()
        {
            Id = expense.Id,
            CreatedOn = expense.CreatedOn,
            ModifiedOn = expense.ModifiedOn,
            ActivityId = expense.ActivityId,
            Description = expense.Description,
            Amount = expense.Amount
        };

        private static CareReimbursementRequest Copy(CareReimbursementRequest request) => new()
        {
            Id = request.Id,
            CreatedOn = request.CreatedOn,
            ModifiedOn = request.ModifiedOn,
            ActivityId = request.ActivityId,
            AccountId = request.AccountId,
            RequestedOn = request.RequestedOn,
            Amount = request.Amount,
            TransactionId = request.TransactionId
        };

        private static CareClaimColumnMap Copy(CareClaimColumnMap map) => new()
        {
            HeaderKey = map.HeaderKey,
            ServiceDateColumn = map.ServiceDateColumn,
            PatientColumn = map.PatientColumn,
            ProviderColumn = map.ProviderColumn,
            StatusColumn = map.StatusColumn,
            BilledColumn = map.BilledColumn,
            PlanPaidColumn = map.PlanPaidColumn,
            PatientResponsibilityColumn = map.PatientResponsibilityColumn
        };

        private static CareSite Copy(CareSite site) => new()
        {
            Id = site.Id,
            CreatedOn = site.CreatedOn,
            ModifiedOn = site.ModifiedOn,
            Kind = site.Kind,
            Name = site.Name,
            Url = site.Url
        };
    }
}
