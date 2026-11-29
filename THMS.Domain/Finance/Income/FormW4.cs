using THMS.Domain.Finance.Planning;

namespace THMS.Domain.Finance.Income
{
    /// <summary>
    /// One Form W-4 kept so a later revision can be compared with the form the employer already has.
    /// Step 3 is the dependents and other credits line. Steps 4(a), 4(b), and 4(c) are the other adjustments.
    /// </summary>
    public sealed class FormW4 : BaseDomainModel
    {
        public Guid PersonId { get; set; }
        public string Employer { get; set; } = "";
        public DateTime EffectiveDate { get; set; }
        public FilingStatus FilingStatus { get; set; } = FilingStatus.Single;
        public bool MultipleJobs { get; set; }
        public decimal Credits { get; set; }
        public decimal OtherIncome { get; set; }
        public decimal Deductions { get; set; }
        public decimal ExtraWithholding { get; set; }
        public string Notes { get; set; } = "";
    }
}
