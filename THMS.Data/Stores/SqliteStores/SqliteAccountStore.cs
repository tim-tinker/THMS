using Microsoft.Data.Sqlite;
using THMS.Data.Stores.SQLite;
using THMS.Data.Stores.SqlTables;
using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Investments;
using THMS.Domain.Finance.Transactions;

namespace THMS.Data.Stores.SqliteStores
{
    public class SqliteAccountStore
    {
        private readonly AccountTable _accountTable = new();
        private readonly ExternalAccountLinksTable _externalLinkTable = new();
        private readonly BankAccountTable _bankAccountTable = new();
        private readonly CreditAccountTable _creditAccountTable = new();
        private readonly LoanAccountTable _loanAccountTable = new();
        private readonly MortgageAccountTable _mortgageAccountTable = new();
        private readonly InvestmentAccountTable _investmentAccountTable = new();
        private readonly InternalAccountTable _internalAccountTable = new();
        private readonly PlaidItemSyncStateTable _plaidItemSync = new();
        private readonly AccountTransactionImportMapTable _transactionFileMaps = new();
        private readonly AccountInvestmentImportMapTable _investmentFileMaps = new();

        public void InitializeSchema(SqliteConnection conn)
        {
            _accountTable.InitializeSchema(conn);
            _externalLinkTable.InitializeSchema(conn);
            _bankAccountTable.InitializeSchema(conn);
            _creditAccountTable.InitializeSchema(conn);
            _loanAccountTable.InitializeSchema(conn);
            _mortgageAccountTable.InitializeSchema(conn);
            _investmentAccountTable.InitializeSchema(conn);
            InvestmentBookSql.Initialize(conn);
            _internalAccountTable.InitializeSchema(conn);
            _plaidItemSync.InitializeSchema(conn);
            _transactionFileMaps.InitializeSchema(conn);
            _investmentFileMaps.InitializeSchema(conn);
        }

        public void Upsert(SqliteConnection conn, Account account)
        {
            _accountTable.Upsert(conn, account);
            UpsertExternalLink(conn, account);
            RemoveOtherSubtypes(conn, account);

            switch (account)
            {
                case BankAccount bank:
                    _bankAccountTable.Upsert(conn, bank);
                    break;
                case CreditAccount credit:
                    _creditAccountTable.Upsert(conn, credit);
                    break;
                case LoanAccount loan:
                    _loanAccountTable.Upsert(conn, loan);
                    break;
                case MortgageAccount mortgage:
                    _mortgageAccountTable.Upsert(conn, mortgage);
                    break;
                case InvestmentAccount investment:
                    _investmentAccountTable.Upsert(conn, investment);
                    break;
                case InternalAccount internalAccount:
                    _internalAccountTable.Upsert(conn, internalAccount);
                    break;
                case UntrackedAccount:
                    break;
                default:
                    throw new InvalidOperationException($"Unknown account type: {account.GetType().Name}");
            }
        }

        public Account? Get(SqliteConnection conn, string name)
        {
            var id = _accountTable.GetIdByName(conn, name);
            if (id == null)
                return null;

            return Get(conn, id.Value);
        }

        public Account? Get(SqliteConnection conn, Guid id)
        {
            var baseInfo = _accountTable.GetBase(conn, id);
            if (baseInfo == null)
                return null;

            var externalLink = _externalLinkTable.Get(conn, id);

            Account? account = baseInfo.ClassType switch
            {
                nameof(BankAccount) => LoadBank(conn, id),
                nameof(CreditAccount) => LoadCredit(conn, id),
                nameof(LoanAccount) => LoadLoan(conn, id),
                nameof(LeaseAccount) => LoadLease(conn, id),
                nameof(MortgageAccount) => LoadMortgage(conn, id),
                nameof(InvestmentAccount) => LoadInvestment(conn, id),
                nameof(InternalAccount) => LoadInternal(conn, id),
                nameof(UntrackedAccount) => new UntrackedAccount(),
                _ => null
            };

            if (account == null)
                return null;

            account.Id = id;
            account.Name = baseInfo.Name;
            account.Institution = baseInfo.Institution;
            account.AccountNumber = baseInfo.AccountNumber;
            account.Type = baseInfo.Type;
            account.BalanceAsOf = baseInfo.BalanceAsOf;
            account.WebsiteUrl = baseInfo.WebsiteUrl;
            account.AutoPay = baseInfo.AutoPay;
            account.AutoPayFromAccountId = baseInfo.AutoPayFromAccountId;
            account.LastPaymentCategoryId = baseInfo.LastPaymentCategoryId;
            account.ExternalLink = externalLink;
            return account;
        }

        public IEnumerable<Account> GetAll(SqliteConnection conn)
        {
            foreach (var id in _accountTable.GetAllIds(conn))
            {
                var account = Get(conn, id);
                if (account != null)
                    yield return account;
            }
        }

        public void Delete(SqliteConnection conn, Guid id)
        {
            _externalLinkTable.Delete(conn, id);
            _bankAccountTable.Delete(conn, id);
            _creditAccountTable.Delete(conn, id);
            _loanAccountTable.Delete(conn, id);
            _mortgageAccountTable.Delete(conn, id);
            _investmentAccountTable.Delete(conn, id);
            InvestmentBookSql.DeleteAccount(conn, id);
            _internalAccountTable.Delete(conn, id);
            _transactionFileMaps.Delete(conn, id);
            _investmentFileMaps.Delete(conn, id);
            _accountTable.Delete(conn, id);
        }

