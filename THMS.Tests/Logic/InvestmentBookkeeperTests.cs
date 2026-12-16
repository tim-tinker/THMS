using Microsoft.Data.Sqlite;
using THMS.Data.Stores;
using THMS.Data.Stores.SQLite;
using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Investments;
using THMS.Domain.Finance.Transactions;
using THMS.External;
using THMS.Logic.Finance.Aggregation;
using THMS.Logic.Finance.Investments;
using THMS.Logic.Orchestrators;
using THMS.Logic.Orchestrators.Finance;
using THMS.Logic.ViewModels.Finance;
using THMS.Tests.Logic.TestSupport;

namespace THMS.Tests.Logic
{
    [TestFixture]
    public class InvestmentBookkeeperTests
    {
        private const string PositionsName = "Portfolio_Positions_Oct-31-2026.csv";

        private const string Positions = """
            Account number,Account name,Symbol,Description,Quantity,Current value,Last price,Cost basis total,Average cost basis,Account type,Amount per share,Est. annual income,Dist. rate, Distribution rate as of,Ex-date,Pay date
            257460702,HSA,FDRXX**,HELD IN MONEY MARKET,,$100.00,,,,Cash,,--,--,--,,,
            257460702,HSA,AGNC,AGNC INVT CORP COM,10,$86.50,$8.65,$98.30,$9.83,Cash,$0.12,$14.40,16.31%,Oct-30-2026,Oct-30-2026,Nov-10-2026,
            257460702,HSA,Pending activity,,,$5.00,,,,,,,,,,,

            "The data and information in this spreadsheet is provided to you solely for your use."
            """;

        private const string History = """
            Run Date,Action,Symbol,Description,Type,Price ($),Quantity,Commission ($),Fees ($),Accrued Interest ($),Amount ($),Cash Balance ($),Settlement Date
            11/16/2026,MYSTERY FEE,,No Description,Cash,"",0,"","","",-1.00,120.00,""
            11/14/2026,STOCK SPLIT AGNC 2 FOR 1 (AGNC) (Cash),AGNC,AGNC 2 FOR 1,Cash,"","","","","",0,86.40,""
            11/03/2026,PARTIC CONTR CURRENT (Cash),"",No Description,Cash,"",0,"","","",50,100.00,""
            11/02/2026,DIVIDEND RECEIVED AGNC (AGNC) (Cash),AGNC,AGNC,Cash,"",0,"","","",1.20,Processing,""
            11/02/2026,REINVESTMENT FIDELITY GOVERNMENT CASH RESERVES (FDRXX) (Cash),FDRXX,FIDELITY GOVERNMENT CASH RESERVES,Cash,1,1.20,"","","","-1.20",50.00,""
            10/30/2026,DIVIDEND RECEIVED AGNC (AGNC) (Cash),AGNC,AGNC,Cash,"",0,"","","",1.00,100.00,""
            """;

        [Test]
        public void OpeningBook_UsesPositionsAndAppliesOnlyLaterHistory()
        {
            var state = Book();
            var first = InvestmentBookkeeper.Import(
                state,
                FidelityInvestmentFile.ParsePositions(Positions, PositionsName),
                FidelityInvestmentFile.ParseHistory(History));

            Assert.That(state.OpenedOn, Is.EqualTo(new DateTime(2026, 10, 31)));
            Assert.That(first.Snapshot.Positions.Select(row => row.Symbol), Is.EqualTo(new[] { "AGNC" }));
            var agnc = first.Snapshot.Positions.Single();
            Assert.That(agnc.Shares, Is.EqualTo(20));
            Assert.That(agnc.AverageCost, Is.EqualTo(4.915m));
            Assert.That(agnc.Price, Is.EqualTo(4.325m));
            Assert.That(agnc.MarketValue, Is.EqualTo(86.50m));
            Assert.That(agnc.PriceAsOf, Is.EqualTo(new DateTime(2026, 10, 31)));
            Assert.That(first.Snapshot.PositionValue, Is.EqualTo(86.50m));
            Assert.That(first.Snapshot.AccountValue, Is.EqualTo(237.70m));
            Assert.That(first.Snapshot.PricesAsOf, Is.EqualTo(new DateTime(2026, 10, 31)));
            Assert.That(first.Snapshot.PricesIncomplete, Is.False);
            var history = InvestmentBookkeeper.ValueHistory(state).Single();
            Assert.That(history.Date, Is.EqualTo(new DateTime(2026, 10, 31)));
            Assert.That(history.Securities.Single().Shares, Is.EqualTo(10m));
            Assert.That(history.Securities.Single().Price, Is.EqualTo(8.65m));
            Assert.That(history.MarketValue, Is.EqualTo(86.50m));
            Assert.That(agnc.EstimatedAnnualIncome, Is.EqualTo(14.40m));
            Assert.That(agnc.AmountPerShare, Is.EqualTo(0.06m));
            Assert.That(first.Snapshot.Cash, Is.EqualTo(151.20m));
            Assert.That(first.Snapshot.Income.Any(point => point.Date == new DateTime(2026, 10, 31) && point.EstimatedAnnualIncome == 14.40m), Is.True);
            Assert.That(first.Snapshot.Income.Last().EstimatedAnnualIncome, Is.EqualTo(14.40m));
            Assert.That(first.Review, Is.EqualTo(1));
            Assert.That(state.Actions.Any(action => action.RunDate == new DateTime(2026, 10, 30) && action.Status == InvestmentActionStatus.Skipped), Is.True);
            Assert.That(state.Actions.Any(action => action.Kind == InvestmentActionKind.Reinvestment && action.Status == InvestmentActionStatus.Skipped), Is.True);

            var again = InvestmentBookkeeper.Import(
                state,
                FidelityInvestmentFile.ParsePositions(Positions, PositionsName),
                FidelityInvestmentFile.ParseHistory(History));
            Assert.That(again.Applied, Is.EqualTo(0));
            Assert.That(again.Snapshot.Positions.Single().Shares, Is.EqualTo(20));
            Assert.That(again.Snapshot.Positions.Single().Price, Is.EqualTo(4.325m));
            Assert.That(again.Snapshot.Cash, Is.EqualTo(151.20m));
        }

