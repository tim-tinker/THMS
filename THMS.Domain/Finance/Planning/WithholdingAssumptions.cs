namespace THMS.Domain.Finance.Planning
{
    /// <summary>
    /// Household inputs for one tax year's withholding projection.
    /// Itemized deductions of zero means the standard deduction is used.
    /// </summary>
    public sealed class WithholdingAssumptions : BaseDomainModel
    {
        public int TaxYear { get; set; }
        public FilingStatus FilingStatus { get; set; } = FilingStatus.MarriedFilingJointly;
        public decimal OtherIncome { get; set; }
        public decimal Adjustments { get; set; }
        public decimal ItemizedDeductions { get; set; }
        public decimal Credits { get; set; }
        public decimal AdditionalStandardDeduction { get; set; }
    }
}
