using Microsoft.Data.Sqlite;
using THMS.Domain.Finance.Income;
using THMS.Domain.Finance.Planning;

namespace THMS.Data.Stores.SqlTables
{
    public class FormW4sTable
    {
        public void InitializeSchema(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS FormW4s (
                    Id TEXT PRIMARY KEY,
                    PersonId TEXT NOT NULL,
                    Employer TEXT NOT NULL,
                    EffectiveDate TEXT NOT NULL,
                    FilingStatus TEXT NOT NULL,
                    MultipleJobs INTEGER NOT NULL,
                    Credits REAL NOT NULL,
                    OtherIncome REAL NOT NULL,
                    Deductions REAL NOT NULL,
                    ExtraWithholding REAL NOT NULL,
                    Notes TEXT NOT NULL,
                    CreatedOn TEXT NOT NULL,
                    ModifiedOn TEXT NOT NULL
                );";
            cmd.ExecuteNonQuery();
        }

        public void Upsert(SqliteConnection conn, FormW4 form)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO FormW4s (
                    Id, PersonId, Employer, EffectiveDate, FilingStatus, MultipleJobs,
                    Credits, OtherIncome, Deductions, ExtraWithholding, Notes, CreatedOn, ModifiedOn)
                VALUES (
                    @Id, @PersonId, @Employer, @EffectiveDate, @FilingStatus, @MultipleJobs,
                    @Credits, @OtherIncome, @Deductions, @ExtraWithholding, @Notes, @CreatedOn, @ModifiedOn)
                ON CONFLICT(Id) DO UPDATE SET
                    PersonId = excluded.PersonId,
                    Employer = excluded.Employer,
                    EffectiveDate = excluded.EffectiveDate,
                    FilingStatus = excluded.FilingStatus,
                    MultipleJobs = excluded.MultipleJobs,
                    Credits = excluded.Credits,
                    OtherIncome = excluded.OtherIncome,
                    Deductions = excluded.Deductions,
                    ExtraWithholding = excluded.ExtraWithholding,
                    Notes = excluded.Notes,
                    ModifiedOn = excluded.ModifiedOn;";
            Bind(cmd, form);
            cmd.ExecuteNonQuery();
        }

        public FormW4? Get(SqliteConnection conn, Guid id)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT Id, PersonId, Employer, EffectiveDate, FilingStatus, MultipleJobs,
                    Credits, OtherIncome, Deductions, ExtraWithholding, Notes, CreatedOn, ModifiedOn
                FROM FormW4s
                WHERE Id = @Id;";
            cmd.Parameters.AddWithValue("@Id", id.ToString());
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? Read(reader) : null;
        }

        public List<FormW4> GetAll(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT Id, PersonId, Employer, EffectiveDate, FilingStatus, MultipleJobs,
                    Credits, OtherIncome, Deductions, ExtraWithholding, Notes, CreatedOn, ModifiedOn
                FROM FormW4s
                ORDER BY EffectiveDate DESC, Employer COLLATE NOCASE ASC, ModifiedOn DESC;";
            var forms = new List<FormW4>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                forms.Add(Read(reader));
            return forms;
        }

        public void Delete(SqliteConnection conn, Guid id)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM FormW4s WHERE Id = @Id;";
            cmd.Parameters.AddWithValue("@Id", id.ToString());
            cmd.ExecuteNonQuery();
        }

        private static void Bind(SqliteCommand cmd, FormW4 form)
        {
            cmd.Parameters.AddWithValue("@Id", form.Id.ToString());
            cmd.Parameters.AddWithValue("@PersonId", form.PersonId.ToString());
            cmd.Parameters.AddWithValue("@Employer", form.Employer ?? "");
            cmd.Parameters.AddWithValue("@EffectiveDate", form.EffectiveDate);
            cmd.Parameters.AddWithValue("@FilingStatus", form.FilingStatus.ToString());
            cmd.Parameters.AddWithValue("@MultipleJobs", form.MultipleJobs ? 1 : 0);
            cmd.Parameters.AddWithValue("@Credits", form.Credits);
            cmd.Parameters.AddWithValue("@OtherIncome", form.OtherIncome);
            cmd.Parameters.AddWithValue("@Deductions", form.Deductions);
            cmd.Parameters.AddWithValue("@ExtraWithholding", form.ExtraWithholding);
            cmd.Parameters.AddWithValue("@Notes", form.Notes ?? "");
            cmd.Parameters.AddWithValue("@CreatedOn", form.CreatedOn);
            cmd.Parameters.AddWithValue("@ModifiedOn", form.ModifiedOn);
        }

        private static FormW4 Read(SqliteDataReader reader) => new()
        {
            Id = Guid.Parse(reader.GetString(0)),
            PersonId = Guid.Parse(reader.GetString(1)),
            Employer = reader.GetString(2),
            EffectiveDate = reader.GetDateTime(3),
            FilingStatus = Enum.TryParse<FilingStatus>(reader.GetString(4), out var status)
                ? status
                : FilingStatus.Single,
            MultipleJobs = reader.GetInt32(5) != 0,
            Credits = Money(reader, 6),
            OtherIncome = Money(reader, 7),
            Deductions = Money(reader, 8),
            ExtraWithholding = Money(reader, 9),
            Notes = reader.GetString(10),
            CreatedOn = reader.GetDateTime(11),
            ModifiedOn = reader.GetDateTime(12)
        };

        private static decimal Money(SqliteDataReader reader, int ordinal) =>
            (decimal)(double)reader.GetDouble(ordinal);
    }
}
