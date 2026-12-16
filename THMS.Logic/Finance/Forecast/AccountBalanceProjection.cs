using THMS.Data.Stores;
using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Finance.Transactions;
using THMS.Logic.Finance.Model;
using THMS.Logic.Finance.Planning;
using THMS.Logic.Orchestrators.Finance;
using THMS.Logic.ViewModels.Finance;

namespace THMS.Logic.Finance.Forecast
{
    public static class AccountBalanceProjection
    {
        public static BalanceProjection Build(
            Account account,
            IReadOnlyList<AccountStatement> statements,
            ITransactionDataStore transactions,
            DateTime asOf)
        {
            ArgumentNullException.ThrowIfNull(account);
            ArgumentNullException.ThrowIfNull(statements);
            ArgumentNullException.ThrowIfNull(transactions);

            asOf = asOf.Date;
            return Assemble(
                asOf,
                OpeningBalance(account, statements, transactions),
                Movements(account, statements, transactions, asOf, asOf.AddMonths(1)),
                account);
        }

        public static BalanceProjection? BuildEscrow(
            Account account,
            IReadOnlyList<AccountStatement> statements,
            ITransactionDataStore transactions,
            DateTime asOf)
        {
            if (account is not MortgageAccount mortgage)
                return null;

            ArgumentNullException.ThrowIfNull(statements);
            ArgumentNullException.ThrowIfNull(transactions);
            asOf = asOf.Date;
            return Assemble(
                asOf,
                EscrowOpening(mortgage, statements, transactions),
                EscrowMovements(mortgage, transactions, asOf.AddMonths(1)),
                mortgage);
        }

        private static BalanceProjection Assemble(
            DateTime asOf,
            decimal opening,
            List<Movement> movements,
            Account account)
        {
            var through = asOf.AddMonths(1);
            var ordered = movements
                .Select(item => (item.Date, item.Description, Amount: DisplayDelta(account, item.LedgerAmount)))
                .OrderBy(item => item.Date)
                .ThenByDescending(item => item.Amount)
                .ThenBy(item => item.Description)
                .ToList();

            var balance = opening;
            var rows = new List<BalanceProjectionRow>(ordered.Count);
            foreach (var item in ordered)
            {
                balance += item.Amount;
                rows.Add(new BalanceProjectionRow
                {
                    Date = item.Date,
                    Description = item.Description,
                    Amount = item.Amount,
                    Balance = balance
                });
            }

            return new BalanceProjection
            {
                AsOf = asOf,
                Through = through,
                OpeningBalance = opening,
                Rows = rows
            };
        }

        private static decimal OpeningBalance(
            Account account,
            IReadOnlyList<AccountStatement> statements,
            ITransactionDataStore transactions)
        {
            if (!PostedBalanceCalculator.TryResolveAnchor(account, statements, out var anchor))
                return PostedBalanceCalculator.ToDisplayBalance(account, StoredBalance(account));

            var activity = transactions.SumPostedAmountsAfter(account.Id, anchor.AsOf)
                + transactions.SumPostedTransferAmountsAfter(account.Id, anchor.AsOf)
                + transactions.SumIncomingTransferSplitAmounts(account.Id, afterExclusive: anchor.AsOf);
            if (account is MortgageAccount)
            {
                activity = MortgageAccountBalances.WithoutEscrowSleeve(
                    activity,
                    transactions.GetPostedTransactions(account.Id).ToList(),
                    anchor.AsOf,
                    transactions.GetPostedTransferTransactions(account.Id));
            }

            return PostedBalanceCalculator.ToDisplayBalance(
                account,
                PostedBalanceCalculator.ComputeFromAnchor(anchor, activity));
        }

        private static decimal EscrowOpening(
            MortgageAccount mortgage,
            IReadOnlyList<AccountStatement> statements,
            ITransactionDataStore transactions) =>
            MortgageAccountBalances.EscrowAvailable(
                mortgage,
                statements,
                after => transactions.SumIncomingEscrowSplitAmounts(mortgage.Id, afterExclusive: after)
                    + MortgageAccountBalances.EscrowSleeveActivity(
                        transactions.GetPostedTransactions(mortgage.Id),
                        after,
                        transactions.GetPostedTransferTransactions(mortgage.Id)));

