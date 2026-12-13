namespace THMS.Domain.HealthCare
{
    /// <summary>
    /// One row from a claim-summary download. It stays unattached until you link it.
    /// </summary>
    public sealed class CareClaim : BaseDomainModel
    {
        public DateTime ServiceDate { get; set; }
        public string Patient { get; set; } = "";
        public string Provider { get; set; } = "";
        public string Status { get; set; } = "";
        public decimal Billed { get; set; }
        public decimal PlanPaid { get; set; }
        public decimal PatientResponsibility { get; set; }
        public Guid? ActivityId { get; set; }
    }
}