        [Test]
        public void Sale_UsesOldestLotsAndStopsWhenSharesAreShort()
        {
            var state = Book();
            InvestmentBookkeeper.Import(
                state,
                FidelityInvestmentFile.ParsePositions(Positions, PositionsName),
                FidelityInvestmentFile.ParseHistory("""
                    Run Date,Action,Symbol,Description,Type,Price ($),Quantity,Commission ($),Fees ($),Accrued Interest ($),Amount ($),Cash Balance ($),Settlement Date
                    11/05/2026,YOU BOUGHT OTHER (OTHER) (Cash),OTHER,OTHER,Cash,2,5,"","","",-10,90,""
                    11/04/2026,YOU SOLD AGNC (AGNC) (Cash),AGNC,AGNC,Cash,8,100,"","","",800,100,""
                    11/03/2026,YOU BOUGHT AGNC (AGNC) (Cash),AGNC,AGNC,Cash,10,4,"","","",-40,100,""
                    """));

            Assert.That(state.Actions.Single(action => action.Kind == InvestmentActionKind.Sell).Status, Is.EqualTo(InvestmentActionStatus.Review));
            var agnc = state.Actions.Where(action => action.Symbol == "AGNC" && action.Status == InvestmentActionStatus.Applied).ToList();
            Assert.That(agnc.Any(action => action.Kind == InvestmentActionKind.Buy), Is.True);

            var sold = Book();
            var preview = InvestmentBookkeeper.Import(
                sold,
                FidelityInvestmentFile.ParsePositions(Positions, PositionsName),
                FidelityInvestmentFile.ParseHistory("""
                    Run Date,Action,Symbol,Description,Type,Price ($),Quantity,Commission ($),Fees ($),Accrued Interest ($),Amount ($),Cash Balance ($),Settlement Date
                    11/04/2026,YOU SOLD AGNC (AGNC) (Cash),AGNC,AGNC,Cash,8,-4,"","","",32,132,""
                    11/03/2026,YOU BOUGHT AGNC (AGNC) (Cash),AGNC,AGNC,Cash,10,4,"","","",-40,100,""
                    """));
            var row = preview.Snapshot.Positions.Single(position => position.Symbol == "AGNC");
            Assert.That(row.Shares, Is.EqualTo(10));
            Assert.That(row.TotalBasis, Is.EqualTo(98.98m));
            Assert.That(preview.Snapshot.Cash, Is.EqualTo(92m));
        }

        [Test]
        public void LaterPositionsFile_ReplacesSharesBasisCashAndIncome()
        {
            var state = Book();
            InvestmentBookkeeper.Import(state, FidelityInvestmentFile.ParsePositions(Positions, PositionsName), history: null);
            var second = """
                Account number,Account name,Symbol,Description,Quantity,Cost basis total,Amount per share,Est. annual income,Ex-date,Pay date,Current value
                257460702,HSA,FDRXX**,HELD IN MONEY MARKET,,,,--,,,$80.00
                257460702,HSA,AGNC,AGNC INVT CORP COM,12,$120.00,$0.12,$17.28,Nov-13-2026,Dec-10-2026,$120.00
                """;
            var preview = InvestmentBookkeeper.Import(
                state,
                FidelityInvestmentFile.ParsePositions(second, "Portfolio_Positions_Nov-14-2026.csv"),
                history: null);

            var agnc = preview.Snapshot.Positions.Single();
            Assert.That(agnc.Shares, Is.EqualTo(12));
            Assert.That(agnc.TotalBasis, Is.EqualTo(120.00m));
            Assert.That(agnc.Price, Is.EqualTo(10m));
            Assert.That(agnc.MarketValue, Is.EqualTo(120m));
            Assert.That(agnc.PriceAsOf, Is.EqualTo(new DateTime(2026, 11, 14)));
            Assert.That(preview.Snapshot.PositionValue, Is.EqualTo(120m));
            Assert.That(agnc.EstimatedAnnualIncome, Is.EqualTo(17.28m));
            Assert.That(agnc.ExDate, Is.EqualTo(new DateTime(2026, 11, 13)));
            Assert.That(agnc.PayDate, Is.EqualTo(new DateTime(2026, 12, 10)));
            Assert.That(preview.Snapshot.Cash, Is.EqualTo(80m));
            Assert.That(preview.Messages, Has.Some.Contains("Updated positions"));
        }

