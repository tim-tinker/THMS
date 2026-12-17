using THMS.Data.Stores;
using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Finance.Transactions;
using THMS.Logic.Finance.Forecast;
using THMS.Logic.Finance.Planning;
using THMS.Logic.Finance.Transactions;
using THMS.Logic.ViewModels.Finance;

namespace THMS.Logic.Orchestrators.Finance
{
    public class BillsOrchestrator
    {
        public const int MatchDayTolerance = 4;

        private readonly IAccountDataStore _accounts;
        private readonly ITransactionDataStore _transactions;
        private readonly IAccountStatementDataStore _statements;

        public BillsOrchestrator()
            : this(
                new DataStoreFactory().GetAccountStore(),
                new DataStoreFactory().GetTransactionStore(),
                new DataStoreFactory().GetAccountStatementStore())
        {
        }

        public BillsOrchestrator(
            IAccountDataStore accounts,
            ITransactionDataStore transactions,
            IAccountStatementDataStore statements)
        {
            _accounts = accounts;
            _transactions = transactions;
            _statements = statements;
        }

        public List<BillRow> GetBills(Guid accountId, DateTime? asOf = null)
        {
            DropSupersededStatementExpected();
            if (accountId == Guid.Empty)
                return [];

            var asOfDate = asOf ?? DateTime.Today;
            var accounts = _accounts.GetAllAccounts().ToList();
            var byId = accounts.ToDictionary(a => a.Id);
            var rows = new List<BillRow>();

            foreach (var item in UnmatchedSingles().Where(e => SplitTransactionMath.AffectsAccount(e, accountId)))
                rows.Add(FromExpected(item, byId, accountId, asOfDate));
            foreach (var item in UnmatchedTransfers().Where(e => SplitTransactionMath.AffectsAccount(e, accountId)))
                rows.Add(FromExpected(item, byId, accountId, asOfDate));

            var latest = PayableStatements.Latest(_statements.GetForAccount(accountId));
            ClearPaidStatementBill(latest);
            var openStatements = new List<AccountStatement>();
            if (latest is not null
                && !latest.BillCleared
                && !IsCovered(PaymentIntentSource.Statement, latest.Id, latest.AccountId, latest.DueDate.Date, asOfDate))
            {
                openStatements.Add(latest);
            }

            foreach (var tax in _statements.GetForAccount(accountId).OfType<PropertyTaxStatement>())
            {
                if (tax.BillCleared || tax.AmountDue <= 0)
                    continue;
                if (openStatements.Any(item => item.Id == tax.Id))
                    continue;
                if (IsCovered(PaymentIntentSource.Statement, tax.Id, tax.AccountId, tax.DueDate.Date, asOfDate))
                    continue;
                openStatements.Add(tax);
            }

            foreach (var statement in openStatements)
                rows.Add(StatementDueRow(statement, byId));

            foreach (var rule in _transactions.GetAllRecurringSingleRules()
                         .Where(r => r.IsActive && r.AccountId == accountId))
            {
                if (IsCovered(PaymentIntentSource.RecurringSingle, rule.Id, rule.AccountId, rule.NextOccurrence.Date, asOfDate)
                    || OccurrenceExists(rule.AccountId, rule.NextOccurrence.Date, rule.Description))
                    continue;

                rows.Add(new BillRow
                {
                    Source = PaymentIntentSource.RecurringSingle,
                    SourceId = rule.Id,
                    DestinationAccountId = rule.AccountId,
                    DestinationName = NameOf(byId, rule.AccountId),
                    WebsiteUrl = UrlOf(byId, rule.AccountId),
                    FundingAccountId = rule.AccountId,
                    FundingName = NameOf(byId, rule.AccountId),
                    Kind = BillKinds.Recurring,
                    DueDate = rule.NextOccurrence.Date,
                    Amount = rule.Amount,
                    Status = StatusOf(TransactionStatuses.ForExpected(
                        rule.NextOccurrence, realized: false, ExpectedStatus.Planned, asOfDate)),
                    Notes = rule.Description ?? ""
                });
            }

            foreach (var rule in _transactions.GetAllRecurringTransferRules()
                         .Where(r => r.IsActive && (r.FromAccountId == accountId || r.ToAccountId == accountId)))
            {
                if (rule.FromAccountId == rule.ToAccountId)
                    continue;
                if (IsCovered(PaymentIntentSource.RecurringTransfer, rule.Id, rule.ToAccountId, rule.NextOccurrence.Date, asOfDate)
                    || OccurrenceExists(rule.FromAccountId, rule.NextOccurrence.Date, rule.Description)
                    || OccurrenceExists(rule.ToAccountId, rule.NextOccurrence.Date, rule.Description))
                    continue;
                if (accountId == rule.ToAccountId
                    && latest is not null
                    && !latest.BillCleared
                    && !IsCovered(PaymentIntentSource.Statement, latest.Id, latest.AccountId, latest.DueDate.Date, asOfDate))
                    continue;

                var otherId = accountId == rule.FromAccountId ? rule.ToAccountId : rule.FromAccountId;
                rows.Add(new BillRow
                {
                    Source = PaymentIntentSource.RecurringTransfer,
                    SourceId = rule.Id,
                    DestinationAccountId = rule.ToAccountId,
                    DestinationName = NameOf(byId, rule.ToAccountId),
                    WebsiteUrl = UrlOf(byId, otherId),
                    FundingAccountId = rule.FromAccountId,
                    FundingName = FundingNameOf(byId, rule.FromAccountId),
                    OtherAccountId = otherId,
                    OtherAccountName = TransferCounterpartyName(accountId, rule.FromAccountId, rule.ToAccountId, byId),
                    OtherWebsiteUrl = UrlOf(byId, otherId),
                    Kind = BillKinds.Transfer,
                    DueDate = rule.NextOccurrence.Date,
                    Amount = SplitTransactionMath.TransferAmountForAccount(
                        rule.FromAccountId, rule.ToAccountId, rule.Amount, accountId),
                    Status = StatusOf(TransactionStatuses.ForExpected(
                        rule.NextOccurrence, realized: false, ExpectedStatus.Planned, asOfDate)),
                    Notes = rule.Description ?? ""
                });
            }

            return rows
                .OrderBy(r => r.DueDate)
                .ThenBy(r => r.Notes)
                .ThenBy(r => r.OtherAccountName)
                .ToList();
        }

