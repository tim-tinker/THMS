using Microsoft.Data.Sqlite;
using THMS.Data.Stores.SqlTables;
using THMS.Domain.HealthCare;

namespace THMS.Data.Stores.SQLite
{
    public class SQLiteHealthCareStore : IHealthCareStore
    {
        private readonly string _connectionString;
        private readonly HealthCareTable _table = new();

        public SQLiteHealthCareStore(string databasePath)
        {
            _connectionString = $"Data Source={databasePath}";
            using var conn = Open();
            _table.InitializeSchema(conn);
        }

        public IReadOnlyList<CareActivity> GetActivities()
        {
            using var conn = Open();
            return _table.GetActivities(conn);
        }

        public CareActivity? GetActivity(Guid id)
        {
            using var conn = Open();
            return _table.GetActivity(conn, id);
        }

        public void SaveActivity(CareActivity activity)
        {
            Touch(activity);
            using var conn = Open();
            _table.UpsertActivity(conn, activity);
            FinanceDataRevision.NoteChanged();
        }

        public void DeleteActivity(Guid id)
        {
            using var conn = Open();
            _table.DeleteActivity(conn, id);
            FinanceDataRevision.NoteChanged();
        }

        public IReadOnlyList<CareClaim> GetClaims()
        {
            using var conn = Open();
            return _table.GetClaims(conn);
        }

        public CareClaim? GetClaim(Guid id)
        {
            using var conn = Open();
            return _table.GetClaim(conn, id);
        }

        public void SaveClaim(CareClaim claim)
        {
            Touch(claim);
            using var conn = Open();
            _table.UpsertClaim(conn, claim);
            FinanceDataRevision.NoteChanged();
        }

        public IReadOnlyList<CarePayment> GetPayments()
        {
            using var conn = Open();
            return _table.GetPayments(conn);
        }

        public void SavePayment(CarePayment payment)
        {
            Touch(payment);
            using var conn = Open();
            _table.UpsertPayment(conn, payment);
            FinanceDataRevision.NoteChanged();
        }

        public void DeletePayment(Guid id)
        {
            using var conn = Open();
            _table.DeletePayment(conn, id);
            FinanceDataRevision.NoteChanged();
        }

        public IReadOnlyList<CareUncoveredExpense> GetUncoveredExpenses()
        {
            using var conn = Open();
            return _table.GetUncovered(conn);
        }

        public void SaveUncoveredExpense(CareUncoveredExpense expense)
        {
            Touch(expense);
            using var conn = Open();
            _table.UpsertUncovered(conn, expense);
            FinanceDataRevision.NoteChanged();
        }

        public void DeleteUncoveredExpense(Guid id)
        {
            using var conn = Open();
            _table.DeleteUncovered(conn, id);
            FinanceDataRevision.NoteChanged();
        }

        public IReadOnlyList<CareReimbursementRequest> GetRequests()
        {
            using var conn = Open();
            return _table.GetRequests(conn);
        }

        public CareReimbursementRequest? GetRequest(Guid id)
        {
            using var conn = Open();
            return _table.GetRequest(conn, id);
        }

        public void SaveRequest(CareReimbursementRequest request)
        {
            Touch(request);
            using var conn = Open();
            _table.UpsertRequest(conn, request);
            FinanceDataRevision.NoteChanged();
        }

        public void DeleteRequest(Guid id)
        {
            using var conn = Open();
            _table.DeleteRequest(conn, id);
            FinanceDataRevision.NoteChanged();
        }

        public CareClaimColumnMap? GetClaimColumnMap(string headerKey)
        {
            using var conn = Open();
            return _table.GetClaimColumnMap(conn, headerKey);
        }

        public void SaveClaimColumnMap(CareClaimColumnMap map)
        {
            using var conn = Open();
            _table.UpsertClaimColumnMap(conn, map);
        }

        public IReadOnlyList<CareSite> GetSites()
        {
            using var conn = Open();
            return _table.GetSites(conn);
        }

        public void SaveSite(CareSite site)
        {
            Touch(site);
            using var conn = Open();
            _table.UpsertSite(conn, site);
        }

        public void DeleteSite(Guid id)
        {
            using var conn = Open();
            _table.DeleteSite(conn, id);
        }

        private static void Touch(BaseDomainModel model)
        {
            if (model.Id == Guid.Empty)
                model.Id = Guid.NewGuid();
            model.ModifiedOn = DateTime.UtcNow;
        }

        private SqliteConnection Open()
        {
            var conn = new SqliteConnection(_connectionString);
            conn.Open();
            return conn;
        }
    }
}