        [Test]
        public void LaterPositionsFile_RemovesAHoldingMissingFromTheFile()
        {
            var state = Book();
            InvestmentBookkeeper.Import(state, FidelityInvestmentFile.ParsePositions(Positions, PositionsName), history: null);
            var second = """
                Account number,Account name,Symbol,Description,Quantity,Cost basis total,Amount per share,Est. annual income,Ex-date,Pay date,Current value
                257460702,HSA,FDRXX**,HELD IN MONEY MARKET,,,,--,,,$100.00
                """;
            var preview = InvestmentBookkeeper.Import(
                state,
                FidelityInvestmentFile.ParsePositions(second, "Portfolio_Positions_Nov-14-2026.csv"),
                history: null);

            Assert.That(preview.Snapshot.Positions, Is.Empty);
            Assert.That(preview.Snapshot.Cash, Is.EqualTo(100m));
        }

        [Test]
        public void PositionsFile_SplitsEveryAccountAndTreatsSweepCashAsCash()
        {
            var csv = """
                Account number,Account name,Symbol,Description,Quantity,Cost basis total,Amount per share,Est. annual income,Ex-date,Pay date,Current value
                Z37381599,Individual - TOD,FCASH**,HELD IN FCASH,,,,--,,,$2.83
                257297693,Tim's Rollover IRA,SPAXX**,HELD IN MONEY MARKET,,,,--,,,$10.00
                257297693,Tim's Rollover IRA,AGNC,AGNC INVT CORP COM,10,$98.30,$0.12,$14.40,Oct-30-2026,Nov-10-2026,$86.50
                257460702,HSA,FDRXX**,HELD IN MONEY MARKET,,,,--,,,$100.00
                257460702,HSA,Pending activity,,,,--,,,$5.00

                "The data and information in this spreadsheet is provided to you solely for your use."
                """;
            var accounts = FidelityInvestmentFile.ParsePositionAccounts(csv, "Fidelity_Portfolio_Positions_Nov-01-2026.csv");

            Assert.That(accounts.Select(file => file.AccountNumber), Is.EqualTo(new[] { "Z37381599", "257297693", "257460702" }));
            Assert.That(accounts[0].FileDate, Is.EqualTo(new DateTime(2026, 11, 1)));
            Assert.That(accounts[0].Cash, Is.EqualTo(2.83m));
            Assert.That(accounts[0].Holdings, Is.Empty);
            Assert.That(accounts[1].Cash, Is.EqualTo(10m));
            Assert.That(accounts[1].Holdings.Single().Symbol, Is.EqualTo("AGNC"));
            Assert.That(accounts[1].Holdings.Single().CostBasisTotal, Is.EqualTo(98.30m));
            Assert.That(accounts[2].Cash, Is.EqualTo(100m));
            Assert.That(accounts[2].Holdings, Is.Empty);
        }

        [Test]
        public void PreviewPositions_MatchesEachAccountNumberAndReportsTheRest()
        {
            var accounts = new InMemoryAccountDataStore();
            var ira = new InvestmentAccount { Name = "Fidelity IRA", AccountNumber = "257297693", Type = AccountType.Investment };
            var hsa = new InvestmentAccount { Name = "Fidelity HSA", AccountNumber = "257460702", Type = AccountType.Investment };
            var plan = new InvestmentAccount { Name = "SLB 401(k)", AccountNumber = "", Type = AccountType.Investment };
            accounts.UpsertAccount(ira);
            accounts.UpsertAccount(hsa);
            accounts.UpsertAccount(plan);
            var books = new InMemoryInvestmentBookStore();
            var orchestrator = new InvestmentImportOrchestrator(accounts, books, new InMemoryTransactionDataStore(), new InMemoryTransactionDataStore());
            var directory = Path.Combine(Path.GetTempPath(), "thms-positions-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var path = Path.Combine(directory, "Fidelity_Portfolio_Positions_Nov-01-2026.csv");
                File.WriteAllText(path, """
                    Account number,Account name,Symbol,Description,Quantity,Cost basis total,Amount per share,Est. annual income,Ex-date,Pay date,Current value
                    Z37381599,Individual - TOD,FCASH**,HELD IN FCASH,,,,--,,,$2.83
                    257297693,Tim's Rollover IRA,SPAXX**,HELD IN MONEY MARKET,,,,--,,,$10.00
                    257297693,Tim's Rollover IRA,AGNC,AGNC,10,$98.30,$0.12,$14.40,Oct-30-2026,Nov-10-2026,$86.50
                    257460702,HSA,FDRXX**,HELD IN MONEY MARKET,,,,--,,,$100.00
                    257460702,HSA,AGNC,AGNC,4,$40.00,$0.12,$5.76,Oct-30-2026,Nov-10-2026,$34.60
                    """);
                var preview = orchestrator.PreviewPositions(path);
                Assert.That(preview.Messages, Has.Some.Contains("Z37381599"));
                Assert.That(preview.AccountNames.Values, Is.EquivalentTo(new[] { "Fidelity IRA", "Fidelity HSA" }));
                orchestrator.CommitPositions();
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }

            var savedIra = (InvestmentAccount)accounts.GetAllAccounts().Single(account => account.Id == ira.Id);
            var savedHsa = (InvestmentAccount)accounts.GetAllAccounts().Single(account => account.Id == hsa.Id);
            var savedPlan = (InvestmentAccount)accounts.GetAllAccounts().Single(account => account.Id == plan.Id);
            Assert.That(savedIra.CashBalance, Is.EqualTo(10m));
            Assert.That(savedIra.TracksPositions, Is.True);
            Assert.That(savedHsa.CashBalance, Is.EqualTo(100m));
            Assert.That(savedPlan.TracksPositions, Is.False);
            var iraState = new InvestmentBookState { AccountId = ira.Id, OpenedOn = savedIra.BookOpenedOn };
            iraState.Actions.AddRange(books.GetActions(ira.Id));
            iraState.Quotes.AddRange(books.GetQuotes(ira.Id));
            iraState.MarketQuotes.AddRange(books.GetMarketQuotes());
            iraState.Securities.AddRange(books.GetSecurities());
            var iraPosition = InvestmentBookkeeper.Replay(iraState).Positions.Single();
            Assert.That(iraPosition.Shares, Is.EqualTo(10));
            Assert.That(iraPosition.TotalBasis, Is.EqualTo(98.30m));
            Assert.That(iraPosition.Price, Is.EqualTo(8.65m));
            Assert.That(iraPosition.MarketValue, Is.EqualTo(86.50m));
            Assert.That(iraPosition.EstimatedAnnualIncome, Is.EqualTo(14.40m));
            Assert.That(books.GetMarketQuotes(), Has.Count.EqualTo(1));
            Assert.That(savedIra.PositionValue, Is.EqualTo(86.50m));
            Assert.That(savedHsa.PositionValue, Is.EqualTo(34.60m));
        }

