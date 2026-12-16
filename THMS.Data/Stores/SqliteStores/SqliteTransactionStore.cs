using Microsoft.Data.Sqlite;
using THMS.Data.Stores.SqlTables;
using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Finance.Transactions;

namespace THMS.Data.Stores.SqliteStores
{
    public class SqliteTransactionStore
    {
        private readonly PostedTransactionsTable _posted = new();
        private readonly PostedTransferTransactionsTable _postedTransfers = new();
        private readonly FutureSingleTransactionsTable _futureSingles = new();
        private readonly FutureTransferTransactionsTable _futureTransfers = new();
        private readonly RecurringSingleTransactionRulesTable _recurringSingles = new();
        private readonly RecurringTransferRulesTable _recurringTransfers = new();
        private readonly ExpenseBudgetRulesTable _expenseBudgetRules = new();
        private readonly ExpenseBudgetHistoryTable _expenseBudgetHistory = new();
        private readonly ExpenseCategoriesTable _categories = new();
        private readonly CategoryAssignmentHistoryTable _assignments = new();
        private readonly SplitTransactionRowsTable _splits = new();
        private readonly PaymentIntentsTable _paymentIntents = new();
        private readonly TransactionReconciliationsTable _reconciliations = new();

        public void InitializeSchema(SqliteConnection conn)
        {
            _posted.InitializeSchema(conn);
            _postedTransfers.InitializeSchema(conn);
            _futureSingles.InitializeSchema(conn);
            _futureTransfers.InitializeSchema(conn);
            _recurringSingles.InitializeSchema(conn);
            _recurringTransfers.InitializeSchema(conn);
            _expenseBudgetRules.InitializeSchema(conn);
            _expenseBudgetHistory.InitializeSchema(conn);
            _categories.InitializeSchema(conn);
            _assignments.InitializeSchema(conn);
            _splits.InitializeSchema(conn);
            _paymentIntents.InitializeSchema(conn);
            _reconciliations.InitializeSchema(conn);
            _categories.MigrateLegacyCategoryStrings(conn);
            MigratePaymentIntentsToExpected(conn);
            RecategorizeAccountTransfers(conn);
        }

