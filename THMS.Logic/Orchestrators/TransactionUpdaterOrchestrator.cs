using THMS.Data.Stores;
using THMS.Domain.Finance;
using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Transactions;
using THMS.Logic.Finance.Forecast;
using THMS.Logic.Finance.Model;
using THMS.Logic.Finance.Recurrence;
using THMS.Logic.Finance.Transfer;
using THMS.Logic.Orchestrators.Finance;

namespace THMS.Logic.Orchestrators
{
    public class TransactionUpdaterOrchestrator
    {
        private readonly IAccountDataStore _accountStore;
        private readonly ITransactionDataStore _transactionStore;
        private readonly IAccountStatementDataStore _statements;

        private readonly TransferDetector _transferDetector = new();
        private readonly RecurringDetector _recurringDetector = new();
        private readonly BudgetOrchestrator _budgetOrchestrator;

        private const bool EnableRecurringDetector = false;
        private const int RecurrenceMonths = 13;
        private const int TransferLookbackDays = 3;
        private const int InactiveGraceDays = 30;

        public TransactionUpdaterOrchestrator()
            : this(
                new DataStoreFactory().GetAccountStore(),
                new DataStoreFactory().GetTransactionStore())
        {
        }

        public TransactionUpdaterOrchestrator(
            IAccountDataStore accountStore,
            ITransactionDataStore transactionStore)
            : this(accountStore, transactionStore, new DataStoreFactory().GetAccountStatementStore())
        {
        }

        public TransactionUpdaterOrchestrator(
            IAccountDataStore accountStore,
            ITransactionDataStore transactionStore,
            IAccountStatementDataStore statements)
        {
            _accountStore = accountStore;
            _transactionStore = transactionStore;
            _statements = statements;
            _budgetOrchestrator = new BudgetOrchestrator(transactionStore, accountStore);
        }

