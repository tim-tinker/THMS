using Microsoft.Data.Sqlite;
using THMS.Domain.Finance.Planning;

namespace THMS.Data.Stores.SqlTables
{
    public class WithholdingAssumptionsTable
    {
        public void InitializeSchema(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS WithholdingAssumptions (
                    Id TEXT PRIMARY KEY,
                    TaxYear INTEGER NOT NULL UNIQUE,
                    FilingStatus TEXT NOT NULL,
                    OtherIncome REAL NOT NULL,
                    Adjustments REAL NOT NULL,
                    ItemizedDeductions REAL NOT NULL,
                    Credits REAL NOT NULL,
                    AdditionalStandardDeduction REAL NOT NULL,
                    CreatedOn TEXT NOT NULL,
                    ModifiedOn TEXT NOT NULL
                );";
            cmd.ExecuteNonQuery();
        }

        public void Upsert(SqliteConnection conn, WithholdingAssumptions assumptions)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO WithholdingAssumptions (
                    Id, TaxYear, FilingStatus, OtherIncome, Adjustments, ItemizedDeductions,
                    Credits, AdditionalStandardDeduction, CreatedOn, ModifiedOn)
                VALUES (
                    @Id, @TaxYear, @FilingStatus, @OtherIncome, @Adjustments, @ItemizedDeductions,
                    @Credits, @AdditionalStandardDeduction, @CreatedOn, @ModifiedOn)
                ON CONFLICT(Id) DO UPDATE SET
                    TaxYear = excluded.TaxYear,
                    FilingStatus = excluded.FilingStatus,
                    OtherIncome = excluded.OtherIncome,
                    Adjustments = excluded.Adjustments,
                    ItemizedDeductions = excluded.ItemizedDeductions,
                    Credits = excluded.Credits,
                    AdditionalStandardDeduction = excluded.AdditionalStandardDeduction,
                    ModifiedOn = excluded.ModifiedOn;";
            cmd.Parameters.AddWithValue("@Id", assumptions.Id.ToString());
            cmd.Parameters.AddWithValue("@TaxYear", assumptions.TaxYear);
            cmd.Parameters.AddWithValue("@FilingStatus", assumptions.FilingStatus.ToString());
            cmd.Parameters.AddWithValue("@OtherIncome", assumptions.OtherIncome);
            cmd.Parameters.AddWithValue("@Adjustments", assumptions.Adjustments);
            cmd.Parameters.AddWithValue("@ItemizedDeductions", assumptions.ItemizedDeductions);
            cmd.Parameters.AddWithValue("@Credits", assumptions.Credits);
            cmd.Parameters.AddWithValue("@AdditionalStandardDeduction", assumptions.AdditionalStandardDeduction);
            cmd.Parameters.AddWithValue("@CreatedOn", assumptions.CreatedOn);
            cmd.Parameters.AddWithValue("@ModifiedOn", assumptions.ModifiedOn);
            cmd.ExecuteNonQuery();
        }

        public WithholdingAssumptions? Get(SqliteConnection conn, int taxYear)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT Id, TaxYear, FilingStatus, OtherIncome, Adjustments, ItemizedDeductions,
                    Credits, AdditionalStandardDeduction, CreatedOn, ModifiedOn
                FROM WithholdingAssumptions
                WHERE TaxYear = @TaxYear;";
            cmd.Parameters.AddWithValue("@TaxYear", taxYear);
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? Read(reader) : null;
        }

        private static WithholdingAssumptions Read(SqliteDataReader reader) => new()
        {
            Id = Guid.Parse(reader.GetString(0)),
            TaxYear = reader.GetInt32(1),
            FilingStatus = Enum.TryParse<FilingStatus>(reader.GetString(2), out var status)
                ? status
                : FilingStatus.MarriedFilingJointly,
            OtherIncome = Money(reader, 3),
            Adjustments = Money(reader, 4),
            ItemizedDeductions = Money(reader, 5),
            Credits = Money(reader, 6),
            AdditionalStandardDeduction = Money(reader, 7),
            CreatedOn = reader.GetDateTime(8),
            ModifiedOn = reader.GetDateTime(9)
        };

        private static decimal Money(SqliteDataReader reader, int ordinal) =>
            (decimal)(double)reader.GetDouble(ordinal);
    }
}
