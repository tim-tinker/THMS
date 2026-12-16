using Microsoft.Data.Sqlite;
using THMS.Domain.Finance.Accounts;

namespace THMS.Data.Stores.SqlTables
{
    public class MortgageAccountTable
    {
        public void InitializeSchema(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS MortgageAccounts (
                    AccountId TEXT PRIMARY KEY,
                    Principal REAL NOT NULL,
                    InterestRate REAL NOT NULL,
                    TermMonths INTEGER NOT NULL,
                    NextPaymentDate TEXT NOT NULL,
                    SecuredAssetId TEXT
                );";
            cmd.ExecuteNonQuery();
            EnsureColumn(conn, "SecuredAssetId", "TEXT");
            EnsureColumn(conn, "EscrowBalance", "REAL NOT NULL DEFAULT 0");
        }

        public void Upsert(SqliteConnection conn, MortgageAccount account)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO MortgageAccounts
                (AccountId, Principal, InterestRate, TermMonths, NextPaymentDate, SecuredAssetId, EscrowBalance)
                VALUES
                (@AccountId, @Principal, @InterestRate, @TermMonths, @NextPaymentDate, @SecuredAssetId, @EscrowBalance)
                ON CONFLICT(AccountId) DO UPDATE SET
                    Principal = excluded.Principal,
                    InterestRate = excluded.InterestRate,
                    TermMonths = excluded.TermMonths,
                    NextPaymentDate = excluded.NextPaymentDate,
                    SecuredAssetId = excluded.SecuredAssetId,
                    EscrowBalance = excluded.EscrowBalance;";

            cmd.Parameters.AddWithValue("@AccountId", account.Id.ToString());
            cmd.Parameters.AddWithValue("@Principal", account.Principal);
            cmd.Parameters.AddWithValue("@EscrowBalance", account.EscrowBalance);
            cmd.Parameters.AddWithValue("@InterestRate", account.InterestRate);
            cmd.Parameters.AddWithValue("@TermMonths", account.TermMonths);
            cmd.Parameters.AddWithValue("@NextPaymentDate", account.NextPaymentDate);
            cmd.Parameters.AddWithValue("@SecuredAssetId", GuidText(account.SecuredAssetId));
            cmd.ExecuteNonQuery();
        }

        public (decimal Principal, decimal InterestRate, int TermMonths, DateTime NextPaymentDate, Guid? SecuredAssetId, decimal EscrowBalance)?
            Get(SqliteConnection conn, Guid id)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT Principal, InterestRate, TermMonths, NextPaymentDate, SecuredAssetId, EscrowBalance
                FROM MortgageAccounts
                WHERE AccountId = @AccountId;";
            cmd.Parameters.AddWithValue("@AccountId", id.ToString());

            using var reader = cmd.ExecuteReader();
            if (!reader.Read())
                return null;

            return (
                (decimal)(double)reader.GetDouble(0),
                (decimal)(double)reader.GetDouble(1),
                reader.GetInt32(2),
                reader.GetDateTime(3),
                ReadGuid(reader, 4),
                reader.IsDBNull(5) ? 0m : (decimal)(double)reader.GetDouble(5)
            );
        }

        public void Delete(SqliteConnection conn, Guid id)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM MortgageAccounts WHERE AccountId = @AccountId;";
            cmd.Parameters.AddWithValue("@AccountId", id.ToString());
            cmd.ExecuteNonQuery();
        }

        private static void EnsureColumn(SqliteConnection conn, string columnName, string columnDef)
        {
            if (ColumnExists(conn, columnName))
                return;

            using var alter = conn.CreateCommand();
            alter.CommandText = $"ALTER TABLE MortgageAccounts ADD COLUMN {columnName} {columnDef};";
            alter.ExecuteNonQuery();
        }

        private static bool ColumnExists(SqliteConnection conn, string columnName)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA table_info(MortgageAccounts);";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static object GuidText(Guid? id) =>
            id is Guid value && value != Guid.Empty ? value.ToString() : DBNull.Value;

        private static Guid? ReadGuid(SqliteDataReader reader, int ordinal) =>
            reader.IsDBNull(ordinal) ? null : Guid.Parse(reader.GetString(ordinal));
    }
}
