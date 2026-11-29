using THMS.Domain.Finance.Income;
using THMS.Domain.Finance.Planning;

namespace THMS.Logic.Finance.Planning
{
    public sealed record W4Election
    {
        public FilingStatus FilingStatus { get; init; } = FilingStatus.Single;
        public bool MultipleJobs { get; init; }
        public decimal Credits { get; init; }
        public decimal OtherIncome { get; init; }
        public decimal Deductions { get; init; }
        public decimal ExtraWithholding { get; init; }

        public static W4Election From(FormW4 form)
        {
            ArgumentNullException.ThrowIfNull(form);
            return new W4Election
            {
                FilingStatus = form.FilingStatus,
                MultipleJobs = form.MultipleJobs,
                Credits = form.Credits,
                OtherIncome = form.OtherIncome,
                Deductions = form.Deductions,
                ExtraWithholding = form.ExtraWithholding
            };
        }

        /// <summary>What payroll withholds when no Form W-4 is on file: Single, with every other line blank.</summary>
        public static W4Election NoneOnFile() => new();

        public bool Matches(W4Election other)
        {
            ArgumentNullException.ThrowIfNull(other);
            return FilingStatus == other.FilingStatus
                && MultipleJobs == other.MultipleJobs
                && Cents(Credits) == Cents(other.Credits)
                && Cents(OtherIncome) == Cents(other.OtherIncome)
                && Cents(Deductions) == Cents(other.Deductions)
                && Cents(ExtraWithholding) == Cents(other.ExtraWithholding);
        }

        public string Describe()
        {
            var step2 = MultipleJobs ? "step 2 checked" : "step 2 blank";
            return $"{FilingStatuses.Label(FilingStatus)}; {step2}; step 3 {Credits:c0}; 4(a) {OtherIncome:c0}; 4(b) {Deductions:c0}; 4(c) {ExtraWithholding:c2}";
        }

        public string DifferenceFrom(W4Election onFile, bool onFileRecorded)
        {
            ArgumentNullException.ThrowIfNull(onFile);
            if (!onFileRecorded)
                return "No W-4 on file. File " + Describe();
            if (Matches(onFile))
                return "Matches the form on file";

            var changes = new List<string>();
            if (FilingStatus != onFile.FilingStatus)
                changes.Add($"Filing status {FilingStatuses.Label(onFile.FilingStatus)} → {FilingStatuses.Label(FilingStatus)}");
            if (MultipleJobs != onFile.MultipleJobs)
                changes.Add(MultipleJobs ? "Check step 2" : "Clear step 2");
            Line(changes, "Step 3", onFile.Credits, Credits);
            Line(changes, "Step 4(a)", onFile.OtherIncome, OtherIncome);
            Line(changes, "Step 4(b)", onFile.Deductions, Deductions);
            Line(changes, "Step 4(c)", onFile.ExtraWithholding, ExtraWithholding);
            return string.Join("; ", changes);
        }

        private static void Line(List<string> changes, string name, decimal from, decimal to)
        {
            if (Cents(from) == Cents(to))
                return;
            changes.Add($"{name} {from:c2} → {to:c2}");
        }

        private static decimal Cents(decimal amount) =>
            decimal.Round(amount < 0m ? 0m : amount, 2, MidpointRounding.AwayFromZero);
    }

    public static class FilingStatuses
    {
        public static string Label(FilingStatus status) => status switch
        {
            FilingStatus.MarriedFilingJointly => "Married filing jointly",
            FilingStatus.MarriedFilingSeparately => "Married filing separately",
            FilingStatus.HeadOfHousehold => "Head of household",
            _ => "Single"
        };
    }
}
