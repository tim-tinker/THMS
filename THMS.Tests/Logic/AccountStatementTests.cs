using THMS.Data.Stores;
using THMS.Data.Stores.SQLite;
using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Finance.Transactions;
using THMS.Logic.Finance.Planning;
using THMS.Logic.Orchestrators.Finance;
using THMS.Logic.ViewModels.Finance;

namespace THMS.Tests.Logic
{
    [TestFixture]
    public class AccountStatementTests
    {
        [Test]
        public void InMemoryStore_RoundTripsEachStatementType()
        {
            AssertRoundTrip(new InMemoryAccountStatementDataStore());
        }

        [Test]
        public void SqliteStore_RoundTripsEachStatementType()
        {
            var path = Path.Combine(Path.GetTempPath(), $"thms-statements-{Guid.NewGuid():N}.db");
            try
            {
                AssertRoundTrip(new SQLiteAccountStatementDataStore(path));
            }
            finally
            {
                TryDelete(path);
            }
        }

        [Test]
        public void Validator_EnforcesUniversalAndTypeRules()
        {
            Assert.That(AccountStatementValidator.Validate(new BankStatement
            {
                StatementDate = DateTime.Today,
                DueDate = DateTime.Today,
                StatementBalance = -1
            }), Has.Some.Contains("Statement balance"));

            Assert.That(AccountStatementValidator.Validate(new BankStatement
            {
                StatementDate = DateTime.Today,
                DueDate = DateTime.Today,
                StatementBalance = 0
            }), Is.Empty);

            Assert.That(AccountStatementValidator.Validate(new LoanStatement
            {
                StatementDate = DateTime.Today,
                DueDate = DateTime.Today.AddDays(-1),
                AmountDue = 10,
                StatementBalance = -1
            }), Has.Some.Contains("Due date"));

            Assert.That(AccountStatementValidator.Validate(new MortgageStatement
            {
                StatementDate = DateTime.Today,
                DueDate = DateTime.Today,
                AmountDue = 100,
                EscrowBalance = -5
            }), Has.Some.Contains("escrow"));

            Assert.That(AccountStatementValidator.Validate(new CreditCardStatement
            {
                StatementDate = DateTime.Today,
                DueDate = DateTime.Today,
                AmountDue = 50,
                StatementBalance = -1,
                Promotions = [new() { Amount = -1, Deadline = default }]
            }), Has.Some.Contains("deadline"));

            Assert.That(AccountStatementValidator.Validate(new UtilityStatement
            {
                StatementDate = DateTime.Today,
                DueDate = DateTime.Today,
                AmountDue = 50,
                Usage = [new() { Type = "kWh", Amount = 0 }],
                Charges = [new() { Description = "Energy", Amount = 40 }]
            }), Has.Some.Contains("positive amount").And.Some.Contains("must equal amount due"));

            Assert.That(AccountStatementValidator.Validate(new UtilityStatement
            {
                StatementDate = DateTime.Today,
                DueDate = DateTime.Today,
                AmountDue = 50
            }), Is.Empty);

            Assert.That(AccountStatementValidator.Validate(new ServiceStatement
            {
                StatementDate = DateTime.Today,
                DueDate = DateTime.Today,
                AmountDue = 15,
                Charges = [new() { Description = "Base", Amount = 10 }]
            }), Has.Some.Contains("must equal amount due"));

            Assert.That(AccountStatementValidator.Validate(new InsuranceStatement
            {
                StatementDate = DateTime.Today,
                DueDate = DateTime.Today,
                AmountDue = 100
            }), Is.Empty);

            var deadline = DateTime.Today.AddMonths(6);
            var bestBuy = new CreditCardStatement
            {
                StatementDate = DateTime.Today,
                DueDate = DateTime.Today,
                AmountDue = 50,
                StatementBalance = -5348.62m,
                Promotions =
                [
                    new() { CurrentBalance = -3472.82m, InitialAmount = -4000m, Deadline = deadline },
                    new() { CurrentBalance = -1875.80m, InitialAmount = -1875.80m, Deadline = deadline }
                ]
            };
            Assert.That(AccountStatementValidator.Validate(bestBuy), Is.Empty);

            bestBuy.StatementBalance = -6000m;
            Assert.That(AccountStatementValidator.Validate(bestBuy), Is.Empty);

            bestBuy.StatementBalance = -5000m;
            Assert.That(
                AccountStatementValidator.Validate(bestBuy),
                Has.Some.Contains("cannot be greater than the promotional total"));

            bestBuy.StatementBalance = -5348.62m;
            bestBuy.Promotions[0].CurrentBalance = 3472.82m;
            bestBuy.Promotions[0].InitialAmount = 4000m;
            Assert.That(
                AccountStatementValidator.Validate(bestBuy),
                Has.Some.Contains("current balance cannot be positive")
                    .And.Some.Contains("initial amount cannot be positive"));

            Assert.That(AccountStatementValidator.Validate(ValidUtility()), Is.Empty);
            Assert.That(AccountStatementValidator.Validate(new BankStatement
            {
                StatementDate = DateTime.Today,
                DueDate = DateTime.Today,
                StatementBalance = 131.25m
            }), Is.Empty);
        }

        [Test]
        public void Diagnostics_ReportsMissingAndMismatchedStatements()
        {
            var accounts = new InMemoryAccountDataStore();
            var transactions = new InMemoryTransactionDataStore();
            var statements = new AccountStatementDataStore();
            var card = new CreditAccount
            {
                Name = "Card",
                Institution = "X",
                AccountNumber = "1",
                WebsiteUrl = "",
                APR = 0.20m,
                CreditLimit = 5000,
                PostedBalance = -400
            };
            var loan = new LoanAccount
            {
                Name = "Auto",
                Institution = "X",
                AccountNumber = "2",
                WebsiteUrl = "",
                Principal = 8000,
                TermMonths = 36
            };
            var checking = new BankAccount
            {
                Name = "Checking",
                Institution = "X",
                AccountNumber = "3",
                WebsiteUrl = "",
                PostedBalance = 500
            };
            accounts.UpsertAccount(card);
            accounts.UpsertAccount(loan);
            accounts.UpsertAccount(checking);
            statements.Save(new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = DateTime.Today.AddDays(-20),
                DueDate = DateTime.Today.AddDays(10),
                AmountDue = 350,
                StatementBalance = 350
            });
            statements.Save(new BankStatement
            {
                AccountId = checking.Id,
                StatementDate = DateTime.Today,
                DueDate = DateTime.Today,
                StatementBalance = 600
            });