        private void RemoveOtherSubtypes(SqliteConnection conn, Account account)
        {
            if (account is not BankAccount)
                _bankAccountTable.Delete(conn, account.Id);
            if (account is not CreditAccount)
                _creditAccountTable.Delete(conn, account.Id);
            if (account is not LoanAccount)
                _loanAccountTable.Delete(conn, account.Id);
            if (account is not MortgageAccount)
                _mortgageAccountTable.Delete(conn, account.Id);
            if (account is not InvestmentAccount)
            {
                _investmentAccountTable.Delete(conn, account.Id);
                InvestmentBookSql.DeleteAccount(conn, account.Id);
            }
            if (account is not InternalAccount)
                _internalAccountTable.Delete(conn, account.Id);
        }

        private void UpsertExternalLink(SqliteConnection conn, Account account)
        {
            if (account.ExternalLink is null)
                _externalLinkTable.Delete(conn, account.Id);
            else
                _externalLinkTable.Upsert(conn, account.Id, account.ExternalLink);
        }

        private BankAccount? LoadBank(SqliteConnection conn, Guid id)
        {
            var details = _bankAccountTable.Get(conn, id);
            if (details == null)
                return null;

            return new BankAccount
            {
                StartingBalance = details.Value.StartingBalance,
                PostedBalance = details.Value.PostedBalance,
                OverdraftLimit = details.Value.OverdraftLimit
            };
        }

        private CreditAccount? LoadCredit(SqliteConnection conn, Guid id)
        {
            var details = _creditAccountTable.Get(conn, id);
            if (details == null)
                return null;

            return new CreditAccount
            {
                StartingBalance = details.Value.StartingBalance,
                CreditLimit = details.Value.CreditLimit,
                APR = details.Value.APR,
                StatementDate = details.Value.StatementDate,
                DueDate = details.Value.DueDate,
                PostedBalance = details.Value.PostedBalance
            };
        }

        private LoanAccount? LoadLoan(SqliteConnection conn, Guid id)
        {
            var details = _loanAccountTable.Get(conn, id);
            if (details == null)
                return null;

            return new LoanAccount
            {
                Principal = details.Value.Principal,
                InterestRate = details.Value.InterestRate,
                TermMonths = details.Value.TermMonths,
                SecuredAssetId = details.Value.SecuredAssetId
            };
        }

        private LeaseAccount? LoadLease(SqliteConnection conn, Guid id)
        {
            var details = _loanAccountTable.Get(conn, id);
            if (details == null)
                return null;

            return new LeaseAccount
            {
                Principal = details.Value.Principal,
                InterestRate = details.Value.InterestRate,
                TermMonths = details.Value.TermMonths,
                SecuredAssetId = details.Value.SecuredAssetId,
                LeaseAmount = details.Value.LeaseAmount,
                Residual = details.Value.Residual,
                MoneyFactor = details.Value.MoneyFactor,
                GrossCapitalizedCost = details.Value.GrossCapitalizedCost,
                CapitalizedCostReduction = details.Value.CapitalizedCostReduction,
                AdjustedCapitalizedCost = details.Value.AdjustedCapitalizedCost,
                RentCharge = details.Value.RentCharge
            };
        }

        private MortgageAccount? LoadMortgage(SqliteConnection conn, Guid id)
        {
            var details = _mortgageAccountTable.Get(conn, id);
            if (details == null)
                return null;

            return new MortgageAccount
            {
                Principal = details.Value.Principal,
                EscrowBalance = details.Value.EscrowBalance,
                InterestRate = details.Value.InterestRate,
                TermMonths = details.Value.TermMonths,
                NextPaymentDate = details.Value.NextPaymentDate,
                SecuredAssetId = details.Value.SecuredAssetId
            };
        }

        private InvestmentAccount? LoadInvestment(SqliteConnection conn, Guid id) =>
            _investmentAccountTable.Get(conn, id);

        private InternalAccount? LoadInternal(SqliteConnection conn, Guid id)
        {
            var purpose = _internalAccountTable.GetPurpose(conn, id);
            if (purpose == null)
                return null;

            return new InternalAccount
            {
                Purpose = purpose
            };
        }

        public IReadOnlyList<PlaidItemSyncState> GetPlaidItemSyncStates(SqliteConnection conn) =>
            _plaidItemSync.GetAll(conn);

        public PlaidItemSyncState? GetPlaidItemSyncState(SqliteConnection conn, string itemId) =>
            _plaidItemSync.Get(conn, itemId);

        public void UpsertPlaidItemSyncState(SqliteConnection conn, PlaidItemSyncState state) =>
            _plaidItemSync.Upsert(conn, state);

        public TransactionFileColumnMap? GetTransactionFileColumnMap(SqliteConnection conn, Guid accountId) =>
            _transactionFileMaps.Get(conn, accountId);

        public void UpsertTransactionFileColumnMap(SqliteConnection conn, TransactionFileColumnMap map) =>
            _transactionFileMaps.Upsert(conn, map);

        public InvestmentPositionColumnMap? GetInvestmentPositionColumnMap(SqliteConnection conn, Guid accountId) =>
            _investmentFileMaps.GetPosition(conn, accountId);

        public void UpsertInvestmentPositionColumnMap(SqliteConnection conn, InvestmentPositionColumnMap map) =>
            _investmentFileMaps.UpsertPosition(conn, map);

        public InvestmentHistoryColumnMap? GetInvestmentHistoryColumnMap(SqliteConnection conn, Guid accountId) =>
            _investmentFileMaps.GetHistory(conn, accountId);

        public void UpsertInvestmentHistoryColumnMap(SqliteConnection conn, InvestmentHistoryColumnMap map) =>
            _investmentFileMaps.UpsertHistory(conn, map);
    }
}
