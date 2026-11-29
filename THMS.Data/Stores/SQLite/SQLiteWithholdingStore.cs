using Microsoft.Data.Sqlite;
using THMS.Data.Stores.SqlTables;
using THMS.Domain.Finance.Income;
using THMS.Domain.Finance.Planning;

namespace THMS.Data.Stores.SQLite
{
    public class SQLiteWithholdingStore : IWithholdingStore
    {
        private readonly string _connectionString;
        private readonly FormW4sTable _forms = new();
        private readonly WithholdingAssumptionsTable _assumptions = new();

        public SQLiteWithholdingStore(string databasePath)
        {
            _connectionString = $"Data Source={databasePath}";
            using var conn = Open();
            _forms.InitializeSchema(conn);
            _assumptions.InitializeSchema(conn);
        }

        public void Save(FormW4 form)
        {
            ArgumentNullException.ThrowIfNull(form);
            if (form.Id == Guid.Empty)
                form.Id = Guid.NewGuid();
            form.ModifiedOn = DateTime.UtcNow;
            using var conn = Open();
            _forms.Upsert(conn, form);
            FinanceDataRevision.NoteChanged();
        }

        public FormW4? Get(Guid id)
        {
            using var conn = Open();
            return _forms.Get(conn, id);
        }

        public IReadOnlyList<FormW4> GetForms()
        {
            using var conn = Open();
            return _forms.GetAll(conn);
        }

        public void Delete(Guid id)
        {
            using var conn = Open();
            _forms.Delete(conn, id);
            FinanceDataRevision.NoteChanged();
        }

        public void Save(WithholdingAssumptions assumptions)
        {
            ArgumentNullException.ThrowIfNull(assumptions);
            using var conn = Open();
            var existing = _assumptions.Get(conn, assumptions.TaxYear);
            if (existing is not null)
                assumptions.Id = existing.Id;
            if (assumptions.Id == Guid.Empty)
                assumptions.Id = Guid.NewGuid();
            assumptions.ModifiedOn = DateTime.UtcNow;
            _assumptions.Upsert(conn, assumptions);
            FinanceDataRevision.NoteChanged();
        }

        public WithholdingAssumptions? GetAssumptions(int taxYear)
        {
            using var conn = Open();
            return _assumptions.Get(conn, taxYear);
        }

        private SqliteConnection Open()
        {
            var conn = new SqliteConnection(_connectionString);
            conn.Open();
            return conn;
        }
    }
}
