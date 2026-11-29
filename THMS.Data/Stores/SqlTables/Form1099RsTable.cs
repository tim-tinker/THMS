using Microsoft.Data.Sqlite;
using THMS.Domain.Finance.Income;

namespace THMS.Data.Stores.SqlTables
{
    public class Form1099RsTable
    {
        public void InitializeSchema(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS Form1099Rs (
                    Id TEXT PRIMARY KEY,
                    TaxYear INTEGER NOT NULL,
                    Payer TEXT NOT NULL,
                    GrossDistribution REAL NOT NULL,
                    TaxableAmount REAL NOT NULL,
                    TaxableAmountNotDetermined INTEGER NOT NULL,
                    FederalIncomeTaxWithheld REAL NOT NULL,
                    DistributionCode TEXT NOT NULL,
                    CreatedOn TEXT NOT NULL,
                    ModifiedOn TEXT NOT NULL,
                    PersonId TEXT NOT NULL DEFAULT ''
                );";
            cmd.ExecuteNonQuery();
        }

        public void Upsert(SqliteConnection conn, Form1099R form)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO Form1099Rs (
                    Id, TaxYear, Payer, GrossDistribution, TaxableAmount, TaxableAmountNotDetermined,
                    FederalIncomeTaxWithheld, DistributionCode, CreatedOn, ModifiedOn, PersonId)
                VALUES (
                    @Id, @TaxYear, @Payer, @GrossDistribution, @TaxableAmount, @TaxableAmountNotDetermined,
                    @FederalIncomeTaxWithheld, @DistributionCode, @CreatedOn, @ModifiedOn, @PersonId)
                ON CONFLICT(Id) DO UPDATE SET
                    TaxYear = excluded.TaxYear,
                    Payer = excluded.Payer,
                    GrossDistribution = excluded.GrossDistribution,
                    TaxableAmount = excluded.TaxableAmount,
                    TaxableAmountNotDetermined = excluded.TaxableAmountNotDetermined,
                    FederalIncomeTaxWithheld = excluded.FederalIncomeTaxWithheld,
                    DistributionCode = excluded.DistributionCode,
                    ModifiedOn = excluded.ModifiedOn,
                    PersonId = excluded.PersonId;";
            Bind(cmd, form);
            cmd.ExecuteNonQuery();
        }

        public List<Form1099R> GetAll(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT Id, TaxYear, Payer, GrossDistribution, TaxableAmount, TaxableAmountNotDetermined,
                    FederalIncomeTaxWithheld, DistributionCode, CreatedOn, ModifiedOn, PersonId
                FROM Form1099Rs
                ORDER BY TaxYear DESC, Payer COLLATE NOCASE ASC, CreatedOn DESC;";
            var forms = new List<Form1099R>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                forms.Add(Read(reader));
            return forms;
        }

        public Form1099R? Get(SqliteConnection conn, Guid id)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT Id, TaxYear, Payer, GrossDistribution, TaxableAmount, TaxableAmountNotDetermined,
                    FederalIncomeTaxWithheld, DistributionCode, CreatedOn, ModifiedOn, PersonId
                FROM Form1099Rs
                WHERE Id = @Id;";
            cmd.Parameters.AddWithValue("@Id", id.ToString());
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? Read(reader) : null;
        }

        public void Delete(SqliteConnection conn, Guid id)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM Form1099Rs WHERE Id = @Id;";
            cmd.Parameters.AddWithValue("@Id", id.ToString());
            cmd.ExecuteNonQuery();
        }

        private static void Bind(SqliteCommand cmd, Form1099R form)
        {
            cmd.Parameters.AddWithValue("@Id", form.Id.ToString());
            cmd.Parameters.AddWithValue("@TaxYear", form.TaxYear);
            cmd.Parameters.AddWithValue("@Payer", form.Payer);
            cmd.Parameters.AddWithValue("@GrossDistribution", form.GrossDistribution);
            cmd.Parameters.AddWithValue("@TaxableAmount", form.TaxableAmount);
            cmd.Parameters.AddWithValue("@TaxableAmountNotDetermined", form.TaxableAmountNotDetermined ? 1 : 0);
            cmd.Parameters.AddWithValue("@FederalIncomeTaxWithheld", form.FederalIncomeTaxWithheld);
            cmd.Parameters.AddWithValue("@DistributionCode", form.DistributionCode ?? "");
            cmd.Parameters.AddWithValue("@CreatedOn", form.CreatedOn);
            cmd.Parameters.AddWithValue("@ModifiedOn", form.ModifiedOn);
            cmd.Parameters.AddWithValue("@PersonId", form.PersonId == Guid.Empty ? "" : form.PersonId.ToString());
        }

        private static Form1099R Read(SqliteDataReader reader) => new()
        {
            Id = Guid.Parse(reader.GetString(0)),
            TaxYear = reader.GetInt32(1),
            Payer = reader.GetString(2),
            GrossDistribution = Money(reader, 3),
            TaxableAmount = Money(reader, 4),
            TaxableAmountNotDetermined = reader.GetInt32(5) != 0,
            FederalIncomeTaxWithheld = Money(reader, 6),
            DistributionCode = reader.GetString(7),
            CreatedOn = reader.GetDateTime(8),
            ModifiedOn = reader.GetDateTime(9),
            PersonId = ReadPerson(reader, 10)
        };

        private static decimal Money(SqliteDataReader reader, int ordinal) =>
            (decimal)(double)reader.GetDouble(ordinal);

        private static Guid ReadPerson(SqliteDataReader reader, int ordinal)
        {
            if (reader.IsDBNull(ordinal))
                return Guid.Empty;
            var text = reader.GetString(ordinal);
            return Guid.TryParse(text, out var id) ? id : Guid.Empty;
        }
    }
}