        [Test]
        public void PendingCashBalance_UpdatesWithoutPostingTwice()
        {
            var state = Book();
            InvestmentBookkeeper.Import(
                state,
                FidelityInvestmentFile.ParsePositions(Positions, PositionsName),
                FidelityInvestmentFile.ParseHistory("""
                    Run Date,Action,Symbol,Description,Type,Price ($),Quantity,Commission ($),Fees ($),Accrued Interest ($),Amount ($),Cash Balance ($),Settlement Date
                    11/02/2026,DIVIDEND RECEIVED AGNC (AGNC) (Cash),AGNC,AGNC,Cash,"",0,"","","",1.20,Processing,""
                    """));
            var again = InvestmentBookkeeper.Import(
                state,
                positions: null,
                FidelityInvestmentFile.ParseHistory("""
                    Run Date,Action,Symbol,Description,Type,Price ($),Quantity,Commission ($),Fees ($),Accrued Interest ($),Amount ($),Cash Balance ($),Settlement Date
                    11/02/2026,DIVIDEND RECEIVED AGNC (AGNC) (Cash),AGNC,AGNC,Cash,"",0,"","","",1.20,101.20,""
                    """));

            Assert.That(again.Updated, Is.EqualTo(1));
            Assert.That(again.Applied, Is.EqualTo(0));
            Assert.That(again.Snapshot.Cash, Is.EqualTo(101.20m));
        }

        [Test]
        public void ContributionAndDistribution_PostToTheLedgerWithoutABankLeg()
        {
            var accounts = new InMemoryAccountDataStore();
            var transactions = new InMemoryTransactionDataStore();
            var account = new InvestmentAccount
            {
                Name = "HSA",
                AccountNumber = "257460702",
                Type = AccountType.Investment
            };
            accounts.UpsertAccount(account);
            var orchestrator = new InvestmentImportOrchestrator(accounts, new InMemoryInvestmentBookStore(), transactions, transactions);
            var directory = Path.Combine(Path.GetTempPath(), "thms-invest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var positions = Path.Combine(directory, PositionsName);
                var history = Path.Combine(directory, "history.csv");
                File.WriteAllText(positions, Positions);
                File.WriteAllText(history, """
                    Run Date,Action,Symbol,Description,Type,Price ($),Quantity,Commission ($),Fees ($),Accrued Interest ($),Amount ($),Cash Balance ($),Settlement Date
                    11/04/2026,NORMAL DISTR PARTIAL (Cash),"",No Description,Cash,"",0,"","","","-20",131.20,""
                    11/03/2026,PARTIC CONTR CURRENT (Cash),"",No Description,Cash,"",0,"","","",50,151.20,""
                    11/02/2026,DIVIDEND RECEIVED AGNC (AGNC) (Cash),AGNC,AGNC,Cash,"",0,"","","",1.20,101.20,""
                    """);
                orchestrator.Preview(account.Id, positions, history);
                orchestrator.Commit(account.Id);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }

            var saved = (InvestmentAccount)accounts.GetAllAccounts().Single();
            Assert.That(saved.TracksPositions, Is.True);
            Assert.That(saved.CashBalance, Is.EqualTo(131.20m));
            Assert.That(saved.PositionValue, Is.EqualTo(86.50m));
            var posted = transactions.GetPostedTransactions(account.Id).ToList();
            Assert.That(
                posted.Select(tx => (tx.Date, tx.Amount, tx.Category)),
                Is.EquivalentTo(new (DateTime, decimal, string)[]
                {
                    (new DateTime(2026, 10, 31), 8.65m, InvestmentImportOrchestrator.PriceCategoryName),
                    (new DateTime(2026, 10, 31), 100m, InvestmentImportOrchestrator.ActivityCategoryName),
                    (new DateTime(2026, 11, 2), 1.20m, InvestmentImportOrchestrator.IncomeCategoryName),
                    (new DateTime(2026, 11, 3), 50m, InvestmentImportOrchestrator.ContributionCategoryName),
                    (new DateTime(2026, 11, 4), -20m, InvestmentImportOrchestrator.DistributionCategoryName)
                }));
            Assert.That(posted.Single(tx => tx.Amount == 8.65m).Description, Does.Contain("10 shares").And.Contain(8.65m.ToString("C")));
            Assert.That(posted.All(tx => transactions.GetCategory(tx.CategoryId!.Value)!.Role == CategoryRole.Investment), Is.True);
            Assert.That(transactions.GetPostedTransferTransactions(account.Id), Is.Empty);
        }

