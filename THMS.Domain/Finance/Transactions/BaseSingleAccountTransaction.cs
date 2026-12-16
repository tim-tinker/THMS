using THMS.Domain.Finance.Accounts;

namespace THMS.Domain.Finance.Transactions
{
    public class BaseSingleAccountTransaction : BaseTransaction
    {
        public Guid AccountId { get; set; }

        /// <summary>
        /// Set when this transaction is entered on a mortgage account.
        /// Loan increases or decreases the amount owed. Escrow changes escrow cash.
        /// </summary>
        public MortgageSleeve MortgageSleeve { get; set; }
    }
}
