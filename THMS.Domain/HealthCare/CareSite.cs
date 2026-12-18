namespace THMS.Domain.HealthCare
{
    public enum CareSiteKind
    {
        Insurance,
        Savings,
        Provider
    }

    /// <summary>
    /// A website used to manage care: an insurer, a savings account, or a provider.
    /// </summary>
    public sealed class CareSite : BaseDomainModel
    {
        public CareSiteKind Kind { get; set; }
        public string Name { get; set; } = "";
        public string Url { get; set; } = "";
    }
}
