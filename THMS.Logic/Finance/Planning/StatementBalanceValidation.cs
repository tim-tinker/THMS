using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Planning;
using THMS.Logic.Finance.Model;
using THMS.Logic.ViewModels.Finance;

namespace THMS.Logic.Finance.Planning
{
    public static class StatementBalanceValidation
    {
        public static StatementValidation Build(
            Account account,
            AccountStatement statement,
            AccountStatement previous,
            IEnumerable<UnifiedTransactionView> transactions)
        {
            ArgumentNullException.ThrowIfNull(account);
            ArgumentNullException.ThrowIfNull(statement);
            ArgumentNullException.ThrowIfNull(previous);
            ArgumentNullException.ThrowIfNull(transactions);

            return Assemble(
                previous.StatementDate,
                BalanceOf(previous),
                statement.StatementDate,
                BalanceOf(statement),
                account is MortgageAccount
                    ? SleeveAmounts(transactions, loan: true)
                    : DisplayAmounts(account, transactions));
        }

        public static StatementValidation? BuildEscrow(
            Account account,
            AccountStatement statement,
            AccountStatement previous,
            IEnumerable<UnifiedTransactionView> transactions)
        {
            if (account is not MortgageAccount
                || statement is not MortgageStatement current
                || previous is not MortgageStatement prior)
                return null;

            return Assemble(
                prior.StatementDate,
                prior.EscrowBalance,
                current.StatementDate,
                current.EscrowBalance,
                SleeveAmounts(transactions, loan: false));
        }

        private static StatementValidation Assemble(
            DateTime previousDate,
            decimal opening,
            DateTime statementDate,
            decimal statementBalance,
            IEnumerable<(DateTime Date, string Description, decimal Amount)> amounts)
        {
            var balance = opening;
            var rows = new List<StatementValidationRow>();
            foreach (var item in amounts)
            {
                balance += item.Amount;
                rows.Add(new StatementValidationRow
                {
                    Date = item.Date,
                    Description = item.Description,
                    Amount = item.Amount,
                    Balance = balance
                });
            }

            return new StatementValidation
            {
                PreviousStatementDate = previousDate.Date,
                OpeningBalance = opening,
                StatementDate = statementDate.Date,
                StatementBalance = statementBalance,
                Rows = rows,
                EndingBalance = balance
            };
        }

        public static decimal BalanceOf(AccountStatement statement) => statement switch
        {
            BankStatement bank => bank.StatementBalance,
            InvestmentStatement investment => investment.StatementBalance,
            LoanStatement loan => loan.StatementBalance,
            MortgageStatement mortgage => mortgage.StatementBalance,
            CreditCardStatement card => card.StatementBalance,
            UtilityStatement utility => utility.StatementBalance,
            _ => 0m
        };

        private static IEnumerable<(DateTime Date, string Description, decimal Amount)> DisplayAmounts(
            Account account,
            IEnumerable<UnifiedTransactionView> transactions) =>
            transactions
                .Select(view => (
                    view.Date.Date,
                    Description: string.IsNullOrWhiteSpace(view.Description) ? "" : view.Description.Trim(),
                    Amount: PostedBalanceCalculator.ToDisplayBalance(account, view.Amount),
                    view.Id))
                .OrderBy(item => item.Date)
                .ThenByDescending(item => item.Amount)
                .ThenBy(item => item.Id)
                .Select(item => (item.Date, item.Description, item.Amount));

        private static IEnumerable<(DateTime Date, string Description, decimal Amount)> SleeveAmounts(
            IEnumerable<UnifiedTransactionView> transactions,
            bool loan) =>
            transactions
                .Select(view => (
                    view.Date.Date,
                    Description: string.IsNullOrWhiteSpace(view.Description) ? "" : view.Description.Trim(),
                    Amount: loan ? LoanAmount(view) : EscrowAmount(view),
                    view.Id))
                .Where(item => item.Amount is decimal)
                .OrderBy(item => item.Date)
                .ThenByDescending(item => item.Amount)
                .ThenBy(item => item.Id)
                .Select(item => (item.Date, item.Description, item.Amount!.Value));

        private static decimal? LoanAmount(UnifiedTransactionView view)
        {
            if (view.LoanAmount is decimal loan)
                return loan;
            return view.EscrowAmount is null ? view.Amount : null;
        }

        private static decimal? EscrowAmount(UnifiedTransactionView view) =>
            view.EscrowAmount is decimal escrow && escrow != 0 ? escrow : null;
    }
}