            var findings = new AccountDiagnosticsOrchestrator(accounts, transactions, statements).Run();

            Assert.That(findings, Has.Some.Contains("Missing statement: Auto"));
            Assert.That(findings, Has.Some.Contains("Mismatched statement balance for Card"));
            Assert.That(findings, Has.Some.Contains("Mismatched statement balance for Checking"));
        }

        private static UtilityStatement ValidUtility() => new()
        {
            StatementDate = DateTime.Today,
            DueDate = DateTime.Today,
            AmountDue = 160,
            Usage = [new() { Type = "kWh", Amount = 400, Rate = 0.20m }],
            Charges = [new() { Description = "Energy", Amount = 80 }]
        };

        private static void AssertRoundTrip(IAccountStatementDataStore store)
        {
            var accountId = Guid.NewGuid();
            AccountStatement[] statements =
            [
                new BankStatement
                {
                    AccountId = accountId,
                    StatementDate = DateTime.Today,
                    DueDate = DateTime.Today,
                    StatementBalance = 1090.73m
                },
                new LoanStatement
                {
                    AccountId = accountId,
                    StatementDate = DateTime.Today.AddDays(-20),
                    DueDate = DateTime.Today.AddDays(5),
                    AmountDue = 200,
                    StatementBalance = 5000
                },
                new MortgageStatement
                {
                    AccountId = accountId,
                    StatementDate = DateTime.Today.AddDays(-20),
                    DueDate = DateTime.Today.AddDays(6),
                    AmountDue = 1800,
                    StatementBalance = 200000,
                    EscrowBalance = 1200
                },
                new CreditCardStatement
                {
                    AccountId = accountId,
                    StatementDate = DateTime.Today.AddDays(-15),
                    DueDate = DateTime.Today.AddDays(10),
                    AmountDue = 300,
                    BillCleared = true,
                    StatementBalance = -80,
                    Promotions = [new()
                    {
                        AccountId = accountId,
                        DateAcquired = DateTime.Today.AddDays(-40),
                        InitialAmount = -120,
                        Amount = -50,
                        Deadline = DateTime.Today.AddDays(8),
                        Type = PromoType.LumpSum
                    }]
                },
                new UtilityStatement
                {
                    AccountId = accountId,
                    StatementDate = DateTime.Today.AddDays(-10),
                    DueDate = DateTime.Today.AddDays(12),
                    AmountDue = 80,
                    StatementBalance = 49.84m,
                    Usage = [new() { Description = "Electricity", Type = "kWh", Amount = 400, Rate = 0.102345m }],
                    Charges = [new() { Description = "Energy", Amount = 80 }]
                },
                new ServiceStatement
                {
                    AccountId = accountId,
                    StatementDate = DateTime.Today.AddDays(-5),
                    DueDate = DateTime.Today.AddDays(15),
                    AmountDue = 15,
                    Charges = [new() { Description = "Streaming", Amount = 15 }]
                },
                new InsuranceStatement
                {
                    AccountId = accountId,
                    StatementDate = DateTime.Today.AddDays(-8),
                    DueDate = DateTime.Today.AddDays(20),
                    AmountDue = 110
                },
                new InvestmentStatement
                {
                    AccountId = accountId,
                    StatementDate = DateTime.Today,
                    DueDate = DateTime.Today,
                    StatementBalance = 12890.40m
                }
            ];

            foreach (var statement in statements)
                store.Save(statement);

            Assert.That(store.GetForAccount(accountId), Has.Count.EqualTo(8));
            Assert.That(store.GetUpcoming(DateTime.Today), Has.Count.EqualTo(8));
            var bank = (BankStatement)store.Get(statements[0].Id)!;
            Assert.That(bank.StatementBalance, Is.EqualTo(1090.73m));
            Assert.That(((LoanStatement)store.Get(statements[1].Id)!).StatementBalance, Is.EqualTo(5000m));
            var mortgage = (MortgageStatement)store.Get(statements[2].Id)!;
            Assert.That(mortgage.StatementBalance, Is.EqualTo(200000m));
            Assert.That(mortgage.EscrowBalance, Is.EqualTo(1200m));
            var card = (CreditCardStatement)store.Get(statements[3].Id)!;
            Assert.That(card.BillCleared, Is.True);
            Assert.That(card.Promotions, Has.Count.EqualTo(1));
            Assert.That(card.Promotions[0].Amount, Is.EqualTo(-50m));
            Assert.That(card.Promotions[0].CurrentBalance, Is.EqualTo(-50m));
            Assert.That(card.Promotions[0].InitialAmount, Is.EqualTo(-120m));
            Assert.That(card.Promotions[0].DateAcquired.Date, Is.EqualTo(DateTime.Today.AddDays(-40).Date));
            Assert.That(card.Promotions[0].Type, Is.EqualTo(PromoType.LumpSum));
            var utility = (UtilityStatement)store.Get(statements[4].Id)!;
            Assert.That(utility.StatementBalance, Is.EqualTo(49.84m));
            Assert.That(utility.Usage[0].Description, Is.EqualTo("Electricity"));
            Assert.That(utility.Usage[0].Amount, Is.EqualTo(400m));
            Assert.That(utility.Usage[0].Rate, Is.EqualTo(0.102345m));
            Assert.That(utility.Charges[0].Amount, Is.EqualTo(80m));
            Assert.That(((ServiceStatement)store.Get(statements[5].Id)!).Charges[0].Description, Is.EqualTo("Streaming"));
            Assert.That(((InsuranceStatement)store.Get(statements[6].Id)!).AmountDue, Is.EqualTo(110m));
            Assert.That(((InvestmentStatement)store.Get(statements[7].Id)!).StatementBalance, Is.EqualTo(12890.40m));

            store.Delete(statements[2].Id);
            Assert.That(store.Get(statements[2].Id), Is.Null);
            Assert.That(store.GetForAccount(accountId), Has.Count.EqualTo(7));
        }

