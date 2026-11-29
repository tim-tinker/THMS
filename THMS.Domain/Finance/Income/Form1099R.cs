namespace THMS.Domain.Finance.Income
{
    /// <summary>
    /// One payer's Form 1099-R. The planning list reads the gross distribution,
    /// the taxable amount, and the federal income tax withheld.
    /// </summary>
    public sealed class Form1099R : BaseDomainModel
    {
        public int TaxYear { get; set; }
        public string Payer { get; set; } = "";
        public Guid PersonId { get; set; }

        public decimal GrossDistribution { get; set; }
        public decimal TaxableAmount { get; set; }
        public bool TaxableAmountNotDetermined { get; set; }
        public decimal FederalIncomeTaxWithheld { get; set; }
        public string DistributionCode { get; set; } = "";
    }
}
