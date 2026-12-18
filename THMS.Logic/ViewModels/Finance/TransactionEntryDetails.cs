using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Transactions;

namespace THMS.Logic.ViewModels.Finance
{
    public sealed record TransactionDetailLine(string Label, string Value);

    public static class TransactionEntryDetails
    {
        public static IReadOnlyList<TransactionDetailLine> Describe(
            BaseTransaction transaction,
            IEnumerable<Account> accounts,
            Func<Guid, BaseTransaction?>? lookup = null)
        {
            var byId = accounts.ToDictionary(account => account.Id);
            lookup ??= _ => null;
            return transaction switch
            {
                PostedTransferTransaction transfer => PostedTransfer(transfer, byId, lookup),
                PostedTransaction posted => Posted(posted, byId),
                FutureTransferTransaction futureTransfer => FutureTransfer(futureTransfer, byId, lookup),
                FutureSingleTransaction future => FutureSingle(future, byId, lookup),
                _ => []
            };
        }

        private static List<TransactionDetailLine> Posted(
            PostedTransaction posted,
            IReadOnlyDictionary<Guid, Account> accounts)
        {
            var lines = new List<TransactionDetailLine>();
            Add(lines, "Type", "Posted");
            Add(lines, "Account", AccountName(accounts, posted.AccountId));
            AddSleeve(lines, posted);
            Add(lines, "Status", posted.DisplayStatus);
            Add(lines, "Bank category", posted.PlaidCategory);
            Add(lines, "Import id", posted.ExternalTransactionId);
            return lines;
        }

        private static List<TransactionDetailLine> PostedTransfer(
            PostedTransferTransaction transfer,
            IReadOnlyDictionary<Guid, Account> accounts,
            Func<Guid, BaseTransaction?> lookup)
        {
            var lines = new List<TransactionDetailLine>();
            Add(lines, "Type", "Posted transfer");
            Add(lines, "From", AccountName(accounts, transfer.FromAccountId));
            Add(lines, "To", AccountName(accounts, transfer.ToAccountId));
            Add(lines, "Direction", transfer.Direction == TransferDirection.Outgoing
                ? "Leaves this account"
                : "Arrives in this account");
            Add(lines, "This account", AccountName(accounts, transfer.AccountId));
            AddSleeve(lines, transfer);
            Add(lines, "Status", transfer.DisplayStatus);
            if (transfer.RelatedPostedTransactionId != Guid.Empty)
                Add(lines, "Other side", Summarize(lookup(transfer.RelatedPostedTransactionId), accounts) ?? "Linked");
            Add(lines, "Bank category", transfer.PlaidCategory);
            Add(lines, "Import id", transfer.ExternalTransactionId);
            return lines;
        }

        private static List<TransactionDetailLine> FutureSingle(
            FutureSingleTransaction future,
            IReadOnlyDictionary<Guid, Account> accounts,
            Func<Guid, BaseTransaction?> lookup)
        {
            var lines = new List<TransactionDetailLine>();
            Add(lines, "Type", "Scheduled transaction");
            Add(lines, "Account", AccountName(accounts, future.AccountId));
            AddSleeve(lines, future);
            Add(lines, "Status", future.DisplayStatus());
            Add(lines, "Source", OriginLabel(future.Origin));
            Add(lines, "Note", future.PlanningNote);
            if (future.PostedTransactionId is Guid postedId && postedId != Guid.Empty)
                Add(lines, "Posted as", Summarize(lookup(postedId), accounts) ?? "Linked");
            return lines;
        }

        private static List<TransactionDetailLine> FutureTransfer(
            FutureTransferTransaction transfer,
            IReadOnlyDictionary<Guid, Account> accounts,
            Func<Guid, BaseTransaction?> lookup)
        {
            var lines = new List<TransactionDetailLine>();
            Add(lines, "Type", "Scheduled transfer");
            Add(lines, "From", AccountName(accounts, transfer.FromAccountId));
            Add(lines, "To", AccountName(accounts, transfer.ToAccountId));
            Add(lines, "Status", transfer.DisplayStatus());
            Add(lines, "Source", OriginLabel(transfer.Origin));
            Add(lines, "To category", transfer.TargetCategory);
            Add(lines, "Note", transfer.PlanningNote);
            if (transfer.PostedFromTransactionId is Guid fromId && fromId != Guid.Empty)
                Add(lines, "Posted from", Summarize(lookup(fromId), accounts) ?? "Linked");
            if (transfer.PostedToTransactionId is Guid toId && toId != Guid.Empty)
                Add(lines, "Posted to", Summarize(lookup(toId), accounts) ?? "Linked");
            return lines;
        }

        private static void AddSleeve(List<TransactionDetailLine> lines, BaseSingleAccountTransaction transaction)
        {
            var sleeve = transaction.MortgageSleeve switch
            {
                MortgageSleeve.Loan => "Loan",
                MortgageSleeve.Escrow => "Escrow",
                _ => null
            };
            Add(lines, "Applies to", sleeve);
        }

        private static string OriginLabel(ExpectedOrigin origin) =>
            origin switch
            {
                ExpectedOrigin.Manual => "Entered",
                ExpectedOrigin.RecurringSingle => "Recurring bill",
                ExpectedOrigin.RecurringTransfer => "Recurring transfer",
                ExpectedOrigin.StatementPay => "Statement",
                ExpectedOrigin.Pay => "Payment",
                _ => origin.ToString()
            };

        private static string? Summarize(BaseTransaction? transaction, IReadOnlyDictionary<Guid, Account> accounts)
        {
            if (transaction is null)
                return null;

            var accountId = transaction switch
            {
                BaseSingleAccountTransaction single => single.AccountId,
                FutureTransferTransaction transfer => transfer.ToAccountId,
                _ => Guid.Empty
            };
            var description = string.IsNullOrWhiteSpace(transaction.Description) ? null : transaction.Description.Trim();
            var parts = new[]
            {
                AccountName(accounts, accountId),
                description,
                $"{transaction.Amount:c2} on {transaction.Date:d}"
            };
            return string.Join(" · ", parts.Where(part => !string.IsNullOrWhiteSpace(part)));
        }

        private static string? AccountName(IReadOnlyDictionary<Guid, Account> accounts, Guid id) =>
            id != Guid.Empty && accounts.TryGetValue(id, out var account) && !string.IsNullOrWhiteSpace(account.Name)
                ? account.Name
                : null;

        private static void Add(List<TransactionDetailLine> lines, string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                lines.Add(new TransactionDetailLine(label, value.Trim()));
        }
    }
}
