using THMS.Domain.HealthCare;

namespace THMS.Data.Stores
{
    public interface IHealthCareStore
    {
        IReadOnlyList<CareActivity> GetActivities();
        CareActivity? GetActivity(Guid id);
        void SaveActivity(CareActivity activity);
        void DeleteActivity(Guid id);

        IReadOnlyList<CareClaim> GetClaims();
        CareClaim? GetClaim(Guid id);
        void SaveClaim(CareClaim claim);

        IReadOnlyList<CarePayment> GetPayments();
        void SavePayment(CarePayment payment);
        void DeletePayment(Guid id);

        IReadOnlyList<CareUncoveredExpense> GetUncoveredExpenses();
        void SaveUncoveredExpense(CareUncoveredExpense expense);
        void DeleteUncoveredExpense(Guid id);

        IReadOnlyList<CareReimbursementRequest> GetRequests();
        CareReimbursementRequest? GetRequest(Guid id);
        void SaveRequest(CareReimbursementRequest request);
        void DeleteRequest(Guid id);

        CareClaimColumnMap? GetClaimColumnMap(string headerKey);
        void SaveClaimColumnMap(CareClaimColumnMap map);

        IReadOnlyList<CareSite> GetSites();
        void SaveSite(CareSite site);
        void DeleteSite(Guid id);
    }
}