        public IReadOnlyList<Account> GetFundingAccounts() =>
            _accounts.GetAllAccounts()
                .Where(a => a is BankAccount or CreditAccount or MortgageAccount)
                .OrderBy(a => a.Name)
                .ToList();

        public IReadOnlyList<PayFromChoice> GetPayFromChoices()
        {
            var choices = new List<PayFromChoice> { PayFromChoice.Unspecified };
            choices.AddRange(GetFundingAccounts().Select(PayFromChoice.From));
            return choices;
        }

        public IReadOnlyList<Account> GetAccounts() =>
            _accounts.GetAllAccounts().OrderBy(a => a.Name).ToList();

        public BalanceProjection GetProjection(Guid accountId, DateTime? asOf = null)
        {
            var asOfDate = (asOf ?? DateTime.Today).Date;
            var account = _accounts.GetAllAccounts().FirstOrDefault(item => item.Id == accountId);
            if (account is null)
                return BalanceProjection.Empty(asOfDate);

            return AccountBalanceProjection.Build(
                account,
                _statements.GetForAccount(accountId).ToList(),
                _transactions,
                asOfDate);
        }

        public BalanceProjection? GetEscrowProjection(Guid accountId, DateTime? asOf = null)
        {
            var asOfDate = (asOf ?? DateTime.Today).Date;
            var account = _accounts.GetAllAccounts().FirstOrDefault(item => item.Id == accountId);
            if (account is not MortgageAccount)
                return null;

            return AccountBalanceProjection.BuildEscrow(
                account,
                _statements.GetForAccount(accountId).ToList(),
                _transactions,
                asOfDate);
        }

        public RecurringTransferRule? GetPaymentPlan(Guid accountId) =>
            PaymentPlans(accountId).FirstOrDefault(rule => rule.IsActive)
            ?? PaymentPlans(accountId).FirstOrDefault();

        public void SavePaymentPlan(
            Guid accountId,
            Guid fundingAccountId,
            decimal amount,
            RecurrenceFrequency frequency,
            DateTime nextDate,
            DateTime endDate,
            Guid? categoryId = null)
        {
            if (amount <= 0)
                throw new InvalidOperationException("Amount must be greater than zero.");
            if (fundingAccountId == Guid.Empty)
                throw new InvalidOperationException("Select a bank account.");
            if (fundingAccountId == accountId)
                throw new InvalidOperationException("Pay from a different account.");
            if (endDate.Date < nextDate.Date)
                throw new InvalidOperationException("End date must be on or after the next payment.");

            var account = _accounts.GetAllAccounts().FirstOrDefault(a => a.Id == accountId)
                ?? throw new InvalidOperationException("Account was not found.");
            var plans = PaymentPlans(accountId);
            var rule = plans.FirstOrDefault() ?? new RecurringTransferRule
            {
                Id = Guid.NewGuid(),
                IsPaymentPlan = true,
                IsUserCreated = true
            };
            var reconciliation = new ReconciliationOrchestrator(_transactions, _statements, _accounts);
            foreach (var extra in plans.Where(candidate => candidate.Id != rule.Id))
            {
                reconciliation.DropUnmatchedForRule(extra.Id);
                _transactions.DeleteRecurringTransferRule(extra.Id);
            }

            rule.FromAccountId = fundingAccountId;
            rule.ToAccountId = accountId;
            rule.Amount = Math.Abs(amount);
            rule.Frequency = frequency;
            rule.NextOccurrence = nextDate.Date;
            rule.EndDate = endDate.Date;
            rule.Description = $"{account.Name} payment";
            rule.IsActive = true;
            rule.IsPaymentPlan = true;
            rule.IsUserCreated = true;
            ApplyPaymentCategory(rule, accountId, categoryId);

            if (plans.Any(candidate => candidate.Id == rule.Id))
            {
                reconciliation.DropUnmatchedForRule(rule.Id);
                _transactions.UpdateRecurringTransferRule(rule);
            }
            else
            {
                _transactions.AddRecurringTransferRule(rule);
            }

            DropStatementPayExpected(accountId);
            reconciliation.MaterializeRule(rule);
        }

        public void DeletePaymentPlan(Guid accountId)
        {
            var reconciliation = new ReconciliationOrchestrator(_transactions, _statements, _accounts);
            foreach (var rule in PaymentPlans(accountId))
            {
                reconciliation.DropUnmatchedForRule(rule.Id);
                _transactions.DeleteRecurringTransferRule(rule.Id);
            }
        }

        private List<RecurringTransferRule> PaymentPlans(Guid accountId) =>
            _transactions.GetRecurringTransferRules(accountId)
                .Where(rule => rule.IsPaymentPlan && rule.ToAccountId == accountId)
                .ToList();

        public IReadOnlyList<ExpenseCategory> GetCategories()
        {
            _transactions.EnsureDefaultCategories();
            return _transactions.GetAllCategories().OrderBy(c => c.Name).ToList();
        }

        public Guid LastPaymentCategoryId(Guid accountId)
        {
            _transactions.EnsureDefaultCategories();
            var stored = _accounts.GetAllAccounts().FirstOrDefault(account => account.Id == accountId)?.LastPaymentCategoryId;
            if (stored is Guid id && id != Guid.Empty && _transactions.GetCategory(id) is not null)
                return id;
            return DefaultExpenseCategories.PaymentId;
        }

        public void RemoveStatementBill(Guid statementId)
        {
            var statement = _statements.Get(statementId)
                ?? throw new InvalidOperationException("Statement was not found.");
            statement.BillCleared = true;
            _statements.Save(statement);

            foreach (var expected in UnmatchedTransfers()
                         .Where(item => item.Origin == ExpectedOrigin.StatementPay
                             && (item.OriginId == statementId || item.StatementId == statementId))
                         .ToList())
                _transactions.DeleteFutureTransferTransaction(expected.Id);

            foreach (var expected in UnmatchedSingles()
                         .Where(item => item.Origin == ExpectedOrigin.StatementPay && item.OriginId == statementId)
                         .ToList())
                _transactions.DeleteFutureSingleTransaction(expected.Id);
        }

        public void DeleteEnteredBill(Guid expectedId)
        {
            if (_transactions.GetFutureSingleTransaction(expectedId) is not null)
            {
                _transactions.DeleteFutureSingleTransaction(expectedId);
                return;
            }

            if (_transactions.GetFutureTransferTransaction(expectedId) is not null)
                _transactions.DeleteFutureTransferTransaction(expectedId);
        }