        [Test]
        public void StatementAccountMatch_FiltersTrackedAndUntrackedAccounts()
        {
            var bank = new BankAccount { Name = "Checking" };
            var ira = new InvestmentAccount { Name = "Tim IRA", Type = AccountType.Investment };
            var utility = new UntrackedAccount { Type = AccountType.Utility };
            var service = new UntrackedAccount { Type = AccountType.Service };
            var insurance = new UntrackedAccount { Type = AccountType.Insurance };

            Assert.That(StatementAccountMatch.Matches(bank, StatementType.Bank), Is.True);
            Assert.That(StatementAccountMatch.Matches(ira, StatementType.Investment), Is.True);
            Assert.That(StatementAccountMatch.Matches(ira, StatementType.Bank), Is.False);
            Assert.That(StatementAccountMatch.Matches(bank, StatementType.Utility), Is.False);
            Assert.That(StatementAccountMatch.Matches(utility, StatementType.Utility), Is.True);
            Assert.That(StatementAccountMatch.Matches(utility, StatementType.Bank), Is.False);
            Assert.That(StatementAccountMatch.Matches(service, StatementType.Service), Is.True);
            Assert.That(StatementAccountMatch.Matches(insurance, StatementType.Insurance), Is.True);
            Assert.That(StatementAccountMatch.ForAccount(bank), Is.EqualTo(StatementType.Bank));
            Assert.That(StatementAccountMatch.ForAccount(ira), Is.EqualTo(StatementType.Investment));
            Assert.That(StatementAccountMatch.ForAccount(utility), Is.EqualTo(StatementType.Utility));
            Assert.That(StatementAccountMatch.CreateAccount(StatementType.Utility), Is.TypeOf<UntrackedAccount>());
            Assert.That(StatementAccountMatch.CreateAccount(StatementType.Utility).Type, Is.EqualTo(AccountType.Utility));
            Assert.That(StatementAccountMatch.CreateAccount(StatementType.Investment), Is.TypeOf<InvestmentAccount>());
            Assert.That(StatementAccountMatch.CreateStatement(StatementType.Bank), Is.TypeOf<BankStatement>());
            Assert.That(StatementAccountMatch.CreateStatement(StatementType.Investment), Is.TypeOf<InvestmentStatement>());
            Assert.That(StatementAccountMatch.CreateStatement(StatementType.Utility), Is.TypeOf<UtilityStatement>());
        }

        [Test]
        public void SqliteAccountStore_RoundTripsUntrackedAccounts()
        {
            var path = Path.Combine(Path.GetTempPath(), $"thms-untracked-{Guid.NewGuid():N}.db");
            try
            {
                var store = new SQLiteAccountDataStore(path);
                var checking = new BankAccount
                {
                    Name = "Checking",
                    Institution = "WF",
                    AccountNumber = "1",
                    WebsiteUrl = ""
                };
                var electric = new UntrackedAccount
                {
                    Name = "Home Electric",
                    Institution = "Duke Energy",
                    AccountNumber = "ABC-123",
                    Type = AccountType.Utility,
                    WebsiteUrl = "https://duke.example",
                    AutoPay = true,
                    AutoPayFromAccountId = checking.Id,
                    LastPaymentCategoryId = DefaultExpenseCategories.GroceriesId
                };
                store.UpsertAccount(checking);
                store.UpsertAccount(electric);

                var loaded = store.GetAccount("Home Electric");
                Assert.That(loaded, Is.TypeOf<UntrackedAccount>());
                Assert.That(loaded!.Type, Is.EqualTo(AccountType.Utility));
                Assert.That(loaded.Institution, Is.EqualTo("Duke Energy"));
                Assert.That(loaded.AccountNumber, Is.EqualTo("ABC-123"));
                Assert.That(loaded.WebsiteUrl, Is.EqualTo("https://duke.example"));
                Assert.That(loaded.AutoPay, Is.True);
                Assert.That(loaded.AutoPayFromAccountId, Is.EqualTo(checking.Id));
                Assert.That(loaded.LastPaymentCategoryId, Is.EqualTo(DefaultExpenseCategories.GroceriesId));
                Assert.That(store.GetAllAccounts().Count(), Is.EqualTo(2));
            }
            finally
            {
                TryDelete(path);
            }
        }