        [Test]
        public void CoveredHistory_StaysOutOfTheBookAndAppearsOnTheRegister()
        {
            var accounts = new InMemoryAccountDataStore();
            var transactions = new InMemoryTransactionDataStore();
            var books = new InMemoryInvestmentBookStore();
            var account = new InvestmentAccount
            {
                Name = "IRA",
                AccountNumber = "257297693",
                Type = AccountType.Investment
            };
            accounts.UpsertAccount(account);
            var state = new InvestmentBookState { AccountId = account.Id };
            InvestmentBookkeeper.Import(
                state,
                FidelityInvestmentFile.ParsePositions(Positions, PositionsName),
                FidelityInvestmentFile.ParseHistory("""
                    Run Date,Action,Symbol,Description,Type,Price ($),Quantity,Commission ($),Fees ($),Accrued Interest ($),Amount ($),Cash Balance ($),Settlement Date
                    10/30/2026,YOU BOUGHT AGNC (AGNC) (Cash),AGNC,AGNC,Cash,10,2,"","","",-20,80,""
                    10/30/2026,DIVIDEND RECEIVED AGNC (AGNC) (Cash),AGNC,AGNC,Cash,"",0,"","","",1.00,100.00,""
                    """));
            foreach (var security in state.Securities)
                books.UpsertSecurity(security);
            foreach (var quote in state.Quotes)
                books.UpsertQuote(quote);
            foreach (var quote in state.MarketQuotes)
                books.UpsertMarketQuote(quote);
            foreach (var action in state.Actions)
                books.UpsertAction(action);
            account.BookOpenedOn = state.OpenedOn;
            account.TracksPositions = true;
            accounts.UpsertAccount(account);

            var orchestrator = new InvestmentImportOrchestrator(accounts, books, transactions, transactions);
            orchestrator.PublishRegisterRows(account.Id);

            var snapshot = orchestrator.Snapshot(account.Id);
            Assert.That(snapshot.Cash, Is.EqualTo(100m));
            Assert.That(snapshot.Positions.Single().Shares, Is.EqualTo(10m));
            var covered = books.GetActions(account.Id).Where(action => action.RunDate == new DateTime(2026, 10, 30)).ToList();
            Assert.That(covered, Has.Count.EqualTo(2));
            Assert.That(covered.All(action => action.Status == InvestmentActionStatus.Skipped), Is.True);
            Assert.That(covered.All(action => action.CashChange == 0 && action.ShareChange == 0), Is.True);
            Assert.That(covered.All(action => action.LedgerTransactionId is not null), Is.True);

            var posted = transactions.GetPostedTransactions(account.Id).ToList();
            var buy = posted.Single(tx => tx.Amount == -20m);
            Assert.That(buy.Category, Is.EqualTo(InvestmentImportOrchestrator.ActivityCategoryName));
            Assert.That(buy.Description, Does.Contain("2 shares").And.Contain(10m.ToString("C")));
            Assert.That(posted.Single(tx => tx.Amount == 1m).Category, Is.EqualTo(InvestmentImportOrchestrator.IncomeCategoryName));
            var price = posted.Single(tx => tx.Category == InvestmentImportOrchestrator.PriceCategoryName);
            Assert.That(price.Amount, Is.EqualTo(8.65m));
            Assert.That(price.Date, Is.EqualTo(new DateTime(2026, 10, 31)));
            Assert.That(price.Description, Does.Contain("AGNC").And.Contain("10 shares").And.Contain(8.65m.ToString("C")));

            var count = posted.Count;
            orchestrator.PublishRegisterRows(account.Id);
            Assert.That(transactions.GetPostedTransactions(account.Id).Count(), Is.EqualTo(count));
        }

        [Test]
        public void PlaidAndPostedBalance_LeaveCashAloneAfterTheBookOpens()
        {
            var store = new InMemoryAccountDataStore();
            var account = new InvestmentAccount
            {
                Name = "HSA",
                CashBalance = 40,
                PositionValue = 60,
                TracksPositions = true,
                ExternalLink = new ExternalAccountLink { AccessToken = "tok", PlaidAccountId = "p1" }
            };
            store.UpsertAccount(account);
            var fetcher = new FakeAccountFetcher
            {
                Accounts = [new AccountDto { PlaidAccountId = "p1", Current = 999, Name = "Plaid" }]
            };
            var result = new AccountSyncOrchestrator(fetcher, store).SyncAsync(account).GetAwaiter().GetResult();
            Assert.That(result.CashBalance, Is.EqualTo(40));
            Assert.That(((InvestmentAccount)store.GetAllAccounts().Single()).CashBalance, Is.EqualTo(40));

            new AccountOrchestrator(store).UpdatePostedBalance("HSA", 70, new DateTime(2026, 11, 1));
            Assert.That(((InvestmentAccount)store.GetAccount("HSA")!).CashBalance, Is.EqualTo(40));
        }

        [Test]
        public void AccountValue_IsCashPlusPositions()
        {
            var views = UnifiedAccountViewBuilder.Build(
            [
                new InvestmentAccount { Name = "Inv", CashBalance = 5 },
                new InvestmentAccount { Name = "HSA", CashBalance = 100, PositionValue = 50, TracksPositions = true }
            ]);
            Assert.That(views[0].Balance, Is.EqualTo(5));
            Assert.That(views[1].Balance, Is.EqualTo(100));
            Assert.That(views[1].EscrowBalance, Is.EqualTo(50));

            var snapshot = new FinanceDashboardComposer().Compose(
                DateTime.Today,
                [new InvestmentAccount { Name = "HSA", CashBalance = 100, PositionValue = 50 }],
                [],
                [],
                [],
                new Dictionary<Guid, ExpenseBudgetHistory?>(),
                [],
                [],
                []);
            Assert.That(snapshot.InvestmentCash, Is.EqualTo(150));
            Assert.That(snapshot.NetLiquid, Is.EqualTo(150));
        }