        public void AddEnteredBill(
            Guid billAccountId,
            string description,
            decimal amount,
            Guid billCategoryId,
            DateTime date,
            Guid? creditAccountId,
            Guid? creditCategoryId,
            RecurrenceFrequency? frequency,
            IReadOnlyList<SplitTransactionRow>? splits = null)
        {
            if (billAccountId == Guid.Empty)
                throw new InvalidOperationException("Select an account to bill.");
            if (string.IsNullOrWhiteSpace(description))
                throw new InvalidOperationException("Description is required.");
            if (amount == 0)
                throw new InvalidOperationException("Amount cannot be zero.");

            var credit = creditAccountId is Guid creditId && creditId != Guid.Empty ? creditId : (Guid?)null;
            if (credit == billAccountId)
                throw new InvalidOperationException("Pay from must be a different account.");

            var billCategory = RequireCategory(billCategoryId);
            var when = date.Date;
            var notes = description.Trim();
            var storedAmount = credit is null ? amount : Math.Abs(amount);
            var splitRows = PrepareSplits(storedAmount, splits);
            if (credit is null)
            {
                if (frequency is null)
                {
                    var single = new FutureSingleTransaction
                    {
                        AccountId = billAccountId,
                        Date = when,
                        Amount = amount,
                        Description = notes,
                        Origin = ExpectedOrigin.Manual,
                        Status = ExpectedStatus.Planned,
                        IsUserCreated = true,
                        Splits = splitRows
                    };
                    single.ApplyCategory(billCategory);
                    _transactions.AddFutureSingleTransaction(single);
                    return;
                }

                var rule = new RecurringSingleTransactionRule
                {
                    Id = Guid.NewGuid(),
                    AccountId = billAccountId,
                    Description = notes,
                    Amount = amount,
                    Frequency = frequency.Value,
                    NextOccurrence = when,
                    IsActive = true,
                    IsUserCreated = true,
                    Splits = splitRows
                };
                rule.ApplyCategory(billCategory);
                _transactions.AddRecurringSingleRule(rule);
                new ReconciliationOrchestrator(_transactions, _statements, _accounts).MaterializeRule(rule);
                return;
            }

            var creditCategory = RequireCategory(creditCategoryId ?? Guid.Empty);
            if (frequency is null)
            {
                var transfer = new FutureTransferTransaction
                {
                    FromAccountId = credit.Value,
                    ToAccountId = billAccountId,
                    Date = when,
                    Amount = storedAmount,
                    Description = notes,
                    Origin = ExpectedOrigin.Manual,
                    Status = ExpectedStatus.Planned,
                    IsUserCreated = true,
                    Splits = splitRows
                };
                ApplyTransferCategories(transfer, creditCategory, billCategory);
                _transactions.AddFutureTransferTransaction(transfer);
                return;
            }

            var transferRule = new RecurringTransferRule
            {
                Id = Guid.NewGuid(),
                FromAccountId = credit.Value,
                ToAccountId = billAccountId,
                Description = notes,
                Amount = storedAmount,
                Frequency = frequency.Value,
                NextOccurrence = when,
                IsActive = true,
                IsUserCreated = true,
                Splits = splitRows
            };
            transferRule.ApplyCategory(creditCategory);
            transferRule.TargetCategoryId = billCategory.Id;
            transferRule.TargetCategory = billCategory.Name;
            _transactions.AddRecurringTransferRule(transferRule);
            new ReconciliationOrchestrator(_transactions, _statements, _accounts).MaterializeRule(transferRule);
        }

        private static List<SplitTransactionRow> PrepareSplits(
            decimal parentAmount,
            IReadOnlyList<SplitTransactionRow>? splits)
        {
            if (splits is null || splits.Count == 0)
                return [];

            var rows = splits.Select(split => split.Clone()).ToList();
            SplitTransactionValidator.Validate(parentAmount, rows);
            return rows;
        }

        public BillDraft? LoadBill(BillRow row)
        {
            ArgumentNullException.ThrowIfNull(row);
            if (row.Source == PaymentIntentSource.RecurringSingle
                && row.SourceId is Guid singleId
                && _transactions.GetRecurringSingleRule(singleId) is { } single)
            {
                return new BillDraft
                {
                    Source = PaymentIntentSource.RecurringSingle,
                    RuleId = single.Id,
                    BillAccountId = single.AccountId,
                    Description = single.Description ?? "",
                    Amount = single.Amount,
                    BillCategoryId = single.CategoryId,
                    Date = single.NextOccurrence.Date,
                    Frequency = single.Frequency,
                    Splits = single.Splits.Select(split => split.Clone()).ToList()
                };
            }

            if (row.Source == PaymentIntentSource.RecurringTransfer
                && row.SourceId is Guid transferId
                && _transactions.GetRecurringTransferRule(transferId) is { } transfer)
            {
                return new BillDraft
                {
                    Source = PaymentIntentSource.RecurringTransfer,
                    RuleId = transfer.Id,
                    BillAccountId = transfer.ToAccountId,
                    CreditAccountId = transfer.FromAccountId,
                    Description = transfer.Description ?? "",
                    Amount = Math.Abs(transfer.Amount),
                    BillCategoryId = transfer.TargetCategoryId ?? transfer.CategoryId,
                    CreditCategoryId = transfer.CategoryId,
                    Date = transfer.NextOccurrence.Date,
                    Frequency = transfer.Frequency,
                    Splits = transfer.Splits.Select(split => split.Clone()).ToList()
                };
            }

            if (row.IntentId is not Guid expectedId)
                return null;

            if (_transactions.GetFutureSingleTransaction(expectedId) is { } futureSingle
                && futureSingle.Origin is ExpectedOrigin.Manual or ExpectedOrigin.Pay)
            {
                return new BillDraft
                {
                    Source = PaymentIntentSource.Manual,
                    ExpectedId = futureSingle.Id,
                    BillAccountId = futureSingle.AccountId,
                    Description = futureSingle.Description ?? "",
                    Amount = futureSingle.Amount,
                    BillCategoryId = futureSingle.CategoryId,
                    Date = futureSingle.Date.Date,
                    Splits = futureSingle.Splits.Select(split => split.Clone()).ToList()
                };
            }

            if (_transactions.GetFutureTransferTransaction(expectedId) is { } futureTransfer
                && futureTransfer.Origin is ExpectedOrigin.Manual or ExpectedOrigin.Pay)
            {
                return new BillDraft
                {
                    Source = PaymentIntentSource.Manual,
                    ExpectedId = futureTransfer.Id,
                    BillAccountId = futureTransfer.ToAccountId,
                    CreditAccountId = futureTransfer.FromAccountId,
                    Description = futureTransfer.Description ?? "",
                    Amount = Math.Abs(futureTransfer.Amount),
                    BillCategoryId = futureTransfer.TargetCategoryId ?? futureTransfer.CategoryId,
                    CreditCategoryId = futureTransfer.CategoryId,
                    Date = futureTransfer.Date.Date,
                    Splits = futureTransfer.Splits.Select(split => split.Clone()).ToList()
                };
            }

            return null;
        }

