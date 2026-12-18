using Microsoft.Data.Sqlite;
using THMS.Domain.HealthCare;

namespace THMS.Data.Stores.SqlTables
{
    public class HealthCareTable
    {
        public void InitializeSchema(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS CareActivity (
                    Id TEXT PRIMARY KEY,
                    PersonName TEXT NOT NULL,
                    OccurredOn TEXT NOT NULL,
                    Kind INTEGER NOT NULL,
                    Description TEXT NOT NULL,
                    ExpectsClaim INTEGER NOT NULL,
                    CreatedOn TEXT NOT NULL,
                    ModifiedOn TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS CareClaim (
                    Id TEXT PRIMARY KEY,
                    ServiceDate TEXT NOT NULL,
                    Patient TEXT NOT NULL,
                    Provider TEXT NOT NULL,
                    Status TEXT NOT NULL,
                    Billed REAL NOT NULL,
                    PlanPaid REAL NOT NULL,
                    PatientResponsibility REAL NOT NULL,
                    ActivityId TEXT,
                    CreatedOn TEXT NOT NULL,
                    ModifiedOn TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS CarePayment (
                    Id TEXT PRIMARY KEY,
                    ActivityId TEXT NOT NULL,
                    TransactionId TEXT NOT NULL,
                    Amount REAL NOT NULL,
                    CreatedOn TEXT NOT NULL,
                    ModifiedOn TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS CareUncoveredExpense (
                    Id TEXT PRIMARY KEY,
                    ActivityId TEXT NOT NULL,
                    Description TEXT NOT NULL,
                    Amount REAL NOT NULL,
                    CreatedOn TEXT NOT NULL,
                    ModifiedOn TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS CareReimbursementRequest (
                    Id TEXT PRIMARY KEY,
                    ActivityId TEXT NOT NULL,
                    AccountId TEXT NOT NULL,
                    Amount REAL NOT NULL,
                    RequestedOn TEXT NOT NULL,
                    TransactionId TEXT,
                    CreatedOn TEXT NOT NULL,
                    ModifiedOn TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS CareSite (
                    Id TEXT PRIMARY KEY,
                    Kind INTEGER NOT NULL,
                    Name TEXT NOT NULL,
                    Url TEXT NOT NULL,
                    CreatedOn TEXT NOT NULL,
                    ModifiedOn TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS CareClaimColumnMap (
                    HeaderKey TEXT PRIMARY KEY,
                    ServiceDateColumn TEXT NOT NULL,
                    PatientColumn TEXT NOT NULL,
                    ProviderColumn TEXT NOT NULL,
                    StatusColumn TEXT NOT NULL,
                    BilledColumn TEXT NOT NULL,
                    PlanPaidColumn TEXT NOT NULL,
                    PatientResponsibilityColumn TEXT NOT NULL
                );";
            cmd.ExecuteNonQuery();
            DropColumnIfExists(conn, "CareClaim", "InsurerBalance");
            DropColumnIfExists(conn, "CareClaim", "InsurerPayments");
            SqliteSchema.EnsureColumn(conn, "CareReimbursementRequest", "RequestedOn", "TEXT");
            BackfillRequestedOn(conn);
        }

        private static void BackfillRequestedOn(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                UPDATE CareReimbursementRequest
                SET RequestedOn = CreatedOn
                WHERE RequestedOn IS NULL OR RequestedOn = '';";
            cmd.ExecuteNonQuery();
        }

        private static void DropColumnIfExists(SqliteConnection conn, string tableName, string columnName)
        {
            using var info = conn.CreateCommand();
            info.CommandText = $"PRAGMA table_info({tableName});";
            var exists = false;
            using (var reader = info.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
            }

            if (!exists)
                return;

            using var alter = conn.CreateCommand();
            alter.CommandText = $"ALTER TABLE {tableName} DROP COLUMN {columnName};";
            alter.ExecuteNonQuery();
        }

        public void UpsertActivity(SqliteConnection conn, CareActivity activity) => Execute(conn, @"
            INSERT INTO CareActivity (Id, PersonName, OccurredOn, Kind, Description, ExpectsClaim, CreatedOn, ModifiedOn)
            VALUES (@Id, @PersonName, @OccurredOn, @Kind, @Description, @ExpectsClaim, @CreatedOn, @ModifiedOn)
            ON CONFLICT(Id) DO UPDATE SET
                PersonName = excluded.PersonName,
                OccurredOn = excluded.OccurredOn,
                Kind = excluded.Kind,
                Description = excluded.Description,
                ExpectsClaim = excluded.ExpectsClaim,
                ModifiedOn = excluded.ModifiedOn;",
            cmd =>
            {
                Id(cmd, activity);
                cmd.Parameters.AddWithValue("@PersonName", activity.PersonName);
                cmd.Parameters.AddWithValue("@OccurredOn", activity.OccurredOn);
                cmd.Parameters.AddWithValue("@Kind", (int)activity.Kind);
                cmd.Parameters.AddWithValue("@Description", activity.Description);
                cmd.Parameters.AddWithValue("@ExpectsClaim", activity.ExpectsClaim ? 1 : 0);
                Stamps(cmd, activity);
            });

        public CareActivity? GetActivity(SqliteConnection conn, Guid id)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Id, PersonName, OccurredOn, Kind, Description, ExpectsClaim, CreatedOn, ModifiedOn FROM CareActivity WHERE Id = @Id;";
            cmd.Parameters.AddWithValue("@Id", id.ToString());
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? ReadActivity(reader) : null;
        }

        public List<CareActivity> GetActivities(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Id, PersonName, OccurredOn, Kind, Description, ExpectsClaim, CreatedOn, ModifiedOn FROM CareActivity;";
            var items = new List<CareActivity>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                items.Add(ReadActivity(reader));
            return items;
        }

        public void DeleteActivity(SqliteConnection conn, Guid id) =>
            Execute(conn, "DELETE FROM CareActivity WHERE Id = @Id;", cmd => cmd.Parameters.AddWithValue("@Id", id.ToString()));

        public void UpsertClaim(SqliteConnection conn, CareClaim claim) => Execute(conn, @"
            INSERT INTO CareClaim (
                Id, ServiceDate, Patient, Provider, Status, Billed, PlanPaid, PatientResponsibility,
                ActivityId, CreatedOn, ModifiedOn)
            VALUES (
                @Id, @ServiceDate, @Patient, @Provider, @Status, @Billed, @PlanPaid, @PatientResponsibility,
                @ActivityId, @CreatedOn, @ModifiedOn)
            ON CONFLICT(Id) DO UPDATE SET
                ServiceDate = excluded.ServiceDate,
                Patient = excluded.Patient,
                Provider = excluded.Provider,
                Status = excluded.Status,
                Billed = excluded.Billed,
                PlanPaid = excluded.PlanPaid,
                PatientResponsibility = excluded.PatientResponsibility,
                ActivityId = excluded.ActivityId,
                ModifiedOn = excluded.ModifiedOn;",
            cmd =>
            {
                Id(cmd, claim);
                cmd.Parameters.AddWithValue("@ServiceDate", claim.ServiceDate);
                cmd.Parameters.AddWithValue("@Patient", claim.Patient);
                cmd.Parameters.AddWithValue("@Provider", claim.Provider);
                cmd.Parameters.AddWithValue("@Status", claim.Status);
                cmd.Parameters.AddWithValue("@Billed", claim.Billed);
                cmd.Parameters.AddWithValue("@PlanPaid", claim.PlanPaid);
                cmd.Parameters.AddWithValue("@PatientResponsibility", claim.PatientResponsibility);
                cmd.Parameters.AddWithValue("@ActivityId", claim.ActivityId is Guid activityId ? activityId.ToString() : DBNull.Value);
                Stamps(cmd, claim);
            });

        public CareClaim? GetClaim(SqliteConnection conn, Guid id)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT Id, ServiceDate, Patient, Provider, Status, Billed, PlanPaid, PatientResponsibility,
                       ActivityId, CreatedOn, ModifiedOn
                FROM CareClaim WHERE Id = @Id;";
            cmd.Parameters.AddWithValue("@Id", id.ToString());
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? ReadClaim(reader) : null;
        }

        public List<CareClaim> GetClaims(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT Id, ServiceDate, Patient, Provider, Status, Billed, PlanPaid, PatientResponsibility,
                       ActivityId, CreatedOn, ModifiedOn
                FROM CareClaim;";
            var items = new List<CareClaim>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                items.Add(ReadClaim(reader));
            return items;
        }

        public void UpsertPayment(SqliteConnection conn, CarePayment payment) => Execute(conn, @"
            INSERT INTO CarePayment (Id, ActivityId, TransactionId, Amount, CreatedOn, ModifiedOn)
            VALUES (@Id, @ActivityId, @TransactionId, @Amount, @CreatedOn, @ModifiedOn)
            ON CONFLICT(Id) DO UPDATE SET
                ActivityId = excluded.ActivityId,
                TransactionId = excluded.TransactionId,
                Amount = excluded.Amount,
                ModifiedOn = excluded.ModifiedOn;",
            cmd =>
            {
                Id(cmd, payment);
                cmd.Parameters.AddWithValue("@ActivityId", payment.ActivityId.ToString());
                cmd.Parameters.AddWithValue("@TransactionId", payment.TransactionId.ToString());
                cmd.Parameters.AddWithValue("@Amount", payment.Amount);
                Stamps(cmd, payment);
            });

        public List<CarePayment> GetPayments(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Id, ActivityId, TransactionId, Amount, CreatedOn, ModifiedOn FROM CarePayment;";
            var items = new List<CarePayment>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                items.Add(ReadPayment(reader));
            return items;
        }

        public void DeletePayment(SqliteConnection conn, Guid id) =>
            Execute(conn, "DELETE FROM CarePayment WHERE Id = @Id;", cmd => cmd.Parameters.AddWithValue("@Id", id.ToString()));

        public void UpsertUncovered(SqliteConnection conn, CareUncoveredExpense expense) => Execute(conn, @"
            INSERT INTO CareUncoveredExpense (Id, ActivityId, Description, Amount, CreatedOn, ModifiedOn)
            VALUES (@Id, @ActivityId, @Description, @Amount, @CreatedOn, @ModifiedOn)
            ON CONFLICT(Id) DO UPDATE SET
                ActivityId = excluded.ActivityId,
                Description = excluded.Description,
                Amount = excluded.Amount,
                ModifiedOn = excluded.ModifiedOn;",
            cmd =>
            {
                Id(cmd, expense);
                cmd.Parameters.AddWithValue("@ActivityId", expense.ActivityId.ToString());
                cmd.Parameters.AddWithValue("@Description", expense.Description);
                cmd.Parameters.AddWithValue("@Amount", expense.Amount);
                Stamps(cmd, expense);
            });

        public List<CareUncoveredExpense> GetUncovered(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Id, ActivityId, Description, Amount, CreatedOn, ModifiedOn FROM CareUncoveredExpense;";
            var items = new List<CareUncoveredExpense>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                items.Add(ReadUncovered(reader));
            return items;
        }

        public void DeleteUncovered(SqliteConnection conn, Guid id) =>
            Execute(conn, "DELETE FROM CareUncoveredExpense WHERE Id = @Id;", cmd => cmd.Parameters.AddWithValue("@Id", id.ToString()));

        public void UpsertRequest(SqliteConnection conn, CareReimbursementRequest request) => Execute(conn, @"
            INSERT INTO CareReimbursementRequest (Id, ActivityId, AccountId, Amount, RequestedOn, TransactionId, CreatedOn, ModifiedOn)
            VALUES (@Id, @ActivityId, @AccountId, @Amount, @RequestedOn, @TransactionId, @CreatedOn, @ModifiedOn)
            ON CONFLICT(Id) DO UPDATE SET
                ActivityId = excluded.ActivityId,
                AccountId = excluded.AccountId,
                Amount = excluded.Amount,
                RequestedOn = excluded.RequestedOn,
                TransactionId = excluded.TransactionId,
                ModifiedOn = excluded.ModifiedOn;",
            cmd =>
            {
                Id(cmd, request);
                cmd.Parameters.AddWithValue("@ActivityId", request.ActivityId.ToString());
                cmd.Parameters.AddWithValue("@AccountId", request.AccountId.ToString());
                cmd.Parameters.AddWithValue("@Amount", request.Amount);
                cmd.Parameters.AddWithValue("@RequestedOn", request.RequestedOn);
                cmd.Parameters.AddWithValue("@TransactionId", request.TransactionId is Guid transactionId ? transactionId.ToString() : DBNull.Value);
                Stamps(cmd, request);
            });

        public CareReimbursementRequest? GetRequest(SqliteConnection conn, Guid id)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Id, ActivityId, AccountId, Amount, RequestedOn, TransactionId, CreatedOn, ModifiedOn FROM CareReimbursementRequest WHERE Id = @Id;";
            cmd.Parameters.AddWithValue("@Id", id.ToString());
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? ReadRequest(reader) : null;
        }

        public List<CareReimbursementRequest> GetRequests(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Id, ActivityId, AccountId, Amount, RequestedOn, TransactionId, CreatedOn, ModifiedOn FROM CareReimbursementRequest;";
            var items = new List<CareReimbursementRequest>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                items.Add(ReadRequest(reader));
            return items;
        }

        public void DeleteRequest(SqliteConnection conn, Guid id) =>
            Execute(conn, "DELETE FROM CareReimbursementRequest WHERE Id = @Id;", cmd => cmd.Parameters.AddWithValue("@Id", id.ToString()));

        public void UpsertClaimColumnMap(SqliteConnection conn, CareClaimColumnMap map) => Execute(conn, @"
            INSERT INTO CareClaimColumnMap (
                HeaderKey, ServiceDateColumn, PatientColumn, ProviderColumn, StatusColumn,
                BilledColumn, PlanPaidColumn, PatientResponsibilityColumn)
            VALUES (
                @HeaderKey, @ServiceDateColumn, @PatientColumn, @ProviderColumn, @StatusColumn,
                @BilledColumn, @PlanPaidColumn, @PatientResponsibilityColumn)
            ON CONFLICT(HeaderKey) DO UPDATE SET
                ServiceDateColumn = excluded.ServiceDateColumn,
                PatientColumn = excluded.PatientColumn,
                ProviderColumn = excluded.ProviderColumn,
                StatusColumn = excluded.StatusColumn,
                BilledColumn = excluded.BilledColumn,
                PlanPaidColumn = excluded.PlanPaidColumn,
                PatientResponsibilityColumn = excluded.PatientResponsibilityColumn;",
            cmd =>
            {
                cmd.Parameters.AddWithValue("@HeaderKey", map.HeaderKey);
                cmd.Parameters.AddWithValue("@ServiceDateColumn", map.ServiceDateColumn);
                cmd.Parameters.AddWithValue("@PatientColumn", map.PatientColumn);
                cmd.Parameters.AddWithValue("@ProviderColumn", map.ProviderColumn);
                cmd.Parameters.AddWithValue("@StatusColumn", map.StatusColumn);
                cmd.Parameters.AddWithValue("@BilledColumn", map.BilledColumn);
                cmd.Parameters.AddWithValue("@PlanPaidColumn", map.PlanPaidColumn);
                cmd.Parameters.AddWithValue("@PatientResponsibilityColumn", map.PatientResponsibilityColumn);
            });

        public CareClaimColumnMap? GetClaimColumnMap(SqliteConnection conn, string headerKey)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT HeaderKey, ServiceDateColumn, PatientColumn, ProviderColumn, StatusColumn,
                       BilledColumn, PlanPaidColumn, PatientResponsibilityColumn
                FROM CareClaimColumnMap WHERE HeaderKey = @HeaderKey;";
            cmd.Parameters.AddWithValue("@HeaderKey", headerKey);
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? ReadClaimColumnMap(reader) : null;
        }

        public void UpsertSite(SqliteConnection conn, CareSite site) => Execute(conn, @"
            INSERT INTO CareSite (Id, Kind, Name, Url, CreatedOn, ModifiedOn)
            VALUES (@Id, @Kind, @Name, @Url, @CreatedOn, @ModifiedOn)
            ON CONFLICT(Id) DO UPDATE SET
                Kind = excluded.Kind,
                Name = excluded.Name,
                Url = excluded.Url,
                ModifiedOn = excluded.ModifiedOn;",
            cmd =>
            {
                Id(cmd, site);
                cmd.Parameters.AddWithValue("@Kind", (int)site.Kind);
                cmd.Parameters.AddWithValue("@Name", site.Name);
                cmd.Parameters.AddWithValue("@Url", site.Url);
                Stamps(cmd, site);
            });

        public List<CareSite> GetSites(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Id, Kind, Name, Url, CreatedOn, ModifiedOn FROM CareSite;";
            var items = new List<CareSite>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                items.Add(ReadSite(reader));
            return items;
        }

        public void DeleteSite(SqliteConnection conn, Guid id) =>
            Execute(conn, "DELETE FROM CareSite WHERE Id = @Id;", cmd => cmd.Parameters.AddWithValue("@Id", id.ToString()));

        private static CareSite ReadSite(SqliteDataReader reader) => new()
        {
            Id = Guid.Parse(reader.GetString(0)),
            Kind = Enum.IsDefined(typeof(CareSiteKind), reader.GetInt32(1))
                ? (CareSiteKind)reader.GetInt32(1)
                : CareSiteKind.Insurance,
            Name = reader.GetString(2),
            Url = reader.GetString(3),
            CreatedOn = reader.GetDateTime(4),
            ModifiedOn = reader.GetDateTime(5)
        };

        private static CareClaimColumnMap ReadClaimColumnMap(SqliteDataReader reader) => new()
        {
            HeaderKey = reader.GetString(0),
            ServiceDateColumn = reader.GetString(1),
            PatientColumn = reader.GetString(2),
            ProviderColumn = reader.GetString(3),
            StatusColumn = reader.GetString(4),
            BilledColumn = reader.GetString(5),
            PlanPaidColumn = reader.GetString(6),
            PatientResponsibilityColumn = reader.GetString(7)
        };

        private static CareActivity ReadActivity(SqliteDataReader reader) => new()
        {
            Id = Guid.Parse(reader.GetString(0)),
            PersonName = reader.GetString(1),
            OccurredOn = reader.GetDateTime(2),
            Kind = Enum.IsDefined(typeof(CareActivityKind), reader.GetInt32(3))
                ? (CareActivityKind)reader.GetInt32(3)
                : CareActivityKind.Medical,
            Description = reader.GetString(4),
            ExpectsClaim = reader.GetInt32(5) != 0,
            CreatedOn = reader.GetDateTime(6),
            ModifiedOn = reader.GetDateTime(7)
        };

        private static CareClaim ReadClaim(SqliteDataReader reader) => new()
        {
            Id = Guid.Parse(reader.GetString(0)),
            ServiceDate = reader.GetDateTime(1),
            Patient = reader.GetString(2),
            Provider = reader.GetString(3),
            Status = reader.GetString(4),
            Billed = Money(reader, 5),
            PlanPaid = Money(reader, 6),
            PatientResponsibility = Money(reader, 7),
            ActivityId = reader.IsDBNull(8) || !Guid.TryParse(reader.GetString(8), out var activityId) ? null : activityId,
            CreatedOn = reader.GetDateTime(9),
            ModifiedOn = reader.GetDateTime(10)
        };

        private static CarePayment ReadPayment(SqliteDataReader reader) => new()
        {
            Id = Guid.Parse(reader.GetString(0)),
            ActivityId = Guid.Parse(reader.GetString(1)),
            TransactionId = Guid.Parse(reader.GetString(2)),
            Amount = Money(reader, 3),
            CreatedOn = reader.GetDateTime(4),
            ModifiedOn = reader.GetDateTime(5)
        };

        private static CareUncoveredExpense ReadUncovered(SqliteDataReader reader) => new()
        {
            Id = Guid.Parse(reader.GetString(0)),
            ActivityId = Guid.Parse(reader.GetString(1)),
            Description = reader.GetString(2),
            Amount = Money(reader, 3),
            CreatedOn = reader.GetDateTime(4),
            ModifiedOn = reader.GetDateTime(5)
        };

        private static CareReimbursementRequest ReadRequest(SqliteDataReader reader) => new()
        {
            Id = Guid.Parse(reader.GetString(0)),
            ActivityId = Guid.Parse(reader.GetString(1)),
            AccountId = Guid.Parse(reader.GetString(2)),
            Amount = Money(reader, 3),
            RequestedOn = reader.IsDBNull(4) ? reader.GetDateTime(6).Date : reader.GetDateTime(4).Date,
            TransactionId = reader.IsDBNull(5) || !Guid.TryParse(reader.GetString(5), out var transactionId) ? null : transactionId,
            CreatedOn = reader.GetDateTime(6),
            ModifiedOn = reader.GetDateTime(7)
        };

        private static decimal Money(SqliteDataReader reader, int ordinal) =>
            (decimal)(double)reader.GetDouble(ordinal);

        private static void Execute(SqliteConnection conn, string sql, Action<SqliteCommand> bind)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            bind(cmd);
            cmd.ExecuteNonQuery();
        }

        private static void Id(SqliteCommand cmd, BaseDomainModel model) =>
            cmd.Parameters.AddWithValue("@Id", model.Id.ToString());

        private static void Stamps(SqliteCommand cmd, BaseDomainModel model)
        {
            cmd.Parameters.AddWithValue("@CreatedOn", model.CreatedOn);
            cmd.Parameters.AddWithValue("@ModifiedOn", model.ModifiedOn);
        }
    }
}
