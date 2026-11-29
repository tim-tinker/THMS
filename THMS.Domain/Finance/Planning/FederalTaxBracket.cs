namespace THMS.Domain.Finance.Planning
{
    /// <summary>
    /// One ordinary-rate layer. Income up to <see cref="UpTo"/>, and above the previous layer, is taxed at <see cref="Rate"/>.
    /// The last layer uses <see cref="decimal.MaxValue"/>.
    /// </summary>
    public readonly record struct FederalTaxBracket(decimal UpTo, decimal Rate);
}
