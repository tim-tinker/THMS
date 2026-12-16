using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Finance.Transactions;

namespace THMS.Logic.ViewModels.Finance
{
    public class BillRow
    {
        public bool Pay { get; set; }
        public Guid? IntentId { get; set; }
        public PaymentIntentSource Source { get; set; }
        public Guid? SourceId { get; set; }
        public Guid DestinationAccountId { get; set; }
        public string DestinationName { get; set; } = "";
        public string WebsiteUrl { get; set; } = "";
        public Guid FundingAccountId { get; set; }
        public string FundingName { get; set; } = "";
        public Guid? OtherAccountId { get; set; }
        public string OtherAccountName { get; set; } = "";
        public string OtherWebsiteUrl { get; set; } = "";
        public bool CanChoosePayFrom { get; set; }
        public string Kind { get; set; } = "";
        public DateTime DueDate { get; set; }
        public decimal Amount { get; set; }
        public string Status { get; set; } = BillStatuses.Due;
        public string Notes { get; set; } = "";
        public Guid? StatementId { get; set; }
        public Guid? PaymentCategoryId { get; set; }
    }

    public sealed class PayFromChoice
    {
        public static PayFromChoice Unspecified { get; } = new() { Id = Guid.Empty, Name = "" };

        public Guid Id { get; init; }
        public string Name { get; init; } = "";

        public static string DisplayName(Account account) =>
            account is MortgageAccount ? $"{account.Name} escrow" : account.Name;

        public static PayFromChoice From(Account account) =>
            new() { Id = account.Id, Name = DisplayName(account) };

        public static bool IsFundingSource(Account destination, Account source)
        {
            if (source.Id == destination.Id)
                return false;
            return destination is CreditAccount or LoanAccount or MortgageAccount
                ? source is BankAccount
                : source is BankAccount or CreditAccount or MortgageAccount;
        }
    }

    public static class BillStatuses
    {
        public const string Due = "Due";
        public const string Scheduled = "Scheduled";
        public const string Pending = "Pending";
    }

    public sealed class BillDraft
    {
        public PaymentIntentSource? Source { get; init; }
        public Guid? RuleId { get; init; }
        public Guid? ExpectedId { get; init; }
        public Guid BillAccountId { get; init; }
        public string Description { get; init; } = "";
        public decimal Amount { get; init; }
        public Guid? BillCategoryId { get; init; }
        public DateTime Date { get; init; }
        public Guid? CreditAccountId { get; init; }
        public Guid? CreditCategoryId { get; init; }
        public RecurrenceFrequency? Frequency { get; init; }
        public List<SplitTransactionRow> Splits { get; init; } = [];
    }

    public static class BillKinds
    {
        public const string Statement = "Statement";
        public const string Recurring = "Recurring";
        public const string Transfer = "Transfer";
        public const string Manual = "Manual";
    }
}
