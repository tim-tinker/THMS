namespace THMS.Logic.ViewModels.Finance
{
    public sealed class RecurringRuleRow
    {
        public Guid RuleId { get; init; }
        public bool IsTransfer { get; init; }
        public string Description { get; init; } = "";
        public string Kind { get; init; } = "";
        public string Account { get; init; } = "";
        public string To { get; init; } = "";
        public decimal Amount { get; init; }
        public string Frequency { get; init; } = "";
        public DateTime Next { get; init; }
        public DateTime? Last { get; init; }
        public DateTime? End { get; init; }
        public string Active { get; init; } = "";
    }
}
