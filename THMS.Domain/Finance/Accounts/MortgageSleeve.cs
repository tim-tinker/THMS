namespace THMS.Domain.Finance.Accounts
{
    /// <summary>
    /// Which balance of a mortgage account a transaction changes.
    /// Loan is the amount owed. Escrow is cash held to pay tax and insurance.
    /// </summary>
    public enum MortgageSleeve
    {
        None = 0,
        Loan = 1,
        Escrow = 2
    }
}