        [Test]
        public void CopyForNewStatement_ClonesPromotionsFromLatestCardStatement()
        {
            var store = new InMemoryAccountStatementDataStore();
            var accountId = Guid.NewGuid();
            var olderPromoId = Guid.NewGuid();
            store.Save(new CreditCardStatement
            {
                AccountId = accountId,
                StatementDate = new DateTime(2026, 7, 17),
                DueDate = new DateTime(2026, 8, 11),
                AmountDue = 40,
                StatementBalance = -4000,
                Promotions =
                [
                    new()
                    {
                        Id = Guid.NewGuid(),
                        AccountId = accountId,
                        DateAcquired = new DateTime(2026, 1, 11),
                        InitialAmount = -100,
                        Amount = -20,
                        Deadline = new DateTime(2026, 12, 11),
                        Type = PromoType.EqualPayments
                    }
                ]
            });
            store.Save(new CreditCardStatement
            {
                AccountId = accountId,
                StatementDate = new DateTime(2026, 8, 17),
                DueDate = new DateTime(2026, 9, 11),
                AmountDue = 53,
                StatementBalance = -5224.55m,
                Promotions =
                [
                    new()
                    {
                        Id = olderPromoId,
                        AccountId = accountId,
                        DateAcquired = new DateTime(2026, 7, 11),
                        InitialAmount = -734.39m,
                        Amount = -314.39m,
                        Deadline = new DateTime(2027, 8, 11),
                        Type = PromoType.LumpSum
                    },
                    new()
                    {
                        AccountId = accountId,
                        DateAcquired = new DateTime(2026, 8, 26),
                        InitialAmount = -1875.80m,
                        Amount = -1875.80m,
                        Deadline = new DateTime(2028, 3, 11),
                        Type = PromoType.LumpSum
                    }
                ]
            });

            var copied = PreviousStatementPromotions.CopyForNewStatement(store, accountId);

            Assert.That(copied, Has.Count.EqualTo(2));
            Assert.That(copied.Select(p => p.Id), Does.Not.Contain(olderPromoId));
            Assert.That(copied[0].DateAcquired.Date, Is.EqualTo(new DateTime(2026, 7, 11)));
            Assert.That(copied[0].InitialAmount, Is.EqualTo(-734.39m));
            Assert.That(copied[0].CurrentBalance, Is.EqualTo(-314.39m));
            Assert.That(copied[0].Deadline.Date, Is.EqualTo(new DateTime(2027, 8, 11)));
            Assert.That(copied[0].Type, Is.EqualTo(PromoType.LumpSum));
            Assert.That(copied[1].DateAcquired.Date, Is.EqualTo(new DateTime(2026, 8, 26)));
            Assert.That(copied[1].CurrentBalance, Is.EqualTo(-1875.80m));
        }

        [Test]
        public void CopyChargesForNewStatement_UsesTheLatestUtilityBreakdown()
        {
            var store = new InMemoryAccountStatementDataStore();
            var accountId = Guid.NewGuid();
            store.Save(new UtilityStatement
            {
                AccountId = accountId,
                StatementDate = new DateTime(2026, 9, 28),
                DueDate = new DateTime(2026, 10, 17),
                AmountDue = 324.50m,
                Charges =
                [
                    new() { Description = "Old plan", Amount = 10m }
                ]
            });
            store.Save(new UtilityStatement
            {
                AccountId = accountId,
                StatementDate = new DateTime(2026, 10, 28),
                DueDate = new DateTime(2026, 11, 17),
                AmountDue = 324.85m,
                Charges =
                [
                    new() { Description = "Account-wide, Tim & Julie", Amount = 28.67m },
                    new() { Description = "Tim's phone", Amount = 83.40m }
                ]
            });
            var emptyId = Guid.NewGuid();
            store.Save(new UtilityStatement
            {
                Id = emptyId,
                AccountId = accountId,
                StatementDate = new DateTime(2026, 11, 28),
                DueDate = new DateTime(2026, 12, 17),
                AmountDue = 0
            });
            store.Save(new ServiceStatement
            {
                AccountId = accountId,
                StatementDate = new DateTime(2026, 11, 28),
                DueDate = new DateTime(2026, 12, 17),
                AmountDue = 15m,
                Charges = [new() { Description = "Streaming", Amount = 15m }]
            });

            var copied = PreviousStatementCharges.CopyForNewStatement(store, accountId);

            Assert.That(copied.Select(charge => charge.Description), Is.EqualTo(new[]
            {
                "Account-wide, Tim & Julie",
                "Tim's phone"
            }));
            Assert.That(copied.Select(charge => charge.Amount), Is.EqualTo(new[] { 28.67m, 83.40m }));
            Assert.That(
                PreviousStatementCharges.CopyForNewStatement(store, accountId, emptyId)
                    .Select(charge => charge.Description),
                Is.EqualTo(new[] { "Account-wide, Tim & Julie", "Tim's phone" }));
        }

        [Test]
        public void CopyChargesForNewStatement_IsEmptyWithoutAUtilityStatement()
        {
            var store = new InMemoryAccountStatementDataStore();
            var accountId = Guid.NewGuid();
            store.Save(new BankStatement
            {
                AccountId = accountId,
                StatementDate = DateTime.Today,
                DueDate = DateTime.Today,
                StatementBalance = 10
            });

            Assert.That(PreviousStatementCharges.CopyForNewStatement(store, accountId), Is.Empty);
            Assert.That(PreviousStatementCharges.CopyForNewStatement(store, Guid.NewGuid()), Is.Empty);
        }

        [Test]
        public void CopyForNewStatement_IsEmptyWhenAccountHasNoCardStatement()
        {
            var store = new InMemoryAccountStatementDataStore();
            var accountId = Guid.NewGuid();
            store.Save(new BankStatement
            {
                AccountId = accountId,
                StatementDate = DateTime.Today,
                DueDate = DateTime.Today,
                StatementBalance = 10
            });

            Assert.That(PreviousStatementPromotions.CopyForNewStatement(store, accountId), Is.Empty);
            Assert.That(PreviousStatementPromotions.CopyForNewStatement(store, Guid.NewGuid()), Is.Empty);
        }

        [Test]
        public void AccountStatementListRow_MapsCommonAndTypeSpecificFields()
        {
            var card = new CreditCardStatement
            {
                Id = Guid.NewGuid(),
                StatementDate = new DateTime(2026, 8, 15),
                DueDate = new DateTime(2026, 9, 10),
                AmountDue = 220.50m,
                StatementBalance = -400,
                Notes = "August",
                Promotions =
                [
                    new() { Amount = -50, Deadline = new DateTime(2026, 9, 1), Type = PromoType.LumpSum }
                ]
            };

            var row = AccountStatementListRow.From(card);
            Assert.That(row.Id, Is.EqualTo(card.Id));
            Assert.That(row.Type, Is.EqualTo("Credit Card"));
            Assert.That(row.StatementDate, Is.EqualTo(card.StatementDate.ToString("d")));
            Assert.That(row.DueDate, Is.EqualTo(card.DueDate.ToString("d")));
            Assert.That(row.AmountDue, Is.EqualTo(220.50m.ToString("c2")));
            Assert.That(row.StatementBalance, Is.EqualTo((-400m).ToString("c2")));
            Assert.That(row.Promotions, Is.EqualTo("1"));
            Assert.That(row.Usage, Is.EqualTo(AccountStatementListRow.NotApplicable));
            Assert.That(row.Notes, Is.EqualTo("August"));
            Assert.That(AccountStatementListRow.DisplayType(StatementType.Bank), Is.EqualTo("Bank"));
        }