        public void UpdateDisplayedBill(BillRow row, Guid viewedAccountId)
        {
            ArgumentNullException.ThrowIfNull(row);
            var due = row.DueDate == default ? DateTime.Today : row.DueDate.Date;
            var notes = string.IsNullOrWhiteSpace(row.Notes) ? "" : row.Notes.Trim();

            if (row.IntentId is Guid expectedId)
            {
                if (_transactions.GetFutureSingleTransaction(expectedId) is { } single)
                {
                    var displayed = SplitTransactionMath.AmountForAccount(single, viewedAccountId);
                    if (single.AccountId != viewedAccountId && row.Amount != displayed)
                        throw new InvalidOperationException(
                            "Change this amount from the account that owns the transaction.");
                    ApplyDisplayedAmount(
                        single.HasSplits,
                        single.Amount,
                        displayed,
                        row.Amount,
                        storeSignedAmount: true,
                        value => single.Amount = value);
                    single.Date = due;
                    single.Description = notes;
                    _transactions.UpdateFutureSingleTransaction(single);
                    return;
                }

                if (_transactions.GetFutureTransferTransaction(expectedId) is { } transfer)
                {
                    ApplyDisplayedAmount(
                        transfer.HasSplits,
                        transfer.Amount,
                        SplitTransactionMath.AmountForAccount(transfer, viewedAccountId),
                        row.Amount,
                        storeSignedAmount: false,
                        value => transfer.Amount = value);
                    transfer.Date = due;
                    transfer.Description = notes;
                    _transactions.UpdateFutureTransferTransaction(transfer);
                    return;
                }

                throw new InvalidOperationException("That bill cannot be edited.");
            }

            if (row.Source == PaymentIntentSource.RecurringSingle && row.SourceId is Guid singleRuleId)
            {
                var rule = _transactions.GetRecurringSingleRule(singleRuleId)
                    ?? throw new InvalidOperationException("The recurring rule was not found.");
                ApplyDisplayedAmount(
                    rule.HasSplits,
                    rule.Amount,
                    rule.Amount,
                    row.Amount,
                    storeSignedAmount: true,
                    value => rule.Amount = value);
                rule.NextOccurrence = due;
                rule.Description = notes;
                _transactions.UpdateRecurringSingleRule(rule);
                return;
            }

            if (row.Source == PaymentIntentSource.RecurringTransfer && row.SourceId is Guid transferRuleId)
            {
                var rule = _transactions.GetRecurringTransferRule(transferRuleId)
                    ?? throw new InvalidOperationException("The recurring rule was not found.");
                ApplyDisplayedAmount(
                    rule.HasSplits,
                    rule.Amount,
                    SplitTransactionMath.TransferAmountForAccount(
                        rule.FromAccountId, rule.ToAccountId, rule.Amount, viewedAccountId),
                    row.Amount,
                    storeSignedAmount: false,
                    value => rule.Amount = value);
                rule.NextOccurrence = due;
                rule.Description = notes;
                _transactions.UpdateRecurringTransferRule(rule);
                return;
            }

            if ((row.Kind == BillKinds.Statement || row.Source == PaymentIntentSource.Statement)
                && (row.StatementId ?? row.SourceId) is Guid statementId)
            {
                var statement = _statements.Get(statementId)
                    ?? throw new InvalidOperationException("Statement was not found.");
                var amount = Math.Abs(row.Amount);
                if (amount == 0)
                    throw new InvalidOperationException("Amount cannot be zero.");
                statement.DueDate = due;
                statement.AmountDue = amount;
                statement.Notes = notes.Length == 0 || notes == "Statement due" ? null : notes;
                AccountStatementValidator.EnsureValid(statement);
                _statements.Save(statement);
                return;
            }

            throw new InvalidOperationException("That bill cannot be edited.");
        }

        private static void ApplyDisplayedAmount(
            bool hasSplits,
            decimal storedAmount,
            decimal displayedAmount,
            decimal editedAmount,
            bool storeSignedAmount,
            Action<decimal> assign)
        {
            if (editedAmount == displayedAmount)
                return;
            if (hasSplits)
                throw new InvalidOperationException(
                    "This transaction is split. Change the amount from Split Transaction.");

            var stored = storeSignedAmount ? editedAmount : Math.Abs(editedAmount);
            if (stored == 0 || (!storeSignedAmount && editedAmount == 0))
                throw new InvalidOperationException("Amount cannot be zero.");
            if (stored == storedAmount)
                return;
            assign(stored);
        }

        public void SaveEditedBill(
            BillDraft existing,
            Guid billAccountId,
            string description,
            decimal amount,
            Guid billCategoryId,
            DateTime date,
            Guid? creditAccountId,
            Guid? creditCategoryId,
            RecurrenceFrequency? frequency,
            IReadOnlyList<SplitTransactionRow>? splits = null)
        {
            ArgumentNullException.ThrowIfNull(existing);
            if (existing.Source == PaymentIntentSource.RecurringSingle && existing.RuleId is Guid singleId)
            {
                new ReconciliationOrchestrator(_transactions, _statements, _accounts).DropUnmatchedForRule(singleId);
                _transactions.DeleteRecurringSingleRule(singleId);
            }
            else if (existing.Source == PaymentIntentSource.RecurringTransfer && existing.RuleId is Guid transferId)
            {
                new ReconciliationOrchestrator(_transactions, _statements, _accounts).DropUnmatchedForRule(transferId);
                _transactions.DeleteRecurringTransferRule(transferId);
            }
            else if (existing.ExpectedId is Guid expectedId)
            {
                DeleteEnteredBill(expectedId);
            }

            AddEnteredBill(
                billAccountId,
                description,
                amount,
                billCategoryId,
                date,
                creditAccountId,
                creditCategoryId,
                frequency,
                splits);
        }

