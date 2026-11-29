using THMS.Domain.Finance.Planning;

namespace THMS.Logic.Finance.Planning
{
    public sealed class WithholdingJobResult
    {
        public string Key { get; init; } = "";
        public Guid PersonId { get; init; }
        public string PersonName { get; init; } = "";
        public string Employer { get; init; } = "";
        public PayFrequency Frequency { get; init; }
        public DateTime? LatestPayDate { get; init; }
        public int RemainingPeriods { get; init; }
        public int PeriodsPerYear { get; init; }
        public decimal ProjectedWages { get; init; }
        public decimal YearToDateWithheld { get; init; }
        public bool WithholdingKnown { get; init; }
        public string WageDetail { get; init; } = "";
        public bool HasOnFile { get; init; }
        public required W4Election OnFile { get; init; }
        public required W4Election RestOfYear { get; init; }
        public required W4Election FullYear { get; init; }
        public string OnFileText { get; init; } = "";
        public string RestOfYearText { get; init; } = "";
        public string FullYearText { get; init; } = "";
        public bool ReviseThisYear { get; init; }
        public bool ReviseForFullYear { get; init; }
    }

    public sealed class WithholdingPlan
    {
        public int TaxYear { get; init; }
        public decimal ProjectedWages { get; init; }
        public decimal DeductionUsed { get; init; }
        public bool Itemizing { get; init; }
        public decimal TaxableIncome { get; init; }
        public decimal IncomeTax { get; init; }
        public decimal TaxAfterCredits { get; init; }
        public decimal YearToDateWithheld { get; init; }
        public decimal WithholdingIfUnchanged { get; init; }
        public decimal BalanceIfUnchanged { get; init; }
        public decimal WithholdingIfRestOfYear { get; init; }
        public decimal BalanceIfRestOfYear { get; init; }
        public decimal WithholdingIfFullYear { get; init; }
        public decimal BalanceIfFullYear { get; init; }
        public bool CanReviseThisYear { get; init; }
        public bool WithholdingIncomplete { get; init; }
        public string Explanation { get; init; } = "";
        public IReadOnlyList<WithholdingJobResult> Jobs { get; init; } = [];
    }
}