        private static decimal StoredBalance(Account account) => account switch
        {
            BankAccount bank => bank.PostedBalance,
            CreditAccount credit => credit.PostedBalance,
            LoanAccount loan => loan.Principal,
            MortgageAccount mortgage => mortgage.Principal,
            _ => 0m
        };

        private static List<Movement> Movements(
            Account account,
            IReadOnlyList<AccountStatement> statements,
            ITransactionDataStore transactions,
            DateTime asOf,
            DateTime through)
        {
            var singles = transactions.GetAllFutureSingleTransactions().Where(item => !item.IsRealized).ToList();
            var transfers = transactions.GetAllFutureTransferTransactions().Where(item => !item.IsRealized).ToList();
            var movements = new List<Movement>();

            foreach (var item in singles.Where(item => AffectsSingle(item, account.Id) && item.Date.Date <= through))
            {
                if (account is MortgageAccount && item.MortgageSleeve == MortgageSleeve.Escrow)
                    continue;
                movements.Add(new Movement(
                    item.Date.Date,
                    string.IsNullOrWhiteSpace(item.Description) ? "Bill" : item.Description.Trim(),
                    SplitTransactionMath.AmountForAccount(item, account.Id)));
            }

            foreach (var item in transfers.Where(item => AffectsTransfer(item, account.Id) && item.Date.Date <= through))
            {
                if (account is MortgageAccount && item.FromAccountId == account.Id)
                    continue;
                movements.Add(new Movement(
                    item.Date.Date,
                    string.IsNullOrWhiteSpace(item.Description) ? "Payment" : item.Description.Trim(),
                    SplitTransactionMath.TransferAmountForAccount(
                        item.FromAccountId, item.ToAccountId, item.Amount, account.Id)));
            }

            var forecast = new ForecastGenerator().GenerateForecast(
                account.Id,
                DateTime.MinValue,
                through,
                transactions.GetAllRecurringSingleRules(),
                transactions.GetAllRecurringTransferRules());
            var expected = singles.Cast<BaseTransaction>().Concat(transfers).ToList();
            foreach (var row in forecast.Where(row => row.Date.Date <= through && !CoveredByExpected(row, expected)))
            {
                if (account is MortgageAccount && row.LoanAmount is null && (row.EscrowAmount is not null || row.Amount < 0))
                    continue;
                movements.Add(new Movement(
                    row.Date.Date,
                    string.IsNullOrWhiteSpace(row.Description) ? "Bill" : row.Description.Trim(),
                    row.Amount));
            }

            var statement = PayableStatements.Latest(statements);
            if (statement is not null
                && statement.DueDate.Year > 1
                && statement.DueDate.Date <= through
                && !PaymentAlreadyCreated(statement, transactions, asOf))
            {
                movements.Add(new Movement(
                    statement.DueDate.Date,
                    string.IsNullOrWhiteSpace(statement.Notes) ? "Statement due" : statement.Notes.Trim(),
                    DebtPaymentAmount(account, statement.AmountDue)));
            }

            return movements;
        }

