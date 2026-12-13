using System.Globalization;
using THMS.Domain.HealthCare;

namespace THMS.Ingestion.Importers.Finance
{
    public static class ClaimSummaryImporter
    {
        public static readonly string[] Header =
        [
            "Service Date",
            "Patient",
            "Provider",
            "Status",
            "Billed",
            "Plan Paid",
            "Patient Responsibility",
            "I Owe",
            "My Payments"
        ];

        public static IReadOnlyList<CareClaim> Read(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
            return Read(reader);
        }

        public static IReadOnlyList<CareClaim> Read(TextReader reader)
        {
            var headerLine = reader.ReadLine() ?? throw new InvalidDataException("The file is empty.");
            var header = Split(headerLine);
            if (header.Count != Header.Length
                || !header.Select((cell, index) => cell.Trim().Equals(Header[index], StringComparison.OrdinalIgnoreCase)).All(match => match))
            {
                throw new InvalidDataException(
                    "This is not a claim summary. The first row must be Service Date, Patient, Provider, Status, Billed, Plan Paid, Patient Responsibility, I Owe, My Payments.");
            }

            var claims = new List<CareClaim>();
            var rowNumber = 1;
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                rowNumber++;
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                claims.Add(Parse(Split(line), rowNumber));
            }

            return claims;
        }

        private static CareClaim Parse(IReadOnlyList<string> cells, int rowNumber)
        {
            if (cells.Count < Header.Length)
                throw new InvalidDataException($"Row {rowNumber} does not have every claim column.");

            var patient = cells[1].Trim();
            var provider = cells[2].Trim();
            if (patient.Length == 0 || provider.Length == 0)
                throw new InvalidDataException($"Row {rowNumber} needs a patient and a provider.");

            return new CareClaim
            {
                ServiceDate = Date(cells[0], rowNumber).Date,
                Patient = patient,
                Provider = provider,
                Status = cells[3].Trim(),
                Billed = Money(cells[4], rowNumber, "Billed"),
                PlanPaid = Money(cells[5], rowNumber, "Plan Paid"),
                PatientResponsibility = Money(cells[6], rowNumber, "Patient Responsibility")
            };
        }

        private static DateTime Date(string text, int rowNumber)
        {
            if (DateTime.TryParse(text.Trim(), CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.None, out var date))
                return date;
            throw new InvalidDataException($"Row {rowNumber} has an invalid service date.");
        }

        private static decimal Money(string text, int rowNumber, string name)
        {
            var cleaned = text.Trim().Replace("$", "").Replace(",", "");
            if (cleaned.Length == 0)
                return 0m;
            if (decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
                return value;
            throw new InvalidDataException($"Row {rowNumber} has an invalid {name}.");
        }

        private static List<string> Split(string line)
        {
            var cells = new List<string>();
            var current = new System.Text.StringBuilder();
            var quoted = false;
            for (var i = 0; i < line.Length; i++)
            {
                var ch = line[i];
                if (quoted)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"')
                        {
                            current.Append('"');
                            i++;
                        }
                        else
                        {
                            quoted = false;
                        }
                    }
                    else
                    {
                        current.Append(ch);
                    }
                }
                else if (ch == '"')
                {
                    quoted = true;
                }
                else if (ch == ',')
                {
                    cells.Add(current.ToString());
                    current.Clear();
                }
                else
                {
                    current.Append(ch);
                }
            }

            cells.Add(current.ToString());
            return cells;
        }
    }
}
