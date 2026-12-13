namespace THMS.Domain.HealthCare
{
    /// <summary>
    /// A visit or a purchase. Claims, payments, and uncovered amounts attach to it.
    /// </summary>
    public sealed class CareActivity : BaseDomainModel
    {
        public string PersonName { get; set; } = "";
        public DateTime OccurredOn { get; set; }
        public CareActivityKind Kind { get; set; } = CareActivityKind.Medical;
        public string Description { get; set; } = "";

        /// <summary>
        /// When false, a linked payment is ready to reimburse without a claim.
        /// Pharmacy starts this way. An uncovered portion of a covered visit is a separate line.
        /// </summary>
        public bool ExpectsClaim { get; set; } = true;
    }
}