        public UpdaterResult RunLedgerUpdate()
        {
            var result = new UpdaterResult();

            var accounts = _accountStore.GetAllAccounts().ToList();
            result.AccountsUpdated = accounts.Count;

            var activeAccounts = new List<(Guid AccountId, DateTime LatestTransfer, DateTime LatestPosted)>();

            foreach (var account in accounts)
            {
                var latestPosted = _transactionStore.GetLatestPostedTransactionDate(account.Id);
                var latestTransfer = _transactionStore.GetLatestPostedTransferTransactionDate(account.Id);

                if (latestPosted is null || latestTransfer is null)
                    continue;

                if (latestPosted.Value >= latestTransfer.Value.AddDays(-InactiveGraceDays))
                {
                    activeAccounts.Add((account.Id, latestTransfer.Value, latestPosted.Value));
                }
            }

            if (activeAccounts.Any())
            {
                var earliestLatestTransfer = activeAccounts.Min(a => a.LatestTransfer);
                var transferStart = earliestLatestTransfer.AddDays(-TransferLookbackDays);
                var transferEnd = activeAccounts.Max(a => a.LatestPosted);

                var recentPosted = _transactionStore.GetPostedTransactions(transferStart, transferEnd).ToList();

                _transferDetector.DetectTransfers(recentPosted);

                var savedTransferIds = new HashSet<Guid>();
                foreach (var transfer in _transferDetector.Detected)
                {
                    if (!savedTransferIds.Add(transfer.Id))
                        continue;
                    if (_transactionStore.GetPostedTransferTransaction(transfer.Id) is not null)
                        continue;
                    if (_transactionStore.GetPostedTransaction(transfer.Id) is not null)
                        _transactionStore.ReplacePostedTransaction(transfer);
                    else
                        _transactionStore.AddPostedTransferTransaction(transfer);
                }

                result.TransfersDetected = _transferDetector.Detected.Count;
            }

            DropPostedRowsCopiedIntoTransfers();

            foreach (var account in accounts)
            {
                var latestPostedDate = _transactionStore.GetLatestPostedTransactionDate(account.Id);
                if (latestPostedDate is not null)
                {
                    var existingSingleRules = _transactionStore.GetRecurringSingleRules(account.Id).ToList();
                    var existingTransferRules = _transactionStore.GetRecurringTransferRules(account.Id).ToList();
                    var newSingleRules = new List<RecurringSingleTransactionRule>();
                    var newTransferRules = new List<RecurringTransferRule>();

                    if (EnableRecurringDetector)
                    {
                        var recurrenceStart = latestPostedDate.Value.AddMonths(-RecurrenceMonths);
                        var posted = _transactionStore.GetPostedTransactions(account.Id)
                            .Where(t => t.Date >= recurrenceStart && t.Date <= latestPostedDate.Value)
                            .ToList();
                        var postedTransfers = _transactionStore.GetPostedTransferTransactions(account.Id)
                            .Where(t => t.Date >= recurrenceStart && t.Date <= latestPostedDate.Value)
                            .ToList();

                        foreach (var duplicateId in RecurringDetector.DuplicateAutoRuleIds(
                            _transactionStore.GetRecurringSingleRules(account.Id)))
                            _transactionStore.DeleteRecurringSingleRule(duplicateId);

                        foreach (var duplicateId in RecurringDetector.DuplicateAutoRuleIds(
                            _transactionStore.GetRecurringTransferRules(account.Id)))
                            _transactionStore.DeleteRecurringTransferRule(duplicateId);

                        existingSingleRules = _transactionStore.GetRecurringSingleRules(account.Id).ToList();
                        existingTransferRules = _transactionStore.GetRecurringTransferRules(account.Id).ToList();

                        newSingleRules = _recurringDetector.DetectRecurringSingles(posted, existingSingleRules);
                        newTransferRules = _recurringDetector.DetectRecurringTransfers(postedTransfers, existingTransferRules);

                        result.RecurringRulesUpdated += newSingleRules.Count + newTransferRules.Count;

                        foreach (var r in newSingleRules)
                            _transactionStore.AddRecurringSingleRule(r);

                        foreach (var r in existingSingleRules.Where(r => !r.IsUserCreated))
                            _transactionStore.UpdateRecurringSingleRule(r);

                        foreach (var r in newTransferRules)
                            _transactionStore.AddRecurringTransferRule(r);

                        foreach (var r in existingTransferRules.Where(r => !r.IsUserCreated))
                            _transactionStore.UpdateRecurringTransferRule(r);
                    }

                    result.ForecastUpdated = true;
                    result.RollOffCompleted = true;
                }

                RefreshPostedBalance(account);
            }

            _budgetOrchestrator.RefreshAllActive();

            var reconciliation = new ReconciliationOrchestrator(_transactionStore, accounts: _accountStore);
            reconciliation.MaterializePlannedFromRules();
            reconciliation.RecommendMatches();

            return result;
        }

        private void DropPostedRowsCopiedIntoTransfers()
        {
            var transferIds = _transactionStore
                .GetPostedTransferTransactions(DateTime.MinValue, DateTime.MaxValue)
                .Select(t => t.Id)
                .ToHashSet();
            if (transferIds.Count == 0)
                return;

            foreach (var posted in _transactionStore.GetPostedTransactions(DateTime.MinValue, DateTime.MaxValue))
            {
                if (transferIds.Contains(posted.Id))
                    _transactionStore.DeletePostedTransactionRow(posted.Id);
            }
        }

        private void RefreshPostedBalance(Account account)
        {
            var statements = _statements.GetForAccount(account.Id);
            if (!PostedBalanceCalculator.TryResolveAnchor(account, statements, out var anchor))
                return;

            ApplyAnchor(account, anchor);
        }

        private void ApplyAnchor(Account account, PostedBalanceAnchor anchor)
        {
            var activity = _transactionStore.SumPostedAmountsAfter(account.Id, anchor.AsOf)
                + _transactionStore.SumPostedTransferAmountsAfter(account.Id, anchor.AsOf)
                + _transactionStore.SumIncomingTransferSplitAmounts(account.Id, afterExclusive: anchor.AsOf);
            if (account is MortgageAccount)
            {
                activity = MortgageAccountBalances.WithoutEscrowSleeve(
                    activity,
                    _transactionStore.GetPostedTransactions(account.Id),
                    anchor.AsOf,
                    _transactionStore.GetPostedTransferTransactions(account.Id));
            }
            var balance = PostedBalanceCalculator.ComputeFromAnchor(anchor, activity);
            PostedBalanceCalculator.ApplyLedgerBalance(account, balance);
            account.BalanceAsOf = DateTime.Today;
            _accountStore.UpsertAccount(account);
        }
    }
}
