namespace THMS.Domain.HealthCare
{
    /// <summary>
    /// An amount requested from an account. It stays open until a deposit is linked.
    /// </summary>
    public sealed class CareReimbursementRequest : BaseDomainModel
    {
        public Guid ActivityId { get; set; }
        public Guid AccountId { get; set; }
        public DateTime RequestedOn { get; set; }
        public decimal Amount { get; set; }
        public Guid? TransactionId { get; set; }
    }
}