        private ExpenseCategory RequireCategory(Guid categoryId)
        {
            _transactions.EnsureDefaultCategories();
            return _transactions.GetCategory(categoryId)
                ?? throw new InvalidOperationException("Select a category.");
        }

        private static void ApplyTransferCategories(
            FutureTransferTransaction transfer,
            ExpenseCategory creditCategory,
            ExpenseCategory billCategory)
        {
            transfer.ApplyCategory(creditCategory);
            transfer.TargetCategoryId = billCategory.Id;
            transfer.TargetCategory = billCategory.Name;
        }

        public List<Guid> Schedule(IEnumerable<BillRow> rows)
        {
            ArgumentNullException.ThrowIfNull(rows);
            var created = new List<Guid>();
            foreach (var row in rows.Where(r => r.Pay))
            {
                if (row.Amount == 0)
                    continue;
                if (NeedsPayFrom(row) && row.FundingAccountId == Guid.Empty)
                    throw new InvalidOperationException($"Select a pay-from account for {DisplayName(row)}.");
                if (row.DestinationAccountId == Guid.Empty)
                    throw new InvalidOperationException("A destination account is required.");

                created.Add(EnsureExpected(row, ExpectedStatus.Scheduled));
            }

            return created;
        }

        public void Unschedule(Guid expectedId)
        {
            var transfer = _transactions.GetFutureTransferTransaction(expectedId);
            if (transfer is not null)
            {
                if (transfer.IsRealized)
                    throw new InvalidOperationException("Only scheduled payments can be unscheduled.");
                if (transfer.Origin is ExpectedOrigin.RecurringSingle
                    or ExpectedOrigin.RecurringTransfer
                    or ExpectedOrigin.Manual)
                {
                    transfer.Status = ExpectedStatus.Planned;
                    _transactions.UpdateFutureTransferTransaction(transfer);
                    return;
                }

                _transactions.DeleteFutureTransferTransaction(expectedId);
                return;
            }

            var single = _transactions.GetFutureSingleTransaction(expectedId)
                ?? throw new InvalidOperationException("Scheduled payment was not found.");
            if (single.IsRealized)
                throw new InvalidOperationException("Only scheduled payments can be unscheduled.");
            if (single.Origin is ExpectedOrigin.RecurringSingle or ExpectedOrigin.Manual)
            {
                single.Status = ExpectedStatus.Planned;
                _transactions.UpdateFutureSingleTransaction(single);
                return;
            }

            _transactions.DeleteFutureSingleTransaction(expectedId);
        }

        public FutureTransferTransaction AddManual(
            Guid destinationAccountId,
            Guid fundingAccountId,
            decimal amount,
            DateTime payDate,
            string? notes,
            Guid? statementId = null,
            Guid? categoryId = null)
        {
            if (amount <= 0)
                throw new InvalidOperationException("Amount must be greater than zero.");
            if (fundingAccountId == Guid.Empty)
                throw new InvalidOperationException("Select a pay-from account.");
            if (destinationAccountId == Guid.Empty)
                throw new InvalidOperationException("Select an account.");

            var origin = OriginForStatementPay(destinationAccountId, statementId);
            var existing = UnmatchedTransfers()
                .FirstOrDefault(p =>
                    statementId is Guid sourceId
                        ? (p.OriginId == sourceId || p.StatementId == sourceId)
                            && p.Origin is ExpectedOrigin.StatementPay or ExpectedOrigin.Pay
                        : p.Origin == ExpectedOrigin.Pay
                            && p.StatementId is null
                            && p.OriginId is null
                            && p.ToAccountId == destinationAccountId
                            && p.Date.Date == payDate.Date);
            if (existing is not null)
            {
                existing.FromAccountId = fundingAccountId;
                existing.ToAccountId = destinationAccountId;
                existing.Amount = Math.Abs(amount);
                existing.Date = payDate.Date;
                existing.Status = ExpectedStatus.Scheduled;
                existing.Origin = origin;
                existing.OriginId = statementId;
                existing.StatementId = statementId;
                if (!string.IsNullOrWhiteSpace(notes))
                    existing.Description = notes.Trim();
                ApplyPaymentCategory(existing, destinationAccountId, categoryId);
                _transactions.UpdateFutureTransferTransaction(existing);
                return existing;
            }

            var transfer = new FutureTransferTransaction
            {
                FromAccountId = fundingAccountId,
                ToAccountId = destinationAccountId,
                Amount = Math.Abs(amount),
                Date = payDate.Date,
                Status = ExpectedStatus.Scheduled,
                Origin = origin,
                OriginId = statementId,
                StatementId = statementId,
                IsUserCreated = true,
                IsPlannedPayment = true,
                Description = string.IsNullOrWhiteSpace(notes) ? "Manual" : notes.Trim()
            };
            ApplyPaymentCategory(transfer, destinationAccountId, categoryId);
            _transactions.AddFutureTransferTransaction(transfer);
            AdvancePaymentPlan(destinationAccountId, payDate);
            return transfer;
        }

        private ExpectedOrigin OriginForStatementPay(Guid accountId, Guid? statementId)
        {
            if (statementId is not Guid linked)
                return ExpectedOrigin.Pay;

            var newest = PayableStatements.Newest(_statements.GetForAccount(accountId));
            return newest?.Id == linked ? ExpectedOrigin.StatementPay : ExpectedOrigin.Pay;
        }

        private void AdvancePaymentPlan(Guid accountId, DateTime payDate)
        {
            var plan = PaymentPlans(accountId).FirstOrDefault(rule => rule.IsActive);
            if (plan is null)
                return;
            if (NextDateIsPastHalfInterval(plan.NextOccurrence, payDate, plan.Frequency))
                return;

            plan.LastOccurrence = payDate.Date;
            plan.NextOccurrence = plan.NextOccurrence.Date.AddFrequency(plan.Frequency);
            if (plan.EndDate is DateTime end && plan.NextOccurrence.Date > end.Date)
                plan.IsActive = false;

            var reconciliation = new ReconciliationOrchestrator(_transactions, _statements, _accounts);
            reconciliation.DropUnmatchedForRule(plan.Id);
            _transactions.UpdateRecurringTransferRule(plan);
            if (plan.IsActive)
                reconciliation.MaterializeRule(plan);
        }