        [Test]
        public void SqliteBook_RoundTripsActionsAndQuotes()
        {
            var path = Path.Combine(Path.GetTempPath(), $"thms-invest-{Guid.NewGuid():N}.db");
            try
            {
                var store = new SQLiteInvestmentBookStore(path);
                var accountId = Guid.NewGuid();
                var action = new InvestmentAction
                {
                    AccountId = accountId,
                    ImportKey = "k1",
                    Sequence = 1,
                    RunDate = new DateTime(2026, 11, 2),
                    ActionText = "DIVIDEND RECEIVED",
                    Symbol = "AGNC",
                    Description = "AGNC",
                    Amount = 1.20m,
                    Quantity = 0,
                    Kind = InvestmentActionKind.Dividend,
                    Status = InvestmentActionStatus.Applied,
                    CashChange = 1.20m
                };
                store.UpsertAction(action);
                store.UpsertQuote(new SecurityQuote
                {
                    AccountId = accountId,
                    Symbol = "AGNC",
                    AsOf = new DateTime(2026, 10, 30),
                    AnnualIncomePerShare = 1.44m
                });
                store.UpsertSecurity(new InvestmentSecurity { Symbol = "FDRXX", Name = "Cash", IsSweep = true, LookupKey = "FDRXX" });
                store.UpsertSecurity(new InvestmentSecurity { Symbol = "999999999", Name = "Stable value" });
                store.UpsertMarketQuote(new SecurityMarketQuote
                {
                    Symbol = "AGNC",
                    UnitValue = 8.65m,
                    AsOf = new DateTime(2026, 10, 31),
                    Origin = MarketQuoteOrigin.Import
                });
                store.UpsertMarketQuote(new SecurityMarketQuote
                {
                    Symbol = "AGNC",
                    UnitValue = 1m,
                    AsOf = new DateTime(2026, 10, 1),
                    Origin = MarketQuoteOrigin.Import
                });
                store.UpsertMarketQuote(new SecurityMarketQuote
                {
                    Symbol = "999999999",
                    UnitValue = 10m,
                    AsOf = new DateTime(2026, 10, 31),
                    Origin = MarketQuoteOrigin.Import
                });
                store.UpsertMarketQuote(new SecurityMarketQuote
                {
                    Symbol = "999999999",
                    UnitValue = 11m,
                    AsOf = new DateTime(2026, 10, 31),
                    Origin = MarketQuoteOrigin.Service
                });
                store.UpsertMarketQuote(new SecurityMarketQuote
                {
                    Symbol = "999999999",
                    UnitValue = 99m,
                    AsOf = new DateTime(2026, 11, 1),
                    Origin = MarketQuoteOrigin.Service
                });

                var again = new SQLiteInvestmentBookStore(path);
                var stored = again.GetActions(accountId).Single();
                Assert.That(stored.Amount, Is.EqualTo(1.20m));
                Assert.That(stored.Kind, Is.EqualTo(InvestmentActionKind.Dividend));
                Assert.That(again.GetQuotes(accountId).Single().AnnualIncomePerShare, Is.EqualTo(1.44m));
                Assert.That(again.GetSecurities().Single(security => security.Symbol == "FDRXX").IsSweep, Is.True);
                Assert.That(again.GetSecurities().Single(security => security.Symbol == "FDRXX").LookupKey, Is.EqualTo("FDRXX"));
                var quotes = again.GetMarketQuotes();
                Assert.That(quotes, Has.Count.EqualTo(5));
                Assert.That(SecurityMarketQuote.ForDate(quotes, "AGNC", new DateTime(2026, 10, 1)), Is.EqualTo(1m));
                Assert.That(SecurityMarketQuote.ForDate(quotes, "999999999", new DateTime(2026, 10, 31)), Is.EqualTo(10m));
                Assert.That(SecurityMarketQuote.ForDate(quotes, "999999999", new DateTime(2026, 11, 1)), Is.EqualTo(99m));
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        [Test]
        public void FidelityDownloads_OpenTheHsaAndApplyNovemberDividendsOnce()
        {
            var positionsPath = @"C:\Users\timti\Downloads\Portfolio_Positions_Oct-31-2026 (3).csv";
            var historyPath = @"C:\Users\timti\Downloads\History_for_Account_257460702 (1).csv";
            if (!File.Exists(positionsPath) || !File.Exists(historyPath))
                Assert.Ignore("The Fidelity downloads are not on this machine.");

            var positions = FidelityInvestmentFile.ReadPositions(positionsPath);
            var history = FidelityInvestmentFile.ReadHistory(historyPath);
            var state = Book();
            var preview = InvestmentBookkeeper.Import(state, positions, history);

            Assert.That(positions.Cash, Is.EqualTo(3676.31m));
            Assert.That(positions.FileDate, Is.EqualTo(new DateTime(2026, 10, 31)));
            Assert.That(preview.Snapshot.Positions.Any(row => row.Symbol.StartsWith("FDRXX", StringComparison.OrdinalIgnoreCase)), Is.False);
            Assert.That(preview.Snapshot.Positions.Any(row => row.Symbol.Contains("Pending", StringComparison.OrdinalIgnoreCase)), Is.False);
            var agnc = preview.Snapshot.Positions.Single(row => row.Symbol == "AGNC");
            Assert.That(agnc.Shares, Is.EqualTo(72));
            Assert.That(agnc.AverageCost, Is.EqualTo(707.40m / 72));
            var holding = positions.Holdings.Single(row => row.Symbol == "AGNC");
            var unit = holding.LastPrice ?? (holding.Quantity is decimal quantity && quantity != 0 ? holding.CurrentValue / quantity : null);
            var factor = state.Actions
                .Where(action => action.Status == InvestmentActionStatus.Applied
                    && action.Kind == InvestmentActionKind.Split
                    && action.Symbol == "AGNC"
                    && action.RunDate.Date > positions.FileDate.Date
                    && action.SplitFactor is decimal)
                .Aggregate(1m, (product, action) => product * action.SplitFactor!.Value);
            Assert.That(agnc.Price, Is.EqualTo(unit / factor));
            Assert.That(agnc.EstimatedAnnualIncome, Is.EqualTo(103.68m));

            var afterOpening = history.Rows.Where(row => row.RunDate > new DateTime(2026, 10, 31)).Sum(row => row.Amount ?? 0);
            Assert.That(preview.Snapshot.Cash, Is.EqualTo(3676.31m + afterOpening));
            Assert.That(state.Actions.Where(action => action.RunDate <= new DateTime(2026, 10, 31) && action.Kind != InvestmentActionKind.Opening && action.Kind != InvestmentActionKind.OpeningCash)
                .All(action => action.Status == InvestmentActionStatus.Skipped), Is.True);

            var repeat = InvestmentBookkeeper.Import(state, positions, history);
            Assert.That(repeat.Applied, Is.EqualTo(0));
            Assert.That(repeat.Snapshot.Cash, Is.EqualTo(preview.Snapshot.Cash));
            Assert.That(repeat.Snapshot.Positions.Single(row => row.Symbol == "AGNC").Shares, Is.EqualTo(72));
        }

        [Test]
        public void QuoteHistory_KeepsEveryDateAndPrefersImportOnTheSameDate()
        {
            var quotes = new List<SecurityMarketQuote>
            {
                new()
                {
                    Symbol = "AGNC",
                    UnitValue = 8.65m,
                    AsOf = new DateTime(2026, 10, 31),
                    Origin = MarketQuoteOrigin.Import
                },
                new()
                {
                    Symbol = "AGNC",
                    UnitValue = 9.50m,
                    AsOf = new DateTime(2026, 10, 31),
                    Origin = MarketQuoteOrigin.Service
                },
                new()
                {
                    Symbol = "AGNC",
                    UnitValue = 9m,
                    AsOf = new DateTime(2026, 11, 14),
                    Origin = MarketQuoteOrigin.Service
                }
            };

            Assert.That(SecurityMarketQuote.ForDate(quotes, "AGNC", new DateTime(2026, 10, 31)), Is.EqualTo(8.65m));
            Assert.That(SecurityMarketQuote.ForDate(quotes, "AGNC", new DateTime(2026, 11, 14)), Is.EqualTo(9m));
        }

        [Test]
        public void OlderPositionsFile_KeepsTheNewerQuoteInTheHistory()
        {
            var state = Book();
            InvestmentBookkeeper.Import(
                state,
                FidelityInvestmentFile.ParsePositions("""
                    Account number,Account name,Symbol,Description,Quantity,Current value,Last price,Cost basis total
                    257460702,HSA,AGNC,AGNC,12,$120.00,$10.00,$120.00
                    """, "Portfolio_Positions_Nov-14-2026.csv"),
                history: null);
            InvestmentBookkeeper.Import(state, FidelityInvestmentFile.ParsePositions(Positions, PositionsName), history: null);

            Assert.That(state.MarketQuotes, Has.Count.EqualTo(2));
            Assert.That(InvestmentBookkeeper.Replay(state).Positions.Single().Price, Is.EqualTo(10m));
            var history = InvestmentBookkeeper.ValueHistory(state);
            Assert.That(history.Select(point => point.Date), Is.EqualTo(new[]
            {
                new DateTime(2026, 10, 31),
                new DateTime(2026, 11, 14)
            }));
            Assert.That(history[0].Securities.Single().Shares, Is.EqualTo(10m));
            Assert.That(history[0].MarketValue, Is.EqualTo(86.50m));
            Assert.That(history[1].Securities.Single().Shares, Is.EqualTo(12m));
            Assert.That(history[1].MarketValue, Is.EqualTo(120m));
        }

        [Test]
        public void PositionsImport_StoresTheUnitPriceForAnySymbol()
        {
            var state = Book();
            var preview = InvestmentBookkeeper.Import(
                state,
                FidelityInvestmentFile.ParsePositions("""
                    Account number,Account name,Symbol,Description,Quantity,Current value,Last price,Cost basis total
                    257460702,HSA,999999999,STABLE VALUE,10,$100.00,$10.00,$100.00
                    """, "Portfolio_Positions_Oct-31-2026.csv"),
                history: null);

            var security = state.Securities.Single();
            Assert.That(security.LookupKey, Is.EqualTo("999999999"));
            var row = preview.Snapshot.Positions.Single();
            Assert.That(row.Price, Is.EqualTo(10m));
            Assert.That(row.MarketValue, Is.EqualTo(100m));
            Assert.That(preview.Snapshot.PricesAsOf, Is.EqualTo(new DateTime(2026, 10, 31)));
            Assert.That(preview.Snapshot.PricesIncomplete, Is.False);
        }

        [Test]
        public void PortfolioValue_RequiresEveryHoldingToBeQuotedOnTheSameDate()
        {
            var state = Book();
            var preview = InvestmentBookkeeper.Import(
                state,
                FidelityInvestmentFile.ParsePositions("""
                    Account number,Account name,Symbol,Description,Quantity,Current value,Last price,Cost basis total
                    257460702,HSA,FDRXX**,HELD IN MONEY MARKET,,$100.00,,,
                    257460702,HSA,AGNC,AGNC,10,$86.50,$8.65,$98.30
                    257460702,HSA,OTHER,OTHER CO,5,,,$50.00
                    """, PositionsName),
                history: null);

            Assert.That(preview.Snapshot.PositionValue, Is.EqualTo(0m));
            Assert.That(preview.Snapshot.PricesIncomplete, Is.True);
            Assert.That(preview.Snapshot.PricesAsOf, Is.Null);
            Assert.That(preview.Snapshot.Positions.All(row => row.Price is null), Is.True);

            state.MarketQuotes.Add(new SecurityMarketQuote
            {
                Symbol = "OTHER",
                UnitValue = 4m,
                AsOf = new DateTime(2026, 10, 31),
                Origin = MarketQuoteOrigin.Import
            });
            var priced = InvestmentBookkeeper.Replay(state);
            Assert.That(priced.PricesIncomplete, Is.False);
            Assert.That(priced.PricesAsOf, Is.EqualTo(new DateTime(2026, 10, 31)));
            Assert.That(priced.PositionValue, Is.EqualTo(106.50m));

            state.MarketQuotes.Add(new SecurityMarketQuote
            {
                Symbol = "AGNC",
                UnitValue = 10m,
                AsOf = new DateTime(2026, 11, 14),
                Origin = MarketQuoteOrigin.Service
            });
            var stillOctober = InvestmentBookkeeper.Replay(state);
            Assert.That(stillOctober.PricesAsOf, Is.EqualTo(new DateTime(2026, 10, 31)));
            Assert.That(stillOctober.Positions.Single(row => row.Symbol == "AGNC").Price, Is.EqualTo(8.65m));
            Assert.That(InvestmentBookkeeper.ValueHistory(state).Select(point => point.Date), Is.EqualTo(new[]
            {
                new DateTime(2026, 10, 31)
            }));
        }

        [Test]
        public void NewerPrice_UpdatesEveryPortfolioThatHoldsTheSecurity()
        {
            var accounts = new InMemoryAccountDataStore();
            var ira = new InvestmentAccount { Name = "Fidelity IRA", AccountNumber = "257297693", Type = AccountType.Investment };
            var hsa = new InvestmentAccount { Name = "Fidelity HSA", AccountNumber = "257460702", Type = AccountType.Investment };
            accounts.UpsertAccount(ira);
            accounts.UpsertAccount(hsa);
            var books = new InMemoryInvestmentBookStore();
            var orchestrator = new InvestmentImportOrchestrator(accounts, books, new InMemoryTransactionDataStore(), new InMemoryTransactionDataStore());
            var directory = Path.Combine(Path.GetTempPath(), "thms-quotes-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var first = Path.Combine(directory, "Portfolio_Positions_Nov-01-2026.csv");
                File.WriteAllText(first, """
                    Account number,Account name,Symbol,Description,Quantity,Current value,Last price,Cost basis total
                    257297693,IRA,SPAXX**,HELD IN MONEY MARKET,,$10.00,,,
                    257297693,IRA,AGNC,AGNC,10,$86.50,$8.65,$98.30
                    257460702,HSA,FDRXX**,HELD IN MONEY MARKET,,$100.00,,,
                    257460702,HSA,AGNC,AGNC,4,$34.60,$8.65,$40.00
                    """);
                orchestrator.PreviewPositions(first);
                orchestrator.CommitPositions();

                var second = Path.Combine(directory, "Portfolio_Positions_Dec-01-2026.csv");
                File.WriteAllText(second, """
                    Account number,Account name,Symbol,Description,Quantity,Current value,Last price,Cost basis total
                    257460702,HSA,FDRXX**,HELD IN MONEY MARKET,,$100.00,,,
                    257460702,HSA,AGNC,AGNC,4,$36.00,$9.00,$40.00
                    """);
                orchestrator.PreviewPositions(second);
                orchestrator.CommitPositions();
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }

            var quotes = books.GetMarketQuotes().Where(item => item.Symbol == "AGNC").OrderBy(item => item.AsOf).ToList();
            Assert.That(quotes.Select(item => item.AsOf), Is.EqualTo(new[]
            {
                new DateTime(2026, 11, 1),
                new DateTime(2026, 12, 1)
            }));
            Assert.That(quotes[^1].UnitValue, Is.EqualTo(9m));
            var savedIra = (InvestmentAccount)accounts.GetAllAccounts().Single(account => account.Id == ira.Id);
            var savedHsa = (InvestmentAccount)accounts.GetAllAccounts().Single(account => account.Id == hsa.Id);
            Assert.That(savedIra.PositionValue, Is.EqualTo(90m));
            Assert.That(savedHsa.PositionValue, Is.EqualTo(36m));
        }

        private static InvestmentBookState Book() => new() { AccountId = Guid.NewGuid() };
    }
}
