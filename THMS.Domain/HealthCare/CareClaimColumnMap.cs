namespace THMS.Domain.HealthCare
{
    /// <summary>
    /// Which columns in one claim-file heading row fill a claim. The heading row is the key,
    /// so a medical download and a dental download from the same insurer each keep their own map.
    /// </summary>
    public sealed class CareClaimColumnMap
    {
        public string HeaderKey { get; set; } = "";
        public string ServiceDateColumn { get; set; } = "";
        public string PatientColumn { get; set; } = "";
        public string ProviderColumn { get; set; } = "";
        public string StatusColumn { get; set; } = "";
        public string BilledColumn { get; set; } = "";
        public string PlanPaidColumn { get; set; } = "";
        public string PatientResponsibilityColumn { get; set; } = "";
    }

    public sealed class CareClaimSheet
    {
        public IReadOnlyList<string> Headers { get; init; } = [];
        public IReadOnlyList<CareClaimSheetRow> Rows { get; init; } = [];
    }

    public sealed class CareClaimSheetRow
    {
        public int SourceRow { get; init; }
        public IReadOnlyList<string> Cells { get; init; } = [];
    }

    public static class CareClaimColumnMapping
    {
        public static string HeaderKey(IReadOnlyList<string> headers) =>
            string.Join("\u001e", headers.Select(header => header.Trim().ToUpperInvariant()));

        public static CareClaimColumnMap Suggest(IReadOnlyList<string> headers)
        {
            return new CareClaimColumnMap
            {
                HeaderKey = HeaderKey(headers),
                ServiceDateColumn = Find(headers, "Service Date", "Date of Service") ?? "",
                PatientColumn = Find(headers, "Patient", "Patient Name", "Member") ?? "",
                ProviderColumn = Find(headers, "Provider", "Provider Name") ?? "",
                StatusColumn = Find(headers, "Status", "Claim Status") ?? "",
                BilledColumn = Find(headers, "Billed", "Billed Amount", "Amount Billed") ?? "",
                PlanPaidColumn = Find(headers, "Plan Paid", "Plan Payment") ?? "",
                PatientResponsibilityColumn = Find(headers, "Patient Responsibility") ?? ""
            };
        }

        public static string? Validate(IReadOnlyList<string> headers, CareClaimColumnMap map)
        {
            ArgumentNullException.ThrowIfNull(headers);
            ArgumentNullException.ThrowIfNull(map);

            if (ColumnIndex(headers, map.ServiceDateColumn) < 0)
                return "Select a service date column.";
            if (ColumnIndex(headers, map.PatientColumn) < 0)
                return "Select a patient column.";
            if (ColumnIndex(headers, map.ProviderColumn) < 0)
                return "Select a provider column.";
            if (ColumnIndex(headers, map.StatusColumn) < 0)
                return "Select a status column.";
            if (ColumnIndex(headers, map.BilledColumn) < 0)
                return "Select a billed column.";
            if (ColumnIndex(headers, map.PlanPaidColumn) < 0)
                return "Select a plan paid column.";
            if (ColumnIndex(headers, map.PatientResponsibilityColumn) < 0)
                return "Select a patient responsibility column.";

            var names = new[]
            {
                map.ServiceDateColumn,
                map.PatientColumn,
                map.ProviderColumn,
                map.StatusColumn,
                map.BilledColumn,
                map.PlanPaidColumn,
                map.PatientResponsibilityColumn
            };
            if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
                return "Each claim field needs its own column.";
            return null;
        }

        public static int ColumnIndex(IReadOnlyList<string> headers, string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return -1;

            var wanted = name.Trim();
            for (var i = 0; i < headers.Count; i++)
            {
                if (string.Equals(headers[i].Trim(), wanted, StringComparison.OrdinalIgnoreCase))
                    return i;
            }

            return -1;
        }

        private static string? Find(IReadOnlyList<string> headers, params string[] names)
        {
            foreach (var name in names)
            {
                foreach (var header in headers)
                {
                    if (string.Equals(header.Trim(), name, StringComparison.OrdinalIgnoreCase))
                        return header.Trim();
                }
            }

            return null;
        }
    }
}