        private static List<Movement> EscrowMovements(
            MortgageAccount account,
            ITransactionDataStore transactions,
            DateTime through)
        {
            var singles = transactions.GetAllFutureSingleTransactions().Where(item => !item.IsRealized).ToList();
            var transfers = transactions.GetAllFutureTransferTransactions().Where(item => !item.IsRealized).ToList();
            var movements = new List<Movement>();

            foreach (var item in singles.Where(item => item.Date.Date <= through))
            {
                var amount = item.AccountId == account.Id && item.MortgageSleeve == MortgageSleeve.Escrow
                    ? item.Amount
                    : item.Splits
                        .Where(split => SplitTransactionMath.AffectsEscrowBalance(split, account.Id))
                        .Sum(SplitTransactionMath.CounterpartAmount);
                if (amount == 0)
                    continue;
                movements.Add(new Movement(
                    item.Date.Date,
                    string.IsNullOrWhiteSpace(item.Description) ? "Bill" : item.Description.Trim(),
                    amount));
            }

            foreach (var item in transfers.Where(item => item.FromAccountId == account.Id && item.Date.Date <= through))
            {
                movements.Add(new Movement(
                    item.Date.Date,
                    string.IsNullOrWhiteSpace(item.Description) ? "Payment" : item.Description.Trim(),
                    SplitTransactionMath.TransferAmountForAccount(
                        item.FromAccountId, item.ToAccountId, item.Amount, account.Id)));
            }

            var forecast = new ForecastGenerator().GenerateForecast(
                account.Id,
                DateTime.MinValue,
                through,
                transactions.GetAllRecurringSingleRules(),
                transactions.GetAllRecurringTransferRules());
            var expected = singles.Cast<BaseTransaction>().Concat(transfers).ToList();
            foreach (var row in forecast.Where(row => row.Date.Date <= through && !CoveredByExpected(row, expected)))
            {
                if (row.EscrowAmount is decimal escrow && escrow != 0)
                {
                    movements.Add(new Movement(
                        row.Date.Date,
                        string.IsNullOrWhiteSpace(row.Description) ? "Bill" : row.Description.Trim(),
                        escrow));
                }
                else if (row.LoanAmount is null && row.Amount < 0)
                {
                    movements.Add(new Movement(
                        row.Date.Date,
                        string.IsNullOrWhiteSpace(row.Description) ? "Bill" : row.Description.Trim(),
                        row.Amount));
                }
            }

            return movements;
        }

        private static bool PaymentAlreadyCreated(
            AccountStatement statement,
            ITransactionDataStore transactions,
            DateTime asOf) =>
            transactions.GetAllFutureTransferTransactions().Any(item =>
                item.StatementId == statement.Id
                || (item.Origin == ExpectedOrigin.StatementPay && item.OriginId == statement.Id))
            || transactions.GetAllFutureSingleTransactions().Any(item =>
                item.Origin == ExpectedOrigin.StatementPay && item.OriginId == statement.Id)
            || PaymentPlanCoverage.Covers(transactions.GetAllRecurringTransferRules(), statement.AccountId, asOf);

        private static bool CoveredByExpected(UnifiedTransactionView row, IReadOnlyList<BaseTransaction> expected) =>
            expected.Any(item =>
            {
                var accountsMatch = item switch
                {
                    FutureSingleTransaction single => single.AccountId == row.AccountId,
                    FutureTransferTransaction transfer =>
                        transfer.FromAccountId == row.AccountId || transfer.ToAccountId == row.AccountId,
                    _ => false
                };
                return accountsMatch
                    && Math.Abs(Math.Abs(item.Amount) - Math.Abs(row.Amount)) <= RecurringRulePattern.AmountTolerance
                    && Math.Abs((item.Date.Date - row.Date.Date).TotalDays) <= BillsOrchestrator.MatchDayTolerance;
            });

        private static bool AffectsSingle(FutureSingleTransaction item, Guid accountId) =>
            SplitTransactionMath.AffectsAccount(item, accountId);

        private static bool AffectsTransfer(FutureTransferTransaction item, Guid accountId) =>
            item.FromAccountId == accountId || item.ToAccountId == accountId;

        private static decimal DebtPaymentAmount(Account account, decimal amountDue) =>
            PostedBalanceCalculator.UsesLiabilityLedger(account)
                ? Math.Abs(amountDue)
                : -Math.Abs(amountDue);

        private static decimal DisplayDelta(Account account, decimal ledgerAmount) =>
            PostedBalanceCalculator.ToDisplayBalance(account, ledgerAmount);

        private readonly record struct Movement(DateTime Date, string Description, decimal LedgerAmount);
    }
}
