using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Planning;
using THMS.Logic.Finance.Planning;
using THMS.Logic.ViewModels.Finance;

namespace THMS.Tests.Logic
{
    [TestFixture]
    public class StatementBalanceValidationTests
    {
        [Test]
        public void Build_AddsEachAmountToThePreviousStatementBalance()
        {
            var account = new BankAccount { Name = "Checking" };
            var previous = new BankStatement
            {
                StatementDate = new DateTime(2026, 9, 8),
                StatementBalance = 1000m
            };
            var statement = new BankStatement
            {
                StatementDate = new DateTime(2026, 10, 8),
                StatementBalance = 900m
            };
            var deposit = Transaction(new DateTime(2026, 10, 1), 40m, "Deposit");
            var groceries = Transaction(new DateTime(2026, 10, 1), -100m, "Groceries");
            var later = Transaction(new DateTime(2026, 10, 3), -20m, "Fuel");

            var validation = StatementBalanceValidation.Build(
                account, statement, previous, [groceries, later, deposit]);

            Assert.That(validation.OpeningBalance, Is.EqualTo(1000m));
            Assert.That(validation.Rows.Select(row => row.Description), Is.EqualTo(new[] { "Deposit", "Groceries", "Fuel" }));
            Assert.That(validation.Rows.Select(row => row.Balance), Is.EqualTo(new[] { 1040m, 940m, 920m }));
            Assert.That(validation.EndingBalance, Is.EqualTo(920m));
            Assert.That(validation.Difference, Is.EqualTo(20m));
        }

        [Test]
        public void Build_KeepsCreditChargesNegativeSoTheyIncreaseTheAmountOwed()
        {
            var account = new CreditAccount { Name = "Card" };
            var previous = new CreditCardStatement
            {
                StatementDate = new DateTime(2026, 9, 8),
                StatementBalance = -200m
            };
            var statement = new CreditCardStatement
            {
                StatementDate = new DateTime(2026, 10, 8),
                StatementBalance = -215m
            };
            var charge = Transaction(new DateTime(2026, 9, 20), -40m, "Store");
            var payment = Transaction(new DateTime(2026, 9, 20), 25m, "Payment");

            var validation = StatementBalanceValidation.Build(
                account, statement, previous, [payment, charge]);

            Assert.That(validation.Rows.Select(row => (row.Description, row.Amount, row.Balance)), Is.EqualTo(new[]
            {
                ("Payment", 25m, -175m),
                ("Store", -40m, -215m)
            }));
            Assert.That(validation.Difference, Is.EqualTo(0m));
        }

        [Test]
        public void Build_WithNoTransactions_ComparesTheStartingBalanceToTheStatement()
        {
            var account = new LoanAccount { Name = "Auto" };
            var previous = new LoanStatement
            {
                StatementDate = new DateTime(2026, 8, 1),
                StatementBalance = -8000m
            };
            var statement = new LoanStatement
            {
                StatementDate = new DateTime(2026, 9, 1),
                StatementBalance = -7900m
            };

            var validation = StatementBalanceValidation.Build(account, statement, previous, []);

            Assert.That(validation.Rows, Is.Empty);
            Assert.That(validation.EndingBalance, Is.EqualTo(-8000m));
            Assert.That(validation.Difference, Is.EqualTo(-100m));
        }

        [Test]
        public void Build_SplitsAMortgageStatementIntoLoanAndEscrow()
        {
            var account = new MortgageAccount { Name = "House" };
            var previous = new MortgageStatement
            {
                StatementDate = new DateTime(2026, 4, 3),
                StatementBalance = -48084.98m,
                EscrowBalance = 800m
            };
            var statement = new MortgageStatement
            {
                StatementDate = new DateTime(2026, 5, 5),
                StatementBalance = -46395.08m,
                EscrowBalance = 2252.10m
            };
            var payment = new UnifiedTransactionView
            {
                Id = Guid.NewGuid(),
                Date = new DateTime(2026, 5, 1),
                Description = "ROUNDPOINT MTG PAYMENTS",
                Amount = 1805.10m,
                LoanAmount = 1805.10m,
                EscrowAmount = 1452.10m
            };
            var interest = new UnifiedTransactionView
            {
                Id = Guid.NewGuid(),
                Date = new DateTime(2026, 5, 1),
                Description = "Mortgage Interest",
                Amount = -115.20m,
                LoanAmount = -115.20m
            };
            var tax = new UnifiedTransactionView
            {
                Id = Guid.NewGuid(),
                Date = new DateTime(2026, 4, 20),
                Description = "County tax",
                Amount = -400m,
                EscrowAmount = -400m
            };

            var loan = StatementBalanceValidation.Build(account, statement, previous, [payment, interest, tax]);
            var escrow = StatementBalanceValidation.BuildEscrow(account, statement, previous, [payment, interest, tax]);

            Assert.That(loan.Rows.Select(row => row.Description), Is.EqualTo(new[] { "ROUNDPOINT MTG PAYMENTS", "Mortgage Interest" }));
            Assert.That(loan.EndingBalance, Is.EqualTo(-46395.08m));
            Assert.That(loan.Difference, Is.EqualTo(0m));
            Assert.That(escrow, Is.Not.Null);
            Assert.That(escrow!.OpeningBalance, Is.EqualTo(800m));
            Assert.That(escrow.Rows.Select(row => (row.Description, row.Amount)), Is.EqualTo(new[]
            {
                ("County tax", -400m),
                ("ROUNDPOINT MTG PAYMENTS", 1452.10m)
            }));
            Assert.That(escrow.EndingBalance, Is.EqualTo(1852.10m));
            Assert.That(escrow.StatementBalance, Is.EqualTo(2252.10m));
            Assert.That(escrow.Difference, Is.EqualTo(-400m));
        }

        private static UnifiedTransactionView Transaction(DateTime date, decimal amount, string description) => new()
        {
            Id = Guid.NewGuid(),
            Date = date,
            Amount = amount,
            Description = description
        };
    }
}
