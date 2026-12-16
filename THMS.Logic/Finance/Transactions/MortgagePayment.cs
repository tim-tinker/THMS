using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Transactions;

namespace THMS.Logic.Finance.Transactions
{
    public readonly record struct MortgagePaymentPart(MortgageSleeve Sleeve, decimal Amount);

    public static class MortgagePayment
    {
        public const string RowLabel = "Mortgage payment";
        public const string EscrowCategory = "Escrow";

        public static List<SplitTransactionRow> Build(
            decimal parentAmount,
            Guid fundingAccountId,
            Guid mortgageAccountId,
            IReadOnlyList<MortgagePaymentPart> parts)
        {
            if (mortgageAccountId == Guid.Empty)
                throw new InvalidOperationException("Choose the mortgage account.");

            var sign = parentAmount < 0 ? -1m : 1m;
            var rows = new List<SplitTransactionRow>();
            foreach (var part in parts)
            {
                if (part.Amount == 0)
                    continue;
                if (part.Sleeve is not (MortgageSleeve.Loan or MortgageSleeve.Escrow))
                    throw new InvalidOperationException("Each amount applies to the loan or to escrow.");

                var loan = part.Sleeve == MortgageSleeve.Loan;
                rows.Add(new SplitTransactionRow
                {
                    Id = Guid.NewGuid(),
                    Amount = sign * Math.Abs(part.Amount),
                    Type = loan ? SplitType.Principal : SplitType.Escrow,
                    CategoryId = loan ? DefaultExpenseCategories.PaymentId : null,
                    Category = loan ? DefaultExpenseCategories.Payment : EscrowCategory,
                    FromAccountId = fundingAccountId == Guid.Empty ? null : fundingAccountId,
                    ToAccountId = mortgageAccountId,
                    TransferAccountId = mortgageAccountId
                });
            }

            if (rows.Count == 0)
                throw new InvalidOperationException("Enter a mortgage amount and an escrow amount.");
            if (rows.All(row => row.Type != SplitType.Principal) || rows.All(row => row.Type != SplitType.Escrow))
                throw new InvalidOperationException("Enter a mortgage amount and an escrow amount.");

            return rows;
        }

        public static (IReadOnlyList<MortgagePaymentPart> Parts, Guid MortgageAccountId) Read(
            IEnumerable<SplitTransactionRow> splits)
        {
            var rows = splits.ToList();
            var mortgage = rows
                .Where(split => split.Type is SplitType.Principal or SplitType.Escrow)
                .Select(SplitTransactionMath.DestinationAccountId)
                .FirstOrDefault(id => id is Guid value && value != Guid.Empty) ?? Guid.Empty;
            var parts = rows
                .Where(split => split.Type is SplitType.Principal or SplitType.Escrow)
                .Where(split => split.Amount != 0)
                .Select(split => new MortgagePaymentPart(
                    split.Type == SplitType.Escrow ? MortgageSleeve.Escrow : MortgageSleeve.Loan,
                    Math.Abs(split.Amount)))
                .ToList();
            return (parts, mortgage);
        }
    }
}
