using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Finance.Transactions;

namespace THMS.Data.Stores
{
    public interface ITransactionDataStore
    {
        // ------------------------------------------------------------
        // Posted Transactions (single-account)
        // ------------------------------------------------------------
        void AddPostedTransaction(PostedTransaction transaction);
        void UpdatePostedTransaction(PostedTransaction transaction);
        void ReplacePostedTransaction(PostedTransaction replacement);
        void DeletePostedTransaction(Guid id);
        void DeletePostedTransactionRow(Guid id);

        PostedTransaction? GetPostedTransaction(Guid id);
        IEnumerable<PostedTransaction> GetPostedTransactions(Guid accountId);
        IEnumerable<PostedTransaction> GetPostedTransactions(DateTime start, DateTime end);
        IEnumerable<PostedTransaction> GetPostedTransactions(Guid accountId, DateTime start, DateTime end);
        decimal SumPostedAmountsBefore(Guid accountId, DateTime before);
        decimal SumPostedAmountsAfter(Guid accountId, DateTime after);
        decimal SumIncomingTransferSplitAmounts(Guid accountId, DateTime? beforeExclusive = null, DateTime? afterExclusive = null);
        decimal SumIncomingEscrowSplitAmounts(Guid accountId, DateTime? beforeExclusive = null, DateTime? afterExclusive = null);
        DateTime? GetLatestPostedTransactionDate(Guid accountId);
        IEnumerable<PostedTransaction> GetPostedTransactionsIncomingTo(Guid accountId, DateTime start, DateTime end);
        IEnumerable<PostedTransaction> GetUnreconciledPostedTransactions(Guid accountId);


        // ------------------------------------------------------------
        // Posted Transfer Transactions (ledger-level)
        // ------------------------------------------------------------
        void AddPostedTransferTransaction(PostedTransferTransaction transaction);
        void UpdatePostedTransferTransaction(PostedTransferTransaction transaction);
        /// <summary>
        /// Sets only the category columns for each posted transaction, transfer, or split.
        /// A missing transaction is left unchanged. A missing split throws, and no assignment in the batch is kept.
        /// </summary>
        IReadOnlyList<PostedCategoryWrite> AssignPostedCategories(
            IReadOnlyList<PostedCategoryAssignment> assignments,
            Guid categoryId,
            string categoryName);
        void DeletePostedTransferTransaction(Guid id);

        PostedTransferTransaction? GetPostedTransferTransaction(Guid id);
        IEnumerable<PostedTransferTransaction> GetPostedTransferTransactions(Guid accountId);
        IEnumerable<PostedTransferTransaction> GetPostedTransferTransactions(DateTime start, DateTime end);
        IEnumerable<PostedTransferTransaction> GetPostedTransferTransactions(Guid accountId, DateTime start, DateTime end);
        decimal SumPostedTransferAmountsBefore(Guid accountId, DateTime before);
        decimal SumPostedTransferAmountsAfter(Guid accountId, DateTime after);
        DateTime? GetLatestPostedTransferTransactionDate(Guid accountId);
        IEnumerable<PostedTransferTransaction> GetPostedTransferTransactionsIncomingTo(Guid accountId, DateTime start, DateTime end);
        IEnumerable<PostedTransferTransaction> GetUnreconciledPostedTransferTransactions(Guid accountId);
        IReadOnlyCollection<Guid> GetAccountIdsWithUnreconciledImports();


        // ------------------------------------------------------------
        // Future Single Transactions
        // ------------------------------------------------------------
        void AddFutureSingleTransaction(FutureSingleTransaction transaction);
        void UpdateFutureSingleTransaction(FutureSingleTransaction transaction);
        void DeleteFutureSingleTransaction(Guid id);

        FutureSingleTransaction? GetFutureSingleTransaction(Guid id);
        IEnumerable<FutureSingleTransaction> GetFutureSingleTransactions(Guid accountId);
        IEnumerable<FutureSingleTransaction> GetFutureSingleTransactions(DateTime start, DateTime end);
        List<FutureSingleTransaction> GetPlannedPayments(Guid accountId);
        List<FutureSingleTransaction> GetAllPlannedPayments();


        // ------------------------------------------------------------
        // Future Transfer Transactions
        // ------------------------------------------------------------
        void AddFutureTransferTransaction(FutureTransferTransaction transaction);
        void UpdateFutureTransferTransaction(FutureTransferTransaction transaction);
        void DeleteFutureTransferTransaction(Guid id);

        FutureTransferTransaction? GetFutureTransferTransaction(Guid id);
        IEnumerable<FutureTransferTransaction> GetFutureTransferTransactions(Guid accountId);
        IEnumerable<FutureTransferTransaction> GetFutureTransferTransactions(DateTime start, DateTime end);
        List<FutureTransferTransaction> GetPlannedTransfers(Guid accountId);
        List<FutureTransferTransaction> GetAllPlannedTransfers();


        // ------------------------------------------------------------
        // Recurring Single Transaction Rules
        // ------------------------------------------------------------
        void AddRecurringSingleRule(RecurringSingleTransactionRule rule, bool matchExistingPattern = true);
        void UpdateRecurringSingleRule(RecurringSingleTransactionRule rule);
        void DeleteRecurringSingleRule(Guid id);

