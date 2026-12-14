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
            var sheet = ReadSheet(reader);
            if (sheet.Headers.Count != Header.Length
                || !sheet.Headers.Select((cell, index) => cell.Equals(Header[index], StringComparison.OrdinalIgnoreCase)).All(match => match))
            {
                throw new InvalidDataException(
                    "This is not a claim summary. The first row must be Service Date, Patient, Provider, Status, Billed, Plan Paid, Patient Responsibility, I Owe, My Payments.");
            }

            return Apply(sheet, CareClaimColumnMapping.Suggest(sheet.Headers));
        }

        public static CareClaimSheet ReadSheet(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
            return ReadSheet(reader);
        }

        public static CareClaimSheet ReadSheet(TextReader reader)
        {
            var headerLine = reader.ReadLine() ?? throw new InvalidDataException("The file is empty.");
            if (string.IsNullOrWhiteSpace(headerLine))
                throw new InvalidDataException("The file is empty.");

            var headers = Split(headerLine).Select(cell => cell.Trim()).ToList();
            if (headers.Count == 0 || headers.All(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("The file is empty.");

            var rows = new List<CareClaimSheetRow>();
            var rowNumber = 1;
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                rowNumber++;
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                rows.Add(new CareClaimSheetRow { SourceRow = rowNumber, Cells = Split(line) });
            }

            return new CareClaimSheet { Headers = headers, Rows = rows };
        }

        public static IReadOnlyList<CareClaim> Apply(CareClaimSheet sheet, CareClaimColumnMap map)
        {
            ArgumentNullException.ThrowIfNull(sheet);
            var error = CareClaimColumnMapping.Validate(sheet.Headers, map);
            if (error is not null)
                throw new InvalidDataException(error);

            var date = CareClaimColumnMapping.ColumnIndex(sheet.Headers, map.ServiceDateColumn);
            var patient = CareClaimColumnMapping.ColumnIndex(sheet.Headers, map.PatientColumn);
            var provider = CareClaimColumnMapping.ColumnIndex(sheet.Headers, map.ProviderColumn);
            var status = CareClaimColumnMapping.ColumnIndex(sheet.Headers, map.StatusColumn);
            var billed = CareClaimColumnMapping.ColumnIndex(sheet.Headers, map.BilledColumn);
            var planPaid = CareClaimColumnMapping.ColumnIndex(sheet.Headers, map.PlanPaidColumn);
            var responsibility = CareClaimColumnMapping.ColumnIndex(sheet.Headers, map.PatientResponsibilityColumn);

            return sheet.Rows
                .Select(row => Parse(row, date, patient, provider, status, billed, planPaid, responsibility))
                .ToList();
        }

        private static CareClaim Parse(
            CareClaimSheetRow row,
            int date,
            int patient,
            int provider,
            int status,
            int billed,
            int planPaid,
            int responsibility)
        {
            var cells = row.Cells;
            var last = new[] { date, patient, provider, status, billed, planPaid, responsibility }.Max();
            if (cells.Count <= last)
                throw new InvalidDataException($"Row {row.SourceRow} does not have every claim column.");

            var patientName = cells[patient].Trim();
            var providerName = cells[provider].Trim();
            if (patientName.Length == 0 || providerName.Length == 0)
                throw new InvalidDataException($"Row {row.SourceRow} needs a patient and a provider.");

            return new CareClaim
            {
                ServiceDate = Date(cells[date], row.SourceRow).Date,
                Patient = patientName,
                Provider = providerName,
                Status = cells[status].Trim(),
                Billed = Cost(Money(cells[billed], row.SourceRow, "Billed")),
                PlanPaid = Offset(Money(cells[planPaid], row.SourceRow, "Plan Paid")),
                PatientResponsibility = Cost(Money(cells[responsibility], row.SourceRow, "Patient Responsibility"))
            };
        }

        private static DateTime Date(string text, int rowNumber)
        {
            if (DateTime.TryParse(text.Trim(), CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.None, out var date))
                return date;
            throw new InvalidDataException($"Row {rowNumber} has an invalid service date.");
        }

        private static decimal Cost(decimal amount) => amount > 0 ? -amount : amount;

        private static decimal Offset(decimal amount) => amount < 0 ? -amount : amount;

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
