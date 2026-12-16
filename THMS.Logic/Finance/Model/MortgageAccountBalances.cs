using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Finance.Transactions;

namespace THMS.Logic.Finance.Model
{
    public static class MortgageAccountBalances
    {
        public static decimal AmountOwed(
            MortgageAccount mortgage,
            IEnumerable<AccountStatement> statements,
            Func<DateTime?, decimal> owedActivity)
        {
            var latest = Latest(statements);
            if (latest is not null
                && PostedBalanceCalculator.TryGetStatementAnchor(mortgage, latest, out var anchor))
            {
                return PostedBalanceCalculator.ComputeFromAnchor(anchor, owedActivity(anchor.AsOf));
            }

            return mortgage.Principal + owedActivity(null);
        }

        public static decimal EscrowAvailable(
            MortgageAccount mortgage,
            IEnumerable<AccountStatement> statements,
            Func<DateTime?, decimal> escrowActivity)
        {
            var latest = Latest(statements);
            if (latest is not null)
                return latest.EscrowBalance + escrowActivity(latest.StatementDate);

            return mortgage.EscrowBalance + escrowActivity(null);
        }

        public static decimal WithoutEscrowSleeve(
            decimal activity,
            IEnumerable<PostedTransaction> postedOnAccount,
            DateTime afterExclusive,
            IEnumerable<PostedTransferTransaction>? transfers = null) =>
            activity - EscrowSleeveActivity(postedOnAccount, afterExclusive, transfers);

        public static decimal EscrowSleeveActivity(
            IEnumerable<PostedTransaction> postedOnAccount,
            DateTime? afterExclusive,
            IEnumerable<PostedTransferTransaction>? transfers = null) =>
            postedOnAccount
                .Where(transaction => transaction is not PostedTransferTransaction)
                .Where(transaction => transaction.MortgageSleeve == MortgageSleeve.Escrow)
                .Where(transaction => afterExclusive is not DateTime after || transaction.Date > after)
                .Sum(transaction => transaction.Amount)
            + (transfers ?? [])
                .Where(transaction => transaction.MortgageSleeve == MortgageSleeve.Escrow)
                .Where(transaction => afterExclusive is not DateTime after || transaction.Date > after)
                .Sum(transaction => transaction.Amount);

        private static MortgageStatement? Latest(IEnumerable<AccountStatement> statements) =>
            statements.OfType<MortgageStatement>()
                .OrderByDescending(statement => statement.StatementDate)
                .ThenByDescending(statement => statement.Id)
                .FirstOrDefault();
    }
}