        private static bool NextDateIsPastHalfInterval(DateTime nextDate, DateTime payDate, RecurrenceFrequency frequency)
        {
            var paid = payDate.Date;
            var interval = paid.AddFrequency(frequency) - paid;
            return nextDate.Date > paid.Add(new TimeSpan(interval.Ticks / 2));
        }

        public int MatchScheduled() =>
            new ReconciliationOrchestrator(_transactions, _statements, _accounts).RecommendMatches();

        public List<ImportedTransactionView> GetUnreconciledImports(Guid accountId) =>
            new ReconciliationOrchestrator(_transactions, _statements, _accounts).GetUnreconciled(accountId);

        public void MatchToImported(BillRow row, Guid importedId)
        {
            ArgumentNullException.ThrowIfNull(row);
            var expectedId = row.IntentId ?? EnsureExpected(row, ExpectedStatus.Planned);
            new ReconciliationOrchestrator(_transactions, _statements, _accounts).AcceptMatch(importedId, expectedId);
        }

        public void Post(BillRow row)
        {
            ArgumentNullException.ThrowIfNull(row);
            if (row.DestinationAccountId == Guid.Empty)
                throw new InvalidOperationException("That bill cannot be posted.");

            var expectedId = row.IntentId ?? EnsureExpected(row, ExpectedStatus.Planned);
            new ReconciliationOrchestrator(_transactions, _statements, _accounts).PostExpected(expectedId);
        }

        private Guid EnsureExpected(BillRow row, ExpectedStatus status)
        {
            var origin = OriginOf(row.Source);
            if (row.Source == PaymentIntentSource.RecurringSingle
                || (row.FundingAccountId == row.DestinationAccountId && row.FundingAccountId != Guid.Empty)
                || (row.Source == PaymentIntentSource.Statement && row.FundingAccountId == Guid.Empty))
            {
                var existingSingle = UnmatchedSingles()
                    .FirstOrDefault(e => SameBill(e.Id, e.Origin, e.OriginId, row));
                if (existingSingle is not null)
                {
                    ApplySingle(existingSingle, row, origin, status);
                    _transactions.UpdateFutureSingleTransaction(existingSingle);
                    return existingSingle.Id;
                }

                var single = new FutureSingleTransaction();
                ApplySingle(single, row, origin, status);
                CopySourceCategory(single, row);
                _transactions.AddFutureSingleTransaction(single);
                return single.Id;
            }

            var existing = UnmatchedTransfers()
                .FirstOrDefault(e => SameBill(e.Id, e.Origin, e.OriginId, row));
            if (existing is not null)
            {
                ApplyTransfer(existing, row, origin, status);
                _transactions.UpdateFutureTransferTransaction(existing);
                return existing.Id;
            }

            var transfer = new FutureTransferTransaction();
            ApplyTransfer(transfer, row, origin, status);
            CopySourceCategory(transfer, row);
            _transactions.AddFutureTransferTransaction(transfer);
            return transfer.Id;
        }

        private static bool NeedsPayFrom(BillRow row) =>
            row.Source is PaymentIntentSource.Statement or PaymentIntentSource.RecurringTransfer or PaymentIntentSource.Manual
            && row.FundingAccountId == Guid.Empty
            && row.DestinationAccountId != Guid.Empty;

        private static string DisplayName(BillRow row) =>
            string.IsNullOrWhiteSpace(row.Notes) ? row.DestinationName : row.Notes;

        private void ApplyPaymentCategory(BaseTransaction transaction, Guid accountId, Guid? categoryId)
        {
            var category = ResolvePaymentCategory(accountId, categoryId);
            transaction.ApplyCategory(category);
            if (transaction is FutureTransferTransaction transfer)
            {
                transfer.TargetCategoryId = category.Id;
                transfer.TargetCategory = category.Name;
            }
            else if (transaction is RecurringTransferRule rule)
            {
                rule.TargetCategoryId = category.Id;
                rule.TargetCategory = category.Name;
            }

            RememberPaymentCategory(accountId, category.Id);
        }

        private ExpenseCategory ResolvePaymentCategory(Guid accountId, Guid? categoryId)
        {
            _transactions.EnsureDefaultCategories();
            var id = categoryId is Guid chosen && chosen != Guid.Empty
                ? chosen
                : LastPaymentCategoryId(accountId);
            return _transactions.GetCategory(id)
                ?? _transactions.GetCategory(DefaultExpenseCategories.PaymentId)
                ?? DefaultExpenseCategories.All.First(category => category.Id == DefaultExpenseCategories.PaymentId);
        }

        private void RememberPaymentCategory(Guid accountId, Guid categoryId)
        {
            var account = _accounts.GetAllAccounts().FirstOrDefault(item => item.Id == accountId);
            if (account is null || account.LastPaymentCategoryId == categoryId)
                return;
            account.LastPaymentCategoryId = categoryId;
            _accounts.UpsertAccount(account);
        }

        private IEnumerable<FutureTransferTransaction> UnmatchedTransfers() =>
            _transactions.GetAllFutureTransferTransactions().Where(e => !e.IsRealized);

        private IEnumerable<FutureSingleTransaction> UnmatchedSingles() =>
            _transactions.GetAllFutureSingleTransactions().Where(e => !e.IsRealized);

        private void ClearPaidStatementBill(AccountStatement? latest)
        {
            if (latest is null || latest.BillCleared || !RealizedPaymentCovers(latest))
                return;

            latest.BillCleared = true;
            _statements.Save(latest);
        }

        private bool RealizedPaymentCovers(AccountStatement statement)
        {
            var due = Math.Abs(statement.AmountDue);
            if (due == 0)
                return false;

            foreach (var transfer in _transactions.GetAllFutureTransferTransactions())
            {
                if (!transfer.IsRealized || !PaysStatement(transfer.Origin, transfer.OriginId, transfer.StatementId, statement.Id))
                    continue;
                if (CoversAmountDue(PostedAmount(transfer.PostedToTransactionId), due)
                    || CoversAmountDue(PostedAmount(transfer.PostedFromTransactionId), due))
                    return true;
            }

            foreach (var single in _transactions.GetAllFutureSingleTransactions())
            {
                if (!single.IsRealized || !PaysStatement(single.Origin, single.OriginId, single.StatementId, statement.Id))
                    continue;
                if (CoversAmountDue(PostedAmount(single.PostedTransactionId), due))
                    return true;
            }

            return false;
        }