        [Test]
        public void AccountStatementListRow_BankLeavesObligationFieldsNotApplicable()
        {
            var bank = new BankStatement
            {
                StatementDate = new DateTime(2026, 8, 31),
                DueDate = new DateTime(2026, 8, 31),
                StatementBalance = 1148.25m,
                Notes = "August checking"
            };

            var row = AccountStatementListRow.From(bank);
            Assert.That(row.Type, Is.EqualTo("Bank"));
            Assert.That(row.DueDate, Is.EqualTo(AccountStatementListRow.NotApplicable));
            Assert.That(row.AmountDue, Is.EqualTo(AccountStatementListRow.NotApplicable));
            Assert.That(row.StatementBalance, Is.EqualTo(1148.25m.ToString("c2")));
            Assert.That(row.Promotions, Is.EqualTo(AccountStatementListRow.NotApplicable));
            Assert.That(row.Notes, Is.EqualTo("August checking"));
        }

        [Test]
        public void AccountStatementListRow_InvestmentLeavesObligationFieldsNotApplicable()
        {
            var investment = new InvestmentStatement
            {
                StatementDate = new DateTime(2026, 3, 31),
                DueDate = new DateTime(2026, 3, 31),
                StatementBalance = 12890.40m,
                Notes = "Q1 IRA"
            };

            var row = AccountStatementListRow.From(investment);
            Assert.That(row.Type, Is.EqualTo("Investment"));
            Assert.That(row.DueDate, Is.EqualTo(AccountStatementListRow.NotApplicable));
            Assert.That(row.AmountDue, Is.EqualTo(AccountStatementListRow.NotApplicable));
            Assert.That(row.StatementBalance, Is.EqualTo(12890.40m.ToString("c2")));
            Assert.That(row.Notes, Is.EqualTo("Q1 IRA"));
        }