        private void RecategorizeAccountTransfers(SqliteConnection conn)
        {
            var transfer = _categories.GetAll(conn, includeInactive: true)
                .Where(category => category.IsActive
                    && string.Equals(category.Name.Trim(), DefaultExpenseCategories.Transfer, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(category => category.Role == CategoryRole.Transfer)
                .FirstOrDefault();
            if (transfer is null)
                return;

            var paymentId = DefaultExpenseCategories.PaymentId.ToString();
            var transferId = transfer.Id.ToString();
            var escrowIds = new List<string>();
            var counterpartIds = new List<string>();
            using (var select = conn.CreateCommand())
            {
                select.CommandText = @"
                    SELECT Id, RelatedPostedTransactionId
                    FROM PostedTransferTransactions
                    WHERE MortgageSleeve = @Escrow
                      AND (CategoryId = @PaymentId OR Category = @Payment);";
                select.Parameters.AddWithValue("@Escrow", (int)MortgageSleeve.Escrow);
                select.Parameters.AddWithValue("@PaymentId", paymentId);
                select.Parameters.AddWithValue("@Payment", DefaultExpenseCategories.Payment);
                using var reader = select.ExecuteReader();
                while (reader.Read())
                {
                    escrowIds.Add(reader.GetString(0));
                    if (!reader.IsDBNull(1) && !string.IsNullOrWhiteSpace(reader.GetString(1)))
                        counterpartIds.Add(reader.GetString(1));
                }
            }

            RetargetPostedTransferCategory(conn, escrowIds.Concat(counterpartIds), transferId, transfer.Name, paymentId);

            using var future = conn.CreateCommand();
            future.CommandText = @"
                UPDATE FutureTransferTransactions
                SET Category = @Name,
                    CategoryId = @Id,
                    TargetCategory = CASE
                        WHEN TargetCategoryId = @PaymentId OR TargetCategory = @Payment THEN @Name
                        ELSE TargetCategory
                    END,
                    TargetCategoryId = CASE
                        WHEN TargetCategoryId = @PaymentId OR TargetCategory = @Payment THEN @Id
                        ELSE TargetCategoryId
                    END
                WHERE Origin = @Manual
                  AND IFNULL(IsPlannedPayment, 0) = 0
                  AND (CategoryId = @PaymentId OR Category = @Payment);";
            future.Parameters.AddWithValue("@Name", transfer.Name);
            future.Parameters.AddWithValue("@Id", transferId);
            future.Parameters.AddWithValue("@PaymentId", paymentId);
            future.Parameters.AddWithValue("@Payment", DefaultExpenseCategories.Payment);
            future.Parameters.AddWithValue("@Manual", (int)ExpectedOrigin.Manual);
            future.ExecuteNonQuery();
        }

        private static void RetargetPostedTransferCategory(
            SqliteConnection conn,
            IEnumerable<string> ids,
            string transferId,
            string transferName,
            string paymentId)
        {
            foreach (var id in ids.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                using var update = conn.CreateCommand();
                update.CommandText = @"
                    UPDATE PostedTransferTransactions
                    SET Category = @Name, CategoryId = @TransferId
                    WHERE Id = @Id
                      AND (CategoryId = @PaymentId OR Category = @Payment);";
                update.Parameters.AddWithValue("@Name", transferName);
                update.Parameters.AddWithValue("@TransferId", transferId);
                update.Parameters.AddWithValue("@Id", id);
                update.Parameters.AddWithValue("@PaymentId", paymentId);
                update.Parameters.AddWithValue("@Payment", DefaultExpenseCategories.Payment);
                update.ExecuteNonQuery();
            }
        }

        private void MigratePaymentIntentsToExpected(SqliteConnection conn)
        {
            foreach (var intent in _paymentIntents.GetAll(conn).ToList())
            {
                if (intent.Status != PaymentIntentStatus.Scheduled)
                    continue;
                if (_futureTransfers.GetById(conn, intent.Id) is not null)
                    continue;

                var origin = intent.Source switch
                {
                    PaymentIntentSource.Statement => ExpectedOrigin.StatementPay,
                    PaymentIntentSource.RecurringSingle => ExpectedOrigin.RecurringSingle,
                    PaymentIntentSource.RecurringTransfer => ExpectedOrigin.RecurringTransfer,
                    _ => ExpectedOrigin.Pay
                };
                _futureTransfers.Add(conn, new FutureTransferTransaction
                {
                    Id = intent.Id,
                    FromAccountId = intent.FundingAccountId,
                    ToAccountId = intent.DestinationAccountId,
                    Date = intent.PayDate.Date,
                    Amount = Math.Abs(intent.Amount),
                    Description = intent.Description,
                    Origin = origin,
                    OriginId = intent.SourceId,
                    Status = ExpectedStatus.Scheduled,
                    IsUserCreated = true,
                    IsPlannedPayment = true,
                    StatementId = intent.Source == PaymentIntentSource.Statement ? intent.SourceId : null
                });
                _paymentIntents.Delete(conn, intent.Id);
            }
        }

        public PostedTransactionsTable Posted => _posted;
        public PostedTransferTransactionsTable PostedTransfers => _postedTransfers;
        public FutureSingleTransactionsTable FutureSingles => _futureSingles;
        public FutureTransferTransactionsTable FutureTransfers => _futureTransfers;
        public RecurringSingleTransactionRulesTable RecurringSingles => _recurringSingles;
        public RecurringTransferRulesTable RecurringTransfers => _recurringTransfers;
        public ExpenseBudgetRulesTable ExpenseBudgetRules => _expenseBudgetRules;
        public ExpenseBudgetHistoryTable ExpenseBudgetHistory => _expenseBudgetHistory;
        public ExpenseCategoriesTable Categories => _categories;
        public CategoryAssignmentHistoryTable Assignments => _assignments;
        public SplitTransactionRowsTable Splits => _splits;
        public PaymentIntentsTable PaymentIntents => _paymentIntents;
        public TransactionReconciliationsTable Reconciliations => _reconciliations;
    }
}