        private decimal? PostedAmount(Guid? id)
        {
            if (id is not Guid postedId || postedId == Guid.Empty)
                return null;

            PostedTransaction? posted = _transactions.GetPostedTransaction(postedId)
                ?? _transactions.GetPostedTransferTransaction(postedId);
            return posted?.Amount;
        }

        private static bool PaysStatement(ExpectedOrigin origin, Guid? originId, Guid? statementId, Guid expectedStatementId) =>
            origin == ExpectedOrigin.StatementPay
            && (originId == expectedStatementId || statementId == expectedStatementId);

        private static bool CoversAmountDue(decimal? paid, decimal amountDue) =>
            paid is decimal amount && Math.Abs(amount) >= amountDue;

        private void DropSupersededStatementExpected()
        {
            var currentByAccount = _accounts.GetAllAccounts()
                .ToDictionary(a => a.Id, a => PayableStatements.Newest(_statements.GetForAccount(a.Id))?.Id);

            foreach (var expected in UnmatchedTransfers()
                         .Where(p => p.Origin == ExpectedOrigin.StatementPay)
                         .ToList())
            {
                if (!currentByAccount.TryGetValue(expected.ToAccountId, out var currentId)
                    || currentId is null
                    || expected.OriginId != currentId)
                {
                    _transactions.DeleteFutureTransferTransaction(expected.Id);
                }
            }
        }

        private bool OccurrenceExists(Guid accountId, DateTime due, string? description)
        {
            var notes = description ?? "";
            return UnmatchedSingles().Any(p =>
                    p.AccountId == accountId && p.Date.Date == due.Date && (p.Description ?? "") == notes)
                || UnmatchedTransfers().Any(p =>
                    (p.FromAccountId == accountId || p.ToAccountId == accountId)
                    && p.Date.Date == due.Date
                    && (p.Description ?? "") == notes);
        }

        private void DropStatementPayExpected(Guid accountId)
        {
            foreach (var expected in UnmatchedTransfers()
                         .Where(p => p.Origin == ExpectedOrigin.StatementPay && p.ToAccountId == accountId)
                         .ToList())
                _transactions.DeleteFutureTransferTransaction(expected.Id);

            foreach (var expected in UnmatchedSingles()
                         .Where(p => p.Origin == ExpectedOrigin.StatementPay && p.AccountId == accountId)
                         .ToList())
                _transactions.DeleteFutureSingleTransaction(expected.Id);
        }

        private bool IsCovered(
            PaymentIntentSource source,
            Guid sourceId,
            Guid destinationId,
            DateTime due,
            DateTime asOf)
        {
            var origin = OriginOf(source);
            if (UnmatchedSingles().Any(p => p.Origin == origin && p.OriginId == sourceId)
                || UnmatchedTransfers().Any(p => p.Origin == origin && p.OriginId == sourceId))
                return true;

            if (source != PaymentIntentSource.Statement)
                return false;

            if (PaymentPlanCoverage.Covers(_transactions.GetAllRecurringTransferRules(), destinationId, asOf))
                return true;

            return UnmatchedTransfers().Any(p => p.ToAccountId == destinationId && p.Date.Date == due.Date)
                || UnmatchedSingles().Any(p => p.AccountId == destinationId && p.Date.Date == due.Date);
        }

        private static bool SameBill(
            Guid id,
            ExpectedOrigin origin,
            Guid? originId,
            BillRow row)
        {
            if (row.IntentId is Guid existingId && id == existingId)
                return true;
            return row.SourceId is Guid sourceId
                && origin == OriginOf(row.Source)
                && originId == sourceId;
        }

        private void CopySourceCategory(BaseTransaction target, BillRow row)
        {
            if (row.Source == PaymentIntentSource.RecurringSingle
                && row.SourceId is Guid singleId
                && _transactions.GetRecurringSingleRule(singleId) is { } single)
            {
                target.CategoryId = single.CategoryId;
                target.Category = single.Category;
                return;
            }

            if (row.Source == PaymentIntentSource.RecurringTransfer
                && row.SourceId is Guid transferId
                && _transactions.GetRecurringTransferRule(transferId) is { } transferRule)
            {
                target.CategoryId = transferRule.CategoryId;
                target.Category = transferRule.Category;
                if (target is FutureTransferTransaction transfer)
                {
                    transfer.TargetCategoryId = transferRule.TargetCategoryId;
                    transfer.TargetCategory = transferRule.TargetCategory;
                }

                return;
            }

            ApplyPaymentCategory(target, row.DestinationAccountId, row.PaymentCategoryId);
        }

        private static void ApplyTransfer(
            FutureTransferTransaction transfer,
            BillRow row,
            ExpectedOrigin origin,
            ExpectedStatus status)
        {
            transfer.Origin = origin;
            transfer.OriginId = row.SourceId;
            transfer.ToAccountId = row.DestinationAccountId;
            transfer.FromAccountId = row.FundingAccountId;
            transfer.Amount = Math.Abs(row.Amount);
            transfer.Date = row.DueDate == default ? DateTime.Today : row.DueDate.Date;
            transfer.Description = string.IsNullOrWhiteSpace(row.Notes) ? row.DestinationName : row.Notes.Trim();
            transfer.Status = status;
            transfer.IsUserCreated = true;
            transfer.IsPlannedPayment = true;
            transfer.StatementId = row.Source == PaymentIntentSource.Statement ? row.SourceId : transfer.StatementId;
        }

        private static void ApplySingle(
            FutureSingleTransaction single,
            BillRow row,
            ExpectedOrigin origin,
            ExpectedStatus status)
        {
            single.Origin = origin;
            single.OriginId = row.SourceId;
            single.AccountId = row.DestinationAccountId == Guid.Empty ? row.FundingAccountId : row.DestinationAccountId;
            single.Amount = row.Amount;
            single.Date = row.DueDate == default ? DateTime.Today : row.DueDate.Date;
            single.Description = string.IsNullOrWhiteSpace(row.Notes) ? row.DestinationName : row.Notes.Trim();
            single.Status = status;
            single.IsUserCreated = true;
        }

