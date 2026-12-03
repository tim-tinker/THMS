using THMS.Domain.Finance.Transactions;
using THMS.Logic.ViewModels.Finance;

namespace THMS.Logic.Finance.Recurrence
{
    public static class RecurringRuleCatalog
    {
        public static List<RecurringRuleRow> List(
            IEnumerable<RecurringSingleTransactionRule> singles,
            IEnumerable<RecurringTransferRule> transfers,
            IReadOnlyDictionary<Guid, string> accountNames)
        {
            ArgumentNullException.ThrowIfNull(singles);
            ArgumentNullException.ThrowIfNull(transfers);
            ArgumentNullException.ThrowIfNull(accountNames);

            var rows = new List<RecurringRuleRow>();
            foreach (var rule in singles)
                rows.Add(FromSingle(rule, accountNames));
            foreach (var rule in transfers)
                rows.Add(FromTransfer(rule, accountNames));

            return rows
                .OrderBy(row => row.Next)
                .ThenBy(row => row.Description, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static RecurringRuleRow FromSingle(
            RecurringSingleTransactionRule rule,
            IReadOnlyDictionary<Guid, string> accountNames) =>
            new()
            {
                RuleId = rule.Id,
                IsTransfer = false,
                Description = rule.Description?.Trim() ?? "",
                Kind = "Transaction",
                Account = Name(accountNames, rule.AccountId),
                To = OtherAccounts(rule, accountNames),
                Amount = rule.Amount,
                Frequency = FrequencyLabel(rule.Frequency),
                Next = rule.NextOccurrence.Date,
                Last = rule.LastOccurrence?.Date,
                End = rule.EndDate?.Date,
                Active = rule.IsActive ? "Active" : "Inactive"
            };

        private static RecurringRuleRow FromTransfer(
            RecurringTransferRule rule,
            IReadOnlyDictionary<Guid, string> accountNames) =>
            new()
            {
                RuleId = rule.Id,
                IsTransfer = true,
                Description = rule.Description?.Trim() ?? "",
                Kind = rule.IsPaymentPlan ? "Payment plan" : "Transfer",
                Account = Name(accountNames, rule.FromAccountId),
                To = Name(accountNames, rule.ToAccountId),
                Amount = rule.Amount,
                Frequency = FrequencyLabel(rule.Frequency),
                Next = rule.NextOccurrence.Date,
                Last = rule.LastOccurrence?.Date,
                End = rule.EndDate?.Date,
                Active = rule.IsActive ? "Active" : "Inactive"
            };

        private static string OtherAccounts(
            RecurringSingleTransactionRule rule,
            IReadOnlyDictionary<Guid, string> accountNames)
        {
            var names = new List<string>();
            foreach (var split in rule.Splits)
            {
                if (split.Type != SplitType.Transfer)
                    continue;
                var id = split.ToAccountId ?? split.TransferAccountId;
                if (id is not Guid accountId || accountId == Guid.Empty || accountId == rule.AccountId)
                    continue;
                var name = Name(accountNames, accountId);
                if (name.Length > 0 && !names.Contains(name, StringComparer.OrdinalIgnoreCase))
                    names.Add(name);
            }

            return string.Join(", ", names);
        }

        private static string Name(IReadOnlyDictionary<Guid, string> accountNames, Guid accountId) =>
            accountNames.TryGetValue(accountId, out var name) ? name : "";

        private static string FrequencyLabel(RecurrenceFrequency frequency) => frequency switch
        {
            RecurrenceFrequency.Weekly => "Weekly",
            RecurrenceFrequency.BiWeekly => "Biweekly",
            RecurrenceFrequency.Quarterly => "Quarterly",
            RecurrenceFrequency.Yearly => "Yearly",
            _ => "Monthly"
        };
    }
}
