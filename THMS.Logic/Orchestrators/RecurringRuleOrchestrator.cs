using THMS.Data.Stores;
using THMS.Domain.Finance.Transactions;
using THMS.Logic.Orchestrators.Finance;

namespace THMS.Logic.Orchestrators
{
    public class RecurringRuleOrchestrator
    {
        private readonly ITransactionDataStore _store;

        public RecurringRuleOrchestrator()
            : this(new DataStoreFactory().GetTransactionStore())
        {
        }

        public RecurringRuleOrchestrator(ITransactionDataStore store)
        {
            _store = store;
        }

        public List<RecurringSingleTransactionRule> GetSingleRules(Guid accountId) =>
            _store.GetRecurringSingleRules(accountId).ToList();

        public List<RecurringSingleTransactionRule> GetAllSingleRules() =>
            _store.GetAllRecurringSingleRules().ToList();

        public List<RecurringTransferRule> GetTransferRules(Guid accountId) =>
            _store.GetRecurringTransferRules(accountId).ToList();

        public List<RecurringTransferRule> GetAllTransferRules() =>
            _store.GetAllRecurringTransferRules().ToList();

        public RecurringSingleTransactionRule? GetSingleRule(Guid ruleId) =>
            _store.GetRecurringSingleRule(ruleId);

        public RecurringTransferRule? GetTransferRule(Guid ruleId) =>
            _store.GetRecurringTransferRule(ruleId);

        public IEnumerable<ExpenseCategory> GetCategories()
        {
            _store.EnsureDefaultCategories();
            return _store.GetAllCategories();
        }

        public DateTime? GetNextPaymentDate(Guid accountId)
        {
            var dates = GetAllSingleRules()
                .Where(r => r.IsActive &&
                    (r.AccountId == accountId || r.Splits.Any(s => SplitTransactionMath.IsTransferTo(s, accountId))))
                .Select(r => r.NextOccurrence)
                .Concat(GetTransferRules(accountId).Where(r => r.IsActive).Select(r => r.NextOccurrence))
                .ToList();

            return dates.Count == 0 ? null : dates.Min();
        }

        public void AddSingleRule(RecurringSingleTransactionRule rule, bool matchExistingPattern = true)
        {
            ArgumentNullException.ThrowIfNull(rule);
            if (rule.Id == Guid.Empty)
                rule.Id = Guid.NewGuid();
            rule.IsUserCreated = true;
            _store.AddRecurringSingleRule(rule, matchExistingPattern);
            Rematerialize(rule.Id, rule);
        }

        public void UpdateSingleRule(RecurringSingleTransactionRule rule)
        {
            ArgumentNullException.ThrowIfNull(rule);
            _store.UpdateRecurringSingleRule(rule);
            Rematerialize(rule.Id, rule);
        }

        public void DeleteSingleRule(Guid ruleId)
        {
            new ReconciliationOrchestrator(_store).DropUnmatchedForRule(ruleId);
            _store.DeleteRecurringSingleRule(ruleId);
        }

        public void AddTransferRule(RecurringTransferRule rule, bool matchExistingPattern = true)
        {
            ArgumentNullException.ThrowIfNull(rule);
            if (rule.Id == Guid.Empty)
                rule.Id = Guid.NewGuid();
            rule.IsUserCreated = true;
            _store.AddRecurringTransferRule(rule, matchExistingPattern);
            Rematerialize(rule.Id, rule);
        }

        public void UpdateTransferRule(RecurringTransferRule rule)
        {
            ArgumentNullException.ThrowIfNull(rule);
            _store.UpdateRecurringTransferRule(rule);
            Rematerialize(rule.Id, rule);
        }

        public void DeleteTransferRule(Guid ruleId)
        {
            new ReconciliationOrchestrator(_store).DropUnmatchedForRule(ruleId);
            _store.DeleteRecurringTransferRule(ruleId);
        }

        private void Rematerialize(Guid ruleId, RecurringSingleTransactionRule rule)
        {
            var reconciliation = new ReconciliationOrchestrator(_store);
            reconciliation.DropUnmatchedForRule(ruleId);
            reconciliation.MaterializeRule(rule);
        }

        private void Rematerialize(Guid ruleId, RecurringTransferRule rule)
        {
            var reconciliation = new ReconciliationOrchestrator(_store);
            reconciliation.DropUnmatchedForRule(ruleId);
            reconciliation.MaterializeRule(rule);
        }
    }
}
