using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Transactions;
using THMS.Logic.ViewModels.Finance;

namespace THMS.Tests.Logic
{
    [TestFixture]
    public class TransactionEntryDetailsTests
    {
        [Test]
        public void Describe_PostedTransferShowsBothAccountsAndTheOtherSide()
        {
            var checking = new BankAccount { Name = "WF Checking" };
            var card = new CreditAccount { Name = "Credit: Wells Fargo (Julie)" };
            var other = new PostedTransferTransaction
            {
                AccountId = card.Id,
                FromAccountId = checking.Id,
                ToAccountId = card.Id,
                Direction = TransferDirection.Incoming,
                Date = new DateTime(2026, 12, 16),
                Amount = 58.23m,
                Description = "Credit: Wells Fargo (Julie)"
            };
            var transfer = new PostedTransferTransaction
            {
                AccountId = checking.Id,
                FromAccountId = checking.Id,
                ToAccountId = card.Id,
                Direction = TransferDirection.Outgoing,
                RelatedPostedTransactionId = other.Id,
                Date = new DateTime(2026, 12, 16),
                Amount = -58.23m,
                Description = "Credit: Wells Fargo (Julie)",
                ImportedStatus = ImportedStatus.Matched,
                ExternalTransactionId = "bank-1"
            };

            var lines = TransactionEntryDetails.Describe(
                transfer,
                [checking, card],
                id => id == other.Id ? other : null);

            Assert.That(Value(lines, "Type"), Is.EqualTo("Posted transfer"));
            Assert.That(Value(lines, "From"), Is.EqualTo("WF Checking"));
            Assert.That(Value(lines, "To"), Is.EqualTo("Credit: Wells Fargo (Julie)"));
            Assert.That(Value(lines, "Direction"), Is.EqualTo("Leaves this account"));
            Assert.That(Value(lines, "This account"), Is.EqualTo("WF Checking"));
            Assert.That(Value(lines, "Status"), Is.EqualTo("Reconciled"));
            Assert.That(Value(lines, "Other side"), Does.Contain("Credit: Wells Fargo (Julie)"));
            Assert.That(Value(lines, "Other side"), Does.Contain("$58.23"));
            Assert.That(Value(lines, "Import id"), Is.EqualTo("bank-1"));
        }

        [Test]
        public void Describe_PostedTransactionShowsAccountStatusAndBankCategory()
        {
            var checking = new BankAccount { Name = "WF Checking" };
            var posted = new PostedTransaction
            {
                AccountId = checking.Id,
                Amount = -12.40m,
                Description = "Coffee",
                ImportedStatus = ImportedStatus.Unreconciled,
                PlaidCategory = "Food and Drink"
            };

            var lines = TransactionEntryDetails.Describe(posted, [checking]);

            Assert.That(Value(lines, "Type"), Is.EqualTo("Posted"));
            Assert.That(Value(lines, "Account"), Is.EqualTo("WF Checking"));
            Assert.That(Value(lines, "Status"), Is.EqualTo("Unreconciled"));
            Assert.That(Value(lines, "Bank category"), Is.EqualTo("Food and Drink"));
            Assert.That(lines.Any(line => line.Label == "Import id"), Is.False);
            Assert.That(lines.Any(line => line.Label == "From"), Is.False);
        }

        [Test]
        public void Describe_ScheduledTransferShowsSourceAndTheOtherCategory()
        {
            var checking = new BankAccount { Name = "WF Checking" };
            var card = new CreditAccount { Name = "Credit: Wells Fargo (Julie)" };
            var transfer = new FutureTransferTransaction
            {
                FromAccountId = checking.Id,
                ToAccountId = card.Id,
                Amount = 58.23m,
                Date = new DateTime(2026, 12, 16),
                Description = "Credit: Wells Fargo (Julie) payment",
                Origin = ExpectedOrigin.Pay,
                Status = ExpectedStatus.Scheduled,
                TargetCategory = "Credit Card"
            };

            var lines = TransactionEntryDetails.Describe(transfer, [checking, card]);

            Assert.That(Value(lines, "Type"), Is.EqualTo("Scheduled transfer"));
            Assert.That(Value(lines, "From"), Is.EqualTo("WF Checking"));
            Assert.That(Value(lines, "To"), Is.EqualTo("Credit: Wells Fargo (Julie)"));
            Assert.That(Value(lines, "Status"), Is.EqualTo("Scheduled"));
            Assert.That(Value(lines, "Source"), Is.EqualTo("Payment"));
            Assert.That(Value(lines, "To category"), Is.EqualTo("Credit Card"));
        }

        [Test]
        public void Describe_ScheduledTransactionShowsTheAccountAndAPostedLink()
        {
            var checking = new BankAccount { Name = "WF Checking" };
            var posted = new PostedTransaction
            {
                AccountId = checking.Id,
                Amount = -80m,
                Date = new DateTime(2026, 12, 2),
                Description = "Comcast"
            };
            var future = new FutureSingleTransaction
            {
                AccountId = checking.Id,
                Amount = -80m,
                Date = new DateTime(2026, 12, 2),
                Description = "Comcast",
                Origin = ExpectedOrigin.RecurringSingle,
                Status = ExpectedStatus.Planned,
                IsRealized = true,
                PostedTransactionId = posted.Id,
                MortgageSleeve = MortgageSleeve.Escrow
            };

            var lines = TransactionEntryDetails.Describe(
                future,
                [checking],
                id => id == posted.Id ? posted : null);

            Assert.That(Value(lines, "Type"), Is.EqualTo("Scheduled transaction"));
            Assert.That(Value(lines, "Account"), Is.EqualTo("WF Checking"));
            Assert.That(Value(lines, "Applies to"), Is.EqualTo("Escrow"));
            Assert.That(Value(lines, "Source"), Is.EqualTo("Recurring bill"));
            Assert.That(Value(lines, "Status"), Is.EqualTo("Reconciled"));
            Assert.That(Value(lines, "Posted as"), Does.Contain("Comcast"));
        }

        private static string Value(IReadOnlyList<TransactionDetailLine> lines, string label) =>
            lines.Single(line => line.Label == label).Value;
    }
}
