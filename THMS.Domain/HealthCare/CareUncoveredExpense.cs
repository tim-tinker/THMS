namespace THMS.Domain.HealthCare
{
    /// <summary>
    /// A portion of an activity that will never appear on a claim, such as a special lens.
    /// </summary>
    public sealed class CareUncoveredExpense : BaseDomainModel
    {
        public Guid ActivityId { get; set; }
        public string Description { get; set; } = "";
        public decimal Amount { get; set; }
    }
}