        private static ExpectedOrigin OriginOf(PaymentIntentSource source) =>
            source switch
            {
                PaymentIntentSource.Statement => ExpectedOrigin.StatementPay,
                PaymentIntentSource.RecurringSingle => ExpectedOrigin.RecurringSingle,
                PaymentIntentSource.RecurringTransfer => ExpectedOrigin.RecurringTransfer,
                _ => ExpectedOrigin.Pay
            };

        private static PaymentIntentSource SourceOf(ExpectedOrigin origin) =>
            origin switch
            {
                ExpectedOrigin.StatementPay => PaymentIntentSource.Statement,
                ExpectedOrigin.RecurringSingle => PaymentIntentSource.RecurringSingle,
                ExpectedOrigin.RecurringTransfer => PaymentIntentSource.RecurringTransfer,
                _ => PaymentIntentSource.Manual
            };

        private static BillRow StatementDueRow(AccountStatement statement, IReadOnlyDictionary<Guid, Account> accounts) =>
            new()
            {
                Source = PaymentIntentSource.Statement,
                SourceId = statement.Id,
                StatementId = statement.Id,
                DestinationAccountId = statement.AccountId,
                DestinationName = NameOf(accounts, statement.AccountId),
                WebsiteUrl = UrlOf(accounts, statement.AccountId),
                FundingAccountId = Guid.Empty,
                FundingName = "",
                OtherAccountId = null,
                OtherAccountName = "",
                OtherWebsiteUrl = "",
                CanChoosePayFrom = true,
                Kind = BillKinds.Statement,
                DueDate = statement.DueDate.Date,
                Amount = Math.Abs(statement.AmountDue),
                Status = BillStatuses.Due,
                Notes = string.IsNullOrWhiteSpace(statement.Notes) ? "Statement due" : statement.Notes
            };

        private static string NameOf(IReadOnlyDictionary<Guid, Account> accounts, Guid id) =>
            accounts.TryGetValue(id, out var account) ? account.Name : "";

        private static string FundingNameOf(IReadOnlyDictionary<Guid, Account> accounts, Guid id) =>
            accounts.TryGetValue(id, out var account) ? PayFromChoice.DisplayName(account) : "";

        private static string TransferCounterpartyName(
            Guid viewedAccountId,
            Guid fromAccountId,
            Guid toAccountId,
            IReadOnlyDictionary<Guid, Account> accounts)
        {
            if (viewedAccountId == fromAccountId)
                return "To " + NameOf(accounts, toAccountId);
            if (viewedAccountId == toAccountId)
                return "From " + NameOf(accounts, fromAccountId);
            return NameOf(accounts, toAccountId);
        }

        private static string UrlOf(IReadOnlyDictionary<Guid, Account> accounts, Guid id) =>
            accounts.TryGetValue(id, out var account) ? account.WebsiteUrl ?? "" : "";

        private static BillRow FromExpected(
            FutureSingleTransaction expected,
            Dictionary<Guid, Account> accounts,
            Guid accountId,
            DateTime asOf)
        {
            var source = SourceOf(expected.Origin);
            var otherId = SplitTransactionMath.OtherAccountId(expected, accountId);
            return new BillRow
            {
                Pay = expected.Status == ExpectedStatus.Scheduled,
                IntentId = expected.Id,
                Source = source,
                SourceId = expected.OriginId,
                DestinationAccountId = expected.AccountId,
                DestinationName = NameOf(accounts, expected.AccountId),
                WebsiteUrl = UrlOf(accounts, otherId ?? expected.AccountId),
                FundingAccountId = expected.AccountId,
                FundingName = NameOf(accounts, expected.AccountId),
                OtherAccountId = otherId,
                OtherAccountName = otherId is Guid id ? NameOf(accounts, id) : "",
                OtherWebsiteUrl = otherId is Guid other ? UrlOf(accounts, other) : "",
                Kind = KindOf(source, isTransfer: otherId is not null),
                DueDate = expected.Date.Date,
                Amount = SplitTransactionMath.AmountForAccount(expected, accountId),
                Status = StatusOf(expected.DisplayStatus(asOf)),
                Notes = expected.Description ?? ""
            };
        }

        private static BillRow FromExpected(
            FutureTransferTransaction expected,
            Dictionary<Guid, Account> accounts,
            Guid accountId,
            DateTime asOf)
        {
            var source = SourceOf(expected.Origin);
            var otherId = SplitTransactionMath.OtherAccountId(expected, accountId);
            return new BillRow
            {
                Pay = expected.Status == ExpectedStatus.Scheduled,
                IntentId = expected.Id,
                Source = source,
                SourceId = expected.OriginId,
                StatementId = expected.StatementId ?? (source == PaymentIntentSource.Statement ? expected.OriginId : null),
                DestinationAccountId = expected.ToAccountId,
                DestinationName = NameOf(accounts, expected.ToAccountId),
                WebsiteUrl = UrlOf(accounts, otherId ?? expected.ToAccountId),
                FundingAccountId = expected.FromAccountId,
                FundingName = FundingNameOf(accounts, expected.FromAccountId),
                OtherAccountId = otherId,
                OtherAccountName = TransferCounterpartyName(accountId, expected.FromAccountId, expected.ToAccountId, accounts),
                OtherWebsiteUrl = otherId is Guid other ? UrlOf(accounts, other) : "",
                CanChoosePayFrom = expected.FromAccountId == Guid.Empty,
                Kind = KindOf(source, isTransfer: true),
                DueDate = expected.Date.Date,
                Amount = SplitTransactionMath.AmountForAccount(expected, accountId),
                Status = StatusOf(expected.DisplayStatus(asOf)),
                Notes = expected.Description ?? ""
            };
        }

        private static string KindOf(PaymentIntentSource source, bool isTransfer) =>
            source switch
            {
                PaymentIntentSource.Statement => BillKinds.Statement,
                PaymentIntentSource.RecurringTransfer => BillKinds.Transfer,
                PaymentIntentSource.Manual => isTransfer ? BillKinds.Transfer : BillKinds.Manual,
                _ => isTransfer ? BillKinds.Transfer : BillKinds.Recurring
            };

        private static string StatusOf(string displayStatus) =>
            displayStatus switch
            {
                TransactionStatuses.Scheduled => BillStatuses.Scheduled,
                TransactionStatuses.Pending => BillStatuses.Pending,
                _ => BillStatuses.Due
            };
    }
}
