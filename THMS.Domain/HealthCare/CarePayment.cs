namespace THMS.Domain.HealthCare
{
    /// <summary>
    /// Part of a register transaction applied to an activity.
    /// </summary>
    public sealed class CarePayment : BaseDomainModel
    {
        public Guid ActivityId { get; set; }
        public Guid TransactionId { get; set; }
        public decimal Amount { get; set; }
    }
}