        RecurringSingleTransactionRule? GetRecurringSingleRule(Guid id);
        IEnumerable<RecurringSingleTransactionRule> GetRecurringSingleRules(Guid accountId);


        // ------------------------------------------------------------
        // Recurring Transfer Rules
        // ------------------------------------------------------------
        void AddRecurringTransferRule(RecurringTransferRule rule, bool matchExistingPattern = true);
        void UpdateRecurringTransferRule(RecurringTransferRule rule);
        void DeleteRecurringTransferRule(Guid id);

        RecurringTransferRule? GetRecurringTransferRule(Guid id);
        IEnumerable<RecurringTransferRule> GetRecurringTransferRules(Guid accountId);


        // ------------------------------------------------------------
        // Expense Budget Rules
        // ------------------------------------------------------------
        void AddExpenseBudgetRule(ExpenseBudgetRule rule);
        void UpdateExpenseBudgetRule(ExpenseBudgetRule rule);
        void DeleteExpenseBudgetRule(Guid ruleId);
        ExpenseBudgetRule? GetExpenseBudgetRule(Guid ruleId);
        IEnumerable<ExpenseBudgetRule> GetExpenseBudgetRules(Guid accountId);

        // ------------------------------------------------------------
        // Expense Budget History
        // ------------------------------------------------------------
        void AddExpenseBudgetHistory(ExpenseBudgetHistory history);
        void UpdateExpenseBudgetHistory(ExpenseBudgetHistory history);
        void DeleteExpenseBudgetHistory(Guid historyId);
        ExpenseBudgetHistory? GetExpenseBudgetHistoryById(Guid historyId);
        IEnumerable<ExpenseBudgetHistory> GetExpenseBudgetHistory(Guid budgetRuleId);
        ExpenseBudgetHistory? GetActiveBudgetHistory(Guid budgetRuleId);
        IEnumerable<ExpenseBudgetHistory> GetBudgetHistoryForPeriod(Guid budgetRuleId, DateTime periodStart, DateTime periodEnd);
        void CloseBudgetHistory(Guid historyId);


        // ------------------------------------------------------------
        // Expense Categories
        // ------------------------------------------------------------
        void AddCategory(ExpenseCategory category);
        void UpdateCategory(ExpenseCategory category);
        void DeleteCategory(Guid categoryId);
        void DeactivateCategory(Guid categoryId);
        void MergeCategories(Guid keepCategoryId, Guid retireCategoryId);
        void RemoveCategory(Guid categoryId, Guid replacementCategoryId);
        ExpenseCategory? GetCategory(Guid categoryId);
        IEnumerable<ExpenseCategory> GetAllCategories(bool includeInactive = false);
        IEnumerable<ExpenseCategory> GetChildCategories(Guid parentCategoryId);
        IEnumerable<ExpenseCategory> GetCategoryTree(bool includeInactive = true);
        CategoryUsage CountCategoryUsage(Guid categoryId);
        void EnsureDefaultCategories();
        void UpsertAssignment(string normalizedDescription, Guid categoryId);
        CategoryAssignment? GetAssignment(string normalizedDescription);


        // ------------------------------------------------------------
        // Utility Queries (used by Orchestrators)
        // ------------------------------------------------------------

        // For transfer matching
        IEnumerable<PostedTransaction> GetUnmatchedPostedTransactions(Guid accountId);
        IEnumerable<PostedTransferTransaction> GetUnmatchedPostedTransferTransactions(Guid accountId);

        // For roll-off logic
        IEnumerable<FutureSingleTransaction> GetRealizedFutureSingleTransactions(DateTime cutoff);
        IEnumerable<FutureTransferTransaction> GetRealizedFutureTransferTransactions(DateTime cutoff);

        // For forecasting engine
        IEnumerable<FutureSingleTransaction> GetAllFutureSingleTransactions();
        IEnumerable<FutureTransferTransaction> GetAllFutureTransferTransactions();
        IEnumerable<RecurringSingleTransactionRule> GetAllRecurringSingleRules();
        IEnumerable<RecurringTransferRule> GetAllRecurringTransferRules();
        IEnumerable<ExpenseBudgetRule> GetAllExpenseBudgetRules();

        // ------------------------------------------------------------
        // Payment Intents
        // ------------------------------------------------------------
        void AddPaymentIntent(PaymentIntent intent);
        void UpdatePaymentIntent(PaymentIntent intent);
        void DeletePaymentIntent(Guid id);
        PaymentIntent? GetPaymentIntent(Guid id);
        IEnumerable<PaymentIntent> GetAllPaymentIntents();
        IEnumerable<PaymentIntent> GetScheduledPaymentIntents();

        // ------------------------------------------------------------
        // Reconciliations
        // ------------------------------------------------------------
        void AddReconciliation(TransactionReconciliation reconciliation);
        void DeleteReconciliation(Guid id);
        TransactionReconciliation? GetReconciliation(Guid id);
        TransactionReconciliation? GetReconciliationByImported(Guid importedTransactionId);
        IEnumerable<TransactionReconciliation> GetAllReconciliations();

        // ------------------------------------------------------------
        // Split Transaction Rows
        // ------------------------------------------------------------
        void SaveSplits(Guid parentId, IEnumerable<SplitTransactionRow> splits);
        List<SplitTransactionRow> GetSplits(Guid parentId);
        void DeleteSplits(Guid parentId);
    }
}