        [Test]
        public void AccountRegisterRow_UsesLatestStatementAndNaWhenMissing()
        {
            var checking = new BankAccount
            {
                Name = "Checking",
                Institution = "X",
                AccountNumber = "1",
                WebsiteUrl = ""
            };
            var card = new CreditAccount
            {
                Name = "Card",
                Institution = "X",
                AccountNumber = "2",
                WebsiteUrl = ""
            };
            var empty = AccountRegisterRow.From(checking, latestStatement: null);
            Assert.That(empty.StatementDate, Is.EqualTo(AccountStatementListRow.NotApplicable));
            Assert.That(empty.StatementBalance, Is.EqualTo(AccountStatementListRow.NotApplicable));
            Assert.That(empty.DueDate, Is.EqualTo(AccountStatementListRow.NotApplicable));
            Assert.That(empty.AmountDue, Is.EqualTo(AccountStatementListRow.NotApplicable));
            Assert.That(empty.Paid, Is.EqualTo(""));
            Assert.That(empty.Apr, Is.EqualTo(""));
            Assert.That(empty.CreditLimit, Is.EqualTo(""));

            var bank = AccountRegisterRow.From(checking, new BankStatement
            {
                AccountId = checking.Id,
                StatementDate = new DateTime(2026, 8, 31),
                DueDate = new DateTime(2026, 8, 31),
                StatementBalance = 1090.73m
            });
            Assert.That(bank.StatementDate, Is.EqualTo(new DateTime(2026, 8, 31).ToString("d")));
            Assert.That(bank.StatementBalance, Is.EqualTo(1090.73m.ToString("c2")));
            Assert.That(bank.DueDate, Is.EqualTo(AccountStatementListRow.NotApplicable));
            Assert.That(bank.AmountDue, Is.EqualTo(AccountStatementListRow.NotApplicable));

            var credit = AccountRegisterRow.From(card, new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 8, 15),
                DueDate = new DateTime(2026, 9, 10),
                AmountDue = 53m,
                StatementBalance = 5224.55m
            });
            Assert.That(credit.DueDate, Is.EqualTo(new DateTime(2026, 9, 10).ToString("d")));
            Assert.That(credit.AmountDue, Is.EqualTo(53m.ToString("c2")));
            Assert.That(credit.StatementBalance, Is.EqualTo(5224.55m.ToString("c2")));
            Assert.That(credit.Paid, Is.EqualTo(AccountRegisterRow.NotAutoPaid));

            var ira = new InvestmentAccount
            {
                Name = "Tim IRA",
                Institution = "Fidelity",
                AccountNumber = "3",
                WebsiteUrl = ""
            };
            var investment = AccountRegisterRow.From(ira, new InvestmentStatement
            {
                AccountId = ira.Id,
                StatementDate = new DateTime(2026, 3, 31),
                DueDate = new DateTime(2026, 3, 31),
                StatementBalance = 12890.40m
            });
            Assert.That(investment.StatementDate, Is.EqualTo(new DateTime(2026, 3, 31).ToString("d")));
            Assert.That(investment.StatementBalance, Is.EqualTo(12890.40m.ToString("c2")));
            Assert.That(investment.DueDate, Is.EqualTo(AccountStatementListRow.NotApplicable));
            Assert.That(investment.AmountDue, Is.EqualTo(AccountStatementListRow.NotApplicable));
        }

        [Test]
        public void AccountRegisterRow_MapsInterestAprCreditLimitAndAutoPay()
        {
            var checking = new BankAccount
            {
                Name = "WF Checking",
                Institution = "WF",
                AccountNumber = "1",
                WebsiteUrl = "https://wellsfargo.example"
            };
            var card = new CreditAccount
            {
                Name = "AMEX Blue Cash",
                Institution = "Amex",
                AccountNumber = "2",
                WebsiteUrl = "https://amex.example",
                APR = 17.24m,
                CreditLimit = 49200m
            };
            var loan = new LoanAccount
            {
                Name = "Solar Battery",
                Institution = "Sunrun",
                AccountNumber = "3",
                WebsiteUrl = "",
                InterestRate = 0.0699m,
                AutoPay = true,
                AutoPayFromAccountId = checking.Id
            };
            var previous = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 8, 8),
                DueDate = new DateTime(2026, 8, 3),
                AmountDue = 100,
                StatementBalance = 16000
            };
            var latest = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 9, 8),
                DueDate = new DateTime(2026, 9, 3),
                AmountDue = 819.80m,
                StatementBalance = 17672.62m
            };
            PostedTransaction[] posted =
            [
                new()
                {
                    AccountId = card.Id,
                    Date = new DateTime(2026, 8, 20),
                    Amount = 300.48m,
                    CategoryId = DefaultExpenseCategories.InterestId,
                    Category = DefaultExpenseCategories.Interest
                },
                new()
                {
                    AccountId = card.Id,
                    Date = new DateTime(2026, 7, 20),
                    Amount = 10m,
                    CategoryId = DefaultExpenseCategories.InterestId,
                    Category = DefaultExpenseCategories.Interest
                }
            ];

            var cardRow = AccountRegisterRow.From(card, [previous, latest], posted);
            Assert.That(cardRow.Name, Is.EqualTo("AMEX Blue Cash"));
            Assert.That(cardRow.WebsiteUrl, Is.EqualTo("https://amex.example"));
            Assert.That(cardRow.StatementDate, Is.EqualTo(new DateTime(2026, 9, 8).ToString("d")));
            Assert.That(cardRow.StatementBalance, Is.EqualTo(17672.62m.ToString("c2")));
            Assert.That(cardRow.InterestPaid, Is.EqualTo(300.48m.ToString("c2")));
            Assert.That(cardRow.AmountDue, Is.EqualTo(819.80m.ToString("c2")));
            Assert.That(cardRow.Paid, Is.EqualTo(AccountRegisterRow.NotAutoPaid));
            Assert.That(cardRow.DueDate, Is.EqualTo(new DateTime(2026, 9, 3).ToString("d")));
            Assert.That(cardRow.Apr, Is.EqualTo("17.24%"));
            Assert.That(cardRow.CreditLimit, Is.EqualTo(49200m.ToString("c2")));

            var loanRow = AccountRegisterRow.From(loan, latestStatement: null);
            Assert.That(loanRow.Paid, Is.EqualTo(AccountRegisterRow.AutoPaid));
            Assert.That(loanRow.Apr, Is.EqualTo("6.99%"));
            Assert.That(AccountRegisterRow.FormatApr(new MortgageAccount { InterestRate = 2.875m }), Is.EqualTo("2.875%"));
            Assert.That(AccountRegisterRow.FormatApr(new LeaseAccount { MoneyFactor = 0.00125m }), Is.EqualTo("3%"));
            Assert.That(AccountRegisterRow.FormatApr(new LeaseAccount { InterestRate = 3.9m }), Is.EqualTo(""));
        }

        [Test]
        public void AccountRegisterRow_CompareSortsMoneyAndDatesNumericallyWithBlanksLast()
        {
            var low = AccountRegisterRow.From(new CreditAccount { Name = "Zeta", APR = 6.99m, CreditLimit = 200 }, new CreditCardStatement
            {
                StatementDate = new DateTime(2026, 8, 1),
                DueDate = new DateTime(2026, 9, 1),
                AmountDue = 200m,
                StatementBalance = 200m
            });
            var high = AccountRegisterRow.From(new CreditAccount { Name = "Alpha", APR = 17.24m, CreditLimit = 1000 }, new CreditCardStatement
            {
                StatementDate = new DateTime(2026, 10, 1),
                DueDate = new DateTime(2026, 11, 1),
                AmountDue = 1000m,
                StatementBalance = 1000m
            });
            var blank = AccountRegisterRow.From(new BankAccount { Name = "Checking" }, latestStatement: null);

            Assert.That(AccountRegisterRow.Compare(low, high, nameof(AccountRegisterRow.AmountDue), descending: false), Is.LessThan(0));
            Assert.That(AccountRegisterRow.Compare(low, high, nameof(AccountRegisterRow.AmountDue), descending: true), Is.GreaterThan(0));
            Assert.That(AccountRegisterRow.Compare(blank, low, nameof(AccountRegisterRow.DueDate), descending: false), Is.GreaterThan(0));
            Assert.That(AccountRegisterRow.Compare(blank, high, nameof(AccountRegisterRow.DueDate), descending: true), Is.GreaterThan(0));
            Assert.That(AccountRegisterRow.Compare(low, high, nameof(AccountRegisterRow.Name), descending: false), Is.GreaterThan(0));
            Assert.That(AccountRegisterRow.Compare(low, high, nameof(AccountRegisterRow.Apr), descending: false), Is.LessThan(0));
        }

        [Test]
        public void AccountRegisterRow_ShowsPaymentPlanAmount()
        {
            var planned = AccountRegisterRow.From(
                new CreditAccount { Name = "Card" },
                [],
                [],
                paymentPlanAmount: 180m);
            var none = AccountRegisterRow.From(new BankAccount { Name = "Checking" }, latestStatement: null);

            Assert.That(planned.Plan, Is.EqualTo(180m.ToString("c2")));
            Assert.That(none.Plan, Is.EqualTo(""));
            Assert.That(AccountRegisterRow.Compare(none, planned, nameof(AccountRegisterRow.Plan), descending: false), Is.GreaterThan(0));
            Assert.That(AccountRegisterRow.Compare(
                AccountRegisterRow.From(new CreditAccount { Name = "Low" }, [], [], paymentPlanAmount: 50m),
                planned,
                nameof(AccountRegisterRow.Plan),
                descending: false), Is.LessThan(0));
        }

        [Test]
        public void AccountStatementListRow_EmptyApplicableCollectionsAreBlank()
        {
            var card = AccountStatementListRow.From(new CreditCardStatement
            {
                StatementDate = new DateTime(2026, 8, 15),
                DueDate = new DateTime(2026, 9, 10)
            });
            Assert.That(card.Promotions, Is.EqualTo(""));
            Assert.That(card.Usage, Is.EqualTo(AccountStatementListRow.NotApplicable));

            var utility = AccountStatementListRow.From(new UtilityStatement
            {
                StatementDate = new DateTime(2026, 8, 15),
                DueDate = new DateTime(2026, 9, 10),
                AmountDue = 80,
                StatementBalance = 49.84m
            });
            Assert.That(utility.Usage, Is.EqualTo(""));
            Assert.That(utility.Charges, Is.EqualTo(""));
            Assert.That(utility.Promotions, Is.EqualTo(AccountStatementListRow.NotApplicable));
            Assert.That(utility.AmountDue, Is.EqualTo(80m.ToString("c2")));
            Assert.That(utility.StatementBalance, Is.EqualTo(49.84m.ToString("c2")));

            var billed = AccountStatementListRow.From(new UtilityStatement
            {
                StatementDate = new DateTime(2026, 8, 15),
                DueDate = new DateTime(2026, 9, 10),
                AmountDue = 80,
                Usage = [new() { Type = "kWh", Amount = 400, Rate = 0.20m }],
                Charges =
                [
                    new() { Description = "Energy", Amount = 80 },
                    new() { Description = "Fee", Amount = 1 }
                ]
            });
            Assert.That(billed.Usage, Is.EqualTo("1"));
            Assert.That(billed.Charges, Is.EqualTo("2"));

            var mortgage = AccountStatementListRow.From(new MortgageStatement
            {
                StatementDate = new DateTime(2026, 9, 17),
                DueDate = new DateTime(2026, 10, 12),
                AmountDue = 25,
                StatementBalance = 33.81m,
                EscrowBalance = 1200,
                Notes = "September"
            });
            var editedEscrow = mortgage with { EscrowBalance = 1500m.ToString("c2") };
            Assert.That(mortgage.SameDisplayedColumns(mortgage), Is.True);
            Assert.That(mortgage.SameDisplayedColumns(editedEscrow), Is.False);
            Assert.That(mortgage.SameDisplayedColumns(mortgage with { AmountDue = 40m.ToString("c2") }), Is.False);
            Assert.That(mortgage.SameDisplayedColumns(mortgage with { StatementBalance = 30m.ToString("c2") }), Is.False);
            Assert.That(mortgage.SameDisplayedColumns(mortgage with { StatementDate = new DateTime(2026, 10, 17).ToString("d") }), Is.False);
            Assert.That(mortgage.SameDisplayedColumns(mortgage with { DueDate = new DateTime(2026, 11, 12).ToString("d") }), Is.False);
            Assert.That(mortgage.SameDisplayedColumns(mortgage with { Notes = "October" }), Is.False);

            var service = AccountStatementListRow.From(new ServiceStatement
            {
                StatementDate = new DateTime(2026, 8, 15),
                DueDate = new DateTime(2026, 9, 10),
                AmountDue = 15,
                Charges = [new() { Description = "Streaming", Amount = 15 }]
            });
            Assert.That(service.Charges, Is.EqualTo("1"));
            Assert.That(service.Usage, Is.EqualTo(AccountStatementListRow.NotApplicable));
        }

        [Test]
        public void StatementChildRow_ExpandsPromotionsUsageAndCharges()
        {
            var card = StatementChildRow.From(new CreditCardStatement
            {
                Promotions =
                [
                    new()
                    {
                        Type = PromoType.LumpSum,
                        DateAcquired = new DateTime(2026, 7, 11),
                        InitialAmount = -734.39m,
                        Amount = -314.39m,
                        Deadline = new DateTime(2026, 10, 1)
                    }
                ]
            });
            Assert.That(card, Has.Count.EqualTo(1));
            Assert.That(card[0].Kind, Is.EqualTo("Promotion"));
            Assert.That(card[0].Description, Is.EqualTo("Lump sum"));
            Assert.That(card[0].Amount, Is.EqualTo((-314.39m).ToString("c2")));
            Assert.That(card[0].Details, Does.Contain(new DateTime(2026, 7, 11).ToString("d")));
            Assert.That(card[0].Details, Does.Contain((-734.39m).ToString("c2")));
            Assert.That(card[0].Details, Does.Contain(new DateTime(2026, 10, 1).ToString("d")));

            var utility = StatementChildRow.From(new UtilityStatement
            {
                Usage = [new() { Description = "Electricity", Type = "kWh", Amount = 400, Rate = 0.20m }],
                Charges = [new() { Description = "Energy", Amount = 80 }]
            });
            Assert.That(utility, Has.Count.EqualTo(2));
            Assert.That(utility[0].Kind, Is.EqualTo("Usage"));
            Assert.That(utility[0].Description, Is.EqualTo("Electricity"));
            Assert.That(utility[0].Amount, Is.EqualTo(80m.ToString("c2")));
            Assert.That(utility[0].Details, Does.Contain("kWh"));
            Assert.That(utility[0].Details, Does.Contain(0.20m.ToString("c6")));
            Assert.That(utility[1].Kind, Is.EqualTo("Charge"));
            Assert.That(utility[1].Amount, Is.EqualTo(80m.ToString("c2")));

            Assert.That(StatementChildRow.From(new BankStatement()), Is.Empty);
        }

        [Test]
        public void Validator_IncludesUsageCostInTheUtilityTotal()
        {
            var statement = new UtilityStatement
            {
                StatementDate = new DateTime(2026, 10, 15),
                DueDate = new DateTime(2026, 10, 30),
                AmountDue = 52.35m,
                Usage = [new() { Type = "CCF", Amount = 6m, Rate = 1.02500m }],
                Charges =
                [
                    new() { Description = "Customer charge + Tax act 2022", Amount = 25.72m },
                    new() { Description = "Gas Line Plus", Amount = 10.49m },
                    new() { Description = "Exterior Electric Line", Amount = 9.99m }
                ]
            };

            Assert.That(statement.Usage[0].Cost, Is.EqualTo(6.15m));
            Assert.That(AccountStatementValidator.Validate(statement), Is.Empty);

            statement.AmountDue = 46.20m;
            Assert.That(
                AccountStatementValidator.Validate(statement),
                Has.Some.Contains(
                    $"Utility usage and charges ({52.35m:c2}) must equal amount due ({46.20m:c2})."));
        }

        [Test]
        public void NextStatementDates_UsesOneMonthAfterThePreviousStatementDate()
        {
            var previous = new CreditCardStatement
            {
                StatementDate = new DateTime(2026, 9, 16),
                DueDate = new DateTime(2026, 10, 11)
            };
            var older = new CreditCardStatement
            {
                StatementDate = new DateTime(2026, 8, 16),
                DueDate = new DateTime(2026, 9, 11)
            };

            var dates = NextStatementDates.Suggest([older, previous], new DateTime(2026, 10, 16));

            Assert.That(dates.StatementDate, Is.EqualTo(new DateTime(2026, 10, 16)));
            Assert.That(dates.DueDate, Is.EqualTo(new DateTime(2026, 11, 11)));
        }

        [Test]
        public void StatementCadence_UsesAYearWhenStatementsAreAboutAYearApart()
        {
            var dates = new[]
            {
                new DateTime(2024, 3, 15),
                new DateTime(2025, 4, 2),
                new DateTime(2026, 3, 18)
            };

            Assert.That(StatementCadence.Months(dates), Is.EqualTo(12));
            Assert.That(StatementCadence.Months([new DateTime(2026, 3, 15)]), Is.EqualTo(1));
            Assert.That(StatementCadence.Months(
            [
                new DateTime(2026, 1, 15),
                new DateTime(2026, 4, 15),
                new DateTime(2026, 7, 15)
            ]), Is.EqualTo(3));

            var next = NextStatementDates.Suggest(
            [
                new UtilityStatement { StatementDate = dates[0], DueDate = new DateTime(2024, 4, 10) },
                new UtilityStatement { StatementDate = dates[1], DueDate = new DateTime(2025, 4, 20) },
                new UtilityStatement { StatementDate = dates[2], DueDate = new DateTime(2026, 4, 8) }
            ], new DateTime(2026, 12, 16));

            Assert.That(next.StatementDate, Is.EqualTo(new DateTime(2027, 3, 18)));
            Assert.That(next.DueDate, Is.EqualTo(new DateTime(2027, 4, 8)));
        }

        [Test]
        public void NextStatementDates_WithoutHistory_UsesTheTodayOffsets()
        {
            var today = new DateTime(2026, 10, 16);
            var dates = NextStatementDates.Suggest([], today);

            Assert.That(dates.StatementDate, Is.EqualTo(today.AddDays(-15)));
            Assert.That(dates.DueDate, Is.EqualTo(today.AddDays(15)));
        }

        [Test]
        public void StatementPeriodInterest_SumsInterestCategoryInStatementWindow()
        {
            var accountId = Guid.NewGuid();
            var older = new BankStatement
            {
                AccountId = accountId,
                StatementDate = new DateTime(2026, 7, 31)
            };
            var current = new BankStatement
            {
                AccountId = accountId,
                StatementDate = new DateTime(2026, 8, 31)
            };
            PostedTransaction[] posted =
            [
                new()
                {
                    AccountId = accountId,
                    Date = new DateTime(2026, 7, 31),
                    Amount = 0.40m,
                    CategoryId = DefaultExpenseCategories.InterestId,
                    Category = DefaultExpenseCategories.Interest
                },
                new()
                {
                    AccountId = accountId,
                    Date = new DateTime(2026, 8, 15),
                    Amount = 1.25m,
                    CategoryId = DefaultExpenseCategories.InterestId,
                    Category = DefaultExpenseCategories.Interest
                },
                new()
                {
                    AccountId = accountId,
                    Date = new DateTime(2026, 8, 20),
                    Amount = 50,
                    CategoryId = DefaultExpenseCategories.PaymentId,
                    Category = DefaultExpenseCategories.Payment
                },
                new()
                {
                    AccountId = accountId,
                    Date = new DateTime(2026, 8, 22),
                    Amount = -200,
                    Splits =
                    [
                        new() { Amount = -160, Type = SplitType.Principal, CategoryId = DefaultExpenseCategories.PaymentId, Category = DefaultExpenseCategories.Payment },
                        new() { Amount = -40, Type = SplitType.Interest, CategoryId = DefaultExpenseCategories.InterestId, Category = DefaultExpenseCategories.Interest }
                    ]
                },
                new()
                {
                    AccountId = accountId,
                    Date = new DateTime(2026, 9, 1),
                    Amount = 0.10m,
                    CategoryId = DefaultExpenseCategories.InterestId,
                    Category = DefaultExpenseCategories.Interest
                }
            ];

            Assert.That(StatementPeriodInterest.Compute(current, [older, current], posted), Is.EqualTo(-38.75m));
            Assert.That(StatementPeriodInterest.Compute(older, [older, current], posted), Is.EqualTo(0.40m));
        }

        private static void TryDelete(string path)
        {
            foreach (var file in new[] { path, path + "-wal", path + "-shm" })
            {
                try
                {
                    if (File.Exists(file))
                        File.Delete(file);
                }
                catch (IOException)
                {
                }
            }
        }
    }
}
