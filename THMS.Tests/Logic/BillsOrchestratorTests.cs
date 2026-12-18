using THMS.Data.Stores;
using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Finance.Transactions;
using THMS.Logic.Finance.Transactions;
using THMS.Logic.Orchestrators;
using THMS.Logic.Orchestrators.Finance;
using THMS.Logic.ViewModels.Finance;

namespace THMS.Tests.Logic
{
    [TestFixture]
    public class BillsOrchestratorTests
    {
        [Test]
        public void GetBills_DedupsStatementOverMatchingTransfer()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            statements.Save(new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = DateTime.Today.AddDays(-15),
                DueDate = DateTime.Today.AddDays(7),
                AmountDue = 220,
                StatementBalance = 220
            });
            transactions.AddRecurringTransferRule(new RecurringTransferRule
            {
                FromAccountId = checking.Id,
                ToAccountId = card.Id,
                Description = "Card payment",
                Amount = 125,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = DateTime.Today.AddDays(6),
                IsActive = true
            });

            var rows = new BillsOrchestrator(accounts, transactions, statements).GetBills(card.Id, DateTime.Today);
            var checkingRows = new BillsOrchestrator(accounts, transactions, statements).GetBills(checking.Id, DateTime.Today);

            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].Kind, Is.EqualTo(BillKinds.Statement));
            Assert.That(rows[0].Amount, Is.EqualTo(220m));
            Assert.That(rows[0].DestinationAccountId, Is.EqualTo(card.Id));
            Assert.That(rows[0].FundingAccountId, Is.EqualTo(Guid.Empty));
            Assert.That(rows[0].OtherAccountName, Is.EqualTo(""));
            Assert.That(checkingRows, Has.Count.EqualTo(1));
            Assert.That(checkingRows[0].Kind, Is.EqualTo(BillKinds.Transfer));
            Assert.That(checkingRows[0].Amount, Is.EqualTo(-125m));
            Assert.That(checkingRows[0].OtherAccountId, Is.EqualTo(card.Id));
        }

        [Test]
        public void GetBills_IncludesRecurringExpensesAndBankTransfers()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var hsa = new BankAccount { Name = "HSA", Institution = "X", AccountNumber = "3", WebsiteUrl = "" };
            accounts.UpsertAccount(hsa);
            transactions.AddRecurringSingleRule(new RecurringSingleTransactionRule
            {
                AccountId = checking.Id,
                Description = "Comcast",
                Amount = -80,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = DateTime.Today.AddDays(3),
                IsActive = true
            });
            transactions.AddRecurringTransferRule(new RecurringTransferRule
            {
                FromAccountId = checking.Id,
                ToAccountId = hsa.Id,
                Description = "HSA Transfer",
                Amount = 448,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = DateTime.Today.AddDays(4),
                IsActive = true
            });

            var rows = new BillsOrchestrator(accounts, transactions, statements).GetBills(checking.Id, DateTime.Today);
            var hsaRows = new BillsOrchestrator(accounts, transactions, statements).GetBills(hsa.Id, DateTime.Today);

            Assert.That(rows, Has.Some.Matches<BillRow>(r => r.Notes == "Comcast" && r.Kind == BillKinds.Recurring && r.Amount == -80m));
            Assert.That(rows, Has.Some.Matches<BillRow>(r => r.Notes == "HSA Transfer" && r.Kind == BillKinds.Transfer && r.Amount == -448m && r.OtherAccountId == hsa.Id && r.OtherAccountName == "To HSA"));
            Assert.That(hsaRows, Has.Some.Matches<BillRow>(r => r.Notes == "HSA Transfer" && r.Amount == 448m && r.OtherAccountId == checking.Id && r.OtherAccountName == "From Checking"));
        }

        [Test]
        public void UpdateSingleRule_RefreshesBillCreatedFromThatRule()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var rules = new RecurringRuleOrchestrator(transactions);
            var rule = new RecurringSingleTransactionRule
            {
                AccountId = checking.Id,
                Description = "Comcast",
                Amount = -80,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = DateTime.Today.AddDays(3),
                IsActive = true
            };
            rules.AddSingleRule(rule);
            var bills = new BillsOrchestrator(accounts, transactions, statements);
            Assert.That(bills.GetBills(checking.Id, DateTime.Today).Single(r => r.SourceId == rule.Id).Amount, Is.EqualTo(-80m));

            rule.Amount = -90;
            rule.Description = "Xfinity";
            rule.NextOccurrence = DateTime.Today.AddDays(6);
            rules.UpdateSingleRule(rule);

            var row = bills.GetBills(checking.Id, DateTime.Today).Single(r => r.SourceId == rule.Id);
            Assert.That(row.Kind, Is.EqualTo(BillKinds.Recurring));
            Assert.That(row.Notes, Is.EqualTo("Xfinity"));
            Assert.That(row.Amount, Is.EqualTo(-90m));
            Assert.That(row.DueDate, Is.EqualTo(DateTime.Today.AddDays(6).Date));
            Assert.That(
                transactions.GetAllFutureSingleTransactions().Count(f => !f.IsRealized && f.OriginId == rule.Id),
                Is.EqualTo(1));
        }

        [Test]
        public void UpdateTransferRule_RefreshesBillCreatedFromThatRule()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var rules = new RecurringRuleOrchestrator(transactions);
            var rule = new RecurringTransferRule
            {
                FromAccountId = checking.Id,
                ToAccountId = card.Id,
                Description = "Card payment",
                Amount = 125,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = DateTime.Today.AddDays(4),
                IsActive = true
            };
            rules.AddTransferRule(rule);

            rule.Amount = 140;
            rule.Description = "Card payoff";
            rule.NextOccurrence = DateTime.Today.AddDays(8);
            rules.UpdateTransferRule(rule);

            var bills = new BillsOrchestrator(accounts, transactions, statements);
            var row = bills.GetBills(checking.Id, DateTime.Today).Single(r => r.SourceId == rule.Id);
            Assert.That(row.Kind, Is.EqualTo(BillKinds.Transfer));
            Assert.That(row.Notes, Is.EqualTo("Card payoff"));
            Assert.That(row.Amount, Is.EqualTo(-140m));
            Assert.That(row.DueDate, Is.EqualTo(DateTime.Today.AddDays(8).Date));
            Assert.That(
                transactions.GetAllFutureTransferTransactions().Count(f => !f.IsRealized && f.OriginId == rule.Id),
                Is.EqualTo(1));
        }

        [Test]
        public void GetPayFromChoices_StartsWithBlank()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var choices = new BillsOrchestrator(accounts, transactions, statements).GetPayFromChoices();

            Assert.That(choices[0].Id, Is.EqualTo(Guid.Empty));
            Assert.That(choices[0].Name, Is.EqualTo(""));
            Assert.That(choices.Any(c => c.Id == checking.Id && c.Name == checking.Name), Is.True);
            Assert.That(choices.Any(c => c.Id == card.Id), Is.True);
        }

        [Test]
        public void PayFrom_IncludesMortgageEscrowForAnUntrackedBill()
        {
            var mortgage = new MortgageAccount { Name = "RoundPoint", Type = AccountType.Mortgage };
            var tax = new UntrackedAccount { Name = "County", Type = AccountType.Tax };
            var card = new CreditAccount { Name = "Card", Type = AccountType.CreditCard };

            Assert.That(PayFromChoice.IsFundingSource(tax, mortgage), Is.True);
            Assert.That(PayFromChoice.DisplayName(mortgage), Is.EqualTo("RoundPoint escrow"));
            Assert.That(PayFromChoice.IsFundingSource(card, mortgage), Is.False);
            Assert.That(PayFromChoice.IsFundingSource(tax, tax), Is.False);
        }

        [Test]
        public void GetEscrowProjection_KeepsLoanAndEscrowOnSeparateBalances()
        {
            var accounts = new InMemoryAccountDataStore();
            var transactions = new InMemoryTransactionDataStore();
            var statements = new InMemoryAccountStatementDataStore();
            var mortgage = new MortgageAccount
            {
                Name = "RoundPoint",
                Type = AccountType.Mortgage,
                Principal = -100000m,
                EscrowBalance = 2000m
            };
            var checking = new BankAccount { Name = "Checking", Type = AccountType.Checking };
            var tax = new UntrackedAccount { Name = "County", Type = AccountType.Tax };
            var insurance = new UntrackedAccount { Name = "Hazard", Type = AccountType.Insurance };
            accounts.UpsertAccount(mortgage);
            accounts.UpsertAccount(checking);
            accounts.UpsertAccount(tax);
            accounts.UpsertAccount(insurance);
            statements.Save(new MortgageStatement
            {
                AccountId = mortgage.Id,
                StatementDate = new DateTime(2026, 1, 5),
                StatementBalance = -100000m,
                EscrowBalance = 1800m,
                DueDate = new DateTime(2026, 2, 1),
                AmountDue = 2000m
            });
            transactions.AddPostedTransferTransaction(new PostedTransferTransaction
            {
                AccountId = mortgage.Id,
                FromAccountId = mortgage.Id,
                ToAccountId = tax.Id,
                Date = new DateTime(2026, 1, 20),
                Amount = -100m,
                Description = "Posted tax",
                MortgageSleeve = MortgageSleeve.Escrow,
                ImportedStatus = ImportedStatus.Matched
            });
            transactions.AddFutureSingleTransaction(new FutureSingleTransaction
            {
                AccountId = checking.Id,
                Date = new DateTime(2026, 2, 1),
                Amount = -2000m,
                Description = "Mortgage payment",
                Status = ExpectedStatus.Scheduled,
                Splits = MortgagePayment.Build(-2000m, checking.Id, mortgage.Id,
                [
                    new MortgagePaymentPart(MortgageSleeve.Loan, 1500m),
                    new MortgagePaymentPart(MortgageSleeve.Escrow, 500m)
                ])
            });
            transactions.AddFutureSingleTransaction(new FutureSingleTransaction
            {
                AccountId = mortgage.Id,
                Date = new DateTime(2026, 2, 1),
                Amount = -80m,
                Description = "Interest",
                MortgageSleeve = MortgageSleeve.Loan,
                Status = ExpectedStatus.Scheduled
            });
            transactions.AddFutureTransferTransaction(new FutureTransferTransaction
            {
                FromAccountId = mortgage.Id,
                ToAccountId = tax.Id,
                Date = new DateTime(2026, 2, 15),
                Amount = 400m,
                Description = "County tax",
                Status = ExpectedStatus.Scheduled
            });
            transactions.AddRecurringTransferRule(new RecurringTransferRule
            {
                FromAccountId = mortgage.Id,
                ToAccountId = insurance.Id,
                Amount = 120m,
                Description = "Insurance",
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = new DateTime(2026, 2, 20),
                IsActive = true
            });

            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var asOf = new DateTime(2026, 2, 1);
            var loan = orchestrator.GetProjection(mortgage.Id, asOf);
            var escrow = orchestrator.GetEscrowProjection(mortgage.Id, asOf);

            Assert.That(orchestrator.GetEscrowProjection(checking.Id, asOf), Is.Null);
            Assert.That(loan.OpeningBalance, Is.EqualTo(-100000m));
            Assert.That(loan.Rows.Select(row => row.Description), Does.Contain("Interest"));
            Assert.That(loan.Rows.Select(row => row.Description), Does.Contain("Mortgage payment"));
            Assert.That(loan.Rows.Select(row => row.Description), Does.Not.Contain("County tax"));
            Assert.That(loan.Rows.Select(row => row.Description), Does.Not.Contain("Insurance"));
            Assert.That(loan.Rows.Single(row => row.Description == "Mortgage payment").Amount, Is.EqualTo(1500m));

            Assert.That(escrow, Is.Not.Null);
            Assert.That(escrow!.OpeningBalance, Is.EqualTo(1700m));
            Assert.That(escrow.Rows.Select(row => row.Description), Is.EqualTo(new[]
            {
                "Mortgage payment",
                "County tax",
                "Insurance"
            }));
            Assert.That(escrow.Rows.Select(row => row.Amount), Is.EqualTo(new[] { 500m, -400m, -120m }));
            Assert.That(escrow.Rows.Select(row => row.Balance), Is.EqualTo(new[] { 2200m, 1800m, 1680m }));
        }

        [Test]
        public void Schedule_KeepsEveryBillDueOnTheSameDayOffTheLedger()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var due = DateTime.Today.AddDays(-4);
            transactions.AddRecurringSingleRule(new RecurringSingleTransactionRule
            {
                AccountId = checking.Id,
                Description = "Donation: St Laurence",
                Amount = -80,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = due,
                IsActive = true
            });
            transactions.AddRecurringSingleRule(new RecurringSingleTransactionRule
            {
                AccountId = checking.Id,
                Description = "Service: ARS Houston",
                Amount = -22,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = due,
                IsActive = true
            });
            transactions.AddRecurringSingleRule(new RecurringSingleTransactionRule
            {
                AccountId = checking.Id,
                Description = "Electric",
                Amount = -40,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = due,
                IsActive = true
            });
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var rows = orchestrator.GetBills(checking.Id, DateTime.Today);
            foreach (var row in rows)
                row.Pay = true;

            orchestrator.Schedule(rows);

            var bills = orchestrator.GetBills(checking.Id, DateTime.Today);
            Assert.That(bills.Select(r => r.Notes), Is.EquivalentTo(new[]
            {
                "Donation: St Laurence",
                "Service: ARS Houston",
                "Electric"
            }));
            Assert.That(bills.Select(r => r.Status), Is.All.EqualTo(BillStatuses.Scheduled));
            Assert.That(transactions.GetPostedTransactions(checking.Id), Is.Empty);
        }

        [Test]
        public void Schedule_HoldsCashAndDoesNotPost()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            checking.PostedBalance = 1000;
            accounts.UpsertAccount(checking);
            transactions.AddRecurringSingleRule(new RecurringSingleTransactionRule
            {
                AccountId = checking.Id,
                Description = "Rent",
                Amount = -1850,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = DateTime.Today.AddDays(5),
                IsActive = true
            });
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var rows = orchestrator.GetBills(checking.Id, DateTime.Today);
            rows[0].Pay = true;

            var scheduled = orchestrator.Schedule(rows);
            Assert.That(scheduled, Has.Count.EqualTo(1));
            Assert.That(transactions.GetPostedTransactions(checking.Id), Is.Empty);
            Assert.That(orchestrator.GetBills(checking.Id, DateTime.Today).Single().Status, Is.EqualTo(BillStatuses.Scheduled));
        }

        [Test]
        public void MatchScheduled_ClearsIntentAndAdvancesRule()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var due = DateTime.Today.AddDays(2);
            var rule = new RecurringSingleTransactionRule
            {
                AccountId = checking.Id,
                Description = "Spotify",
                Amount = -11.96m,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = due,
                IsActive = true,
                IsUserCreated = true
            };
            transactions.AddRecurringSingleRule(rule);
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var row = orchestrator.GetBills(checking.Id, DateTime.Today).Single();
            row.Pay = true;
            orchestrator.Schedule([row]);

            transactions.AddPostedTransaction(new PostedTransaction
            {
                AccountId = checking.Id,
                Date = due.AddDays(1),
                Amount = -11.96m,
                Description = "SPOTIFY"
            });

            Assert.That(orchestrator.MatchScheduled(), Is.EqualTo(1));
            var posted = transactions.GetPostedTransactions(checking.Id).Single();
            Assert.That(posted.RecommendedExpectedId, Is.Not.Null);
            Assert.That(posted.ImportedStatus, Is.EqualTo(ImportedStatus.Unreconciled));
            var updated = transactions.GetRecurringSingleRule(rule.Id)!;
            Assert.That(updated.LastOccurrence, Is.Null);
            new ReconciliationOrchestrator(transactions).AcceptMatch(posted.Id);
            updated = transactions.GetRecurringSingleRule(rule.Id)!;
            Assert.That(updated.LastOccurrence, Is.EqualTo(due.AddDays(1)));
            Assert.That(updated.NextOccurrence, Is.EqualTo(due.AddDays(1).AddMonths(1)));
            Assert.That(orchestrator.GetBills(checking.Id, DateTime.Today).Any(r => r.Notes == "Spotify" && r.Status == BillStatuses.Scheduled), Is.False);
        }

        [Test]
        public void Unschedule_ReturnsBillToDue()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            transactions.AddRecurringSingleRule(new RecurringSingleTransactionRule
            {
                AccountId = checking.Id,
                Description = "Zoo",
                Amount = -20,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = DateTime.Today.AddDays(1),
                IsActive = true
            });
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var row = orchestrator.GetBills(checking.Id, DateTime.Today).Single();
            row.Pay = true;
            var intent = orchestrator.Schedule([row]).Single();
            orchestrator.Unschedule(intent);

            var bills = orchestrator.GetBills(checking.Id, DateTime.Today);
            Assert.That(bills, Has.Count.EqualTo(1));
            Assert.That(bills[0].Status, Is.EqualTo(BillStatuses.Due));
        }

        [Test]
        public void GetBills_IncludesOverdueRecurringExpense()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            transactions.AddRecurringSingleRule(new RecurringSingleTransactionRule
            {
                AccountId = checking.Id,
                Description = "Overdue donation",
                Amount = -25,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = DateTime.Today.AddDays(-10),
                IsActive = true
            });

            var rows = new BillsOrchestrator(accounts, transactions, statements).GetBills(checking.Id, DateTime.Today);

            Assert.That(rows, Has.Some.Matches<BillRow>(r => r.Notes == "Overdue donation" && r.Amount == -25m && r.Status == BillStatuses.Pending));
        }

        [Test]
        public void GenerateForecast_SkipsOccurrenceCoveredByScheduledIntent()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var due = DateTime.Today.AddDays(3);
            transactions.AddRecurringSingleRule(new RecurringSingleTransactionRule
            {
                AccountId = checking.Id,
                Description = "Gym",
                Amount = -40,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = due,
                IsActive = true
            });
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var row = orchestrator.GetBills(checking.Id, DateTime.Today).Single();
            row.Pay = true;
            orchestrator.Schedule([row]);

            var forecast = new TransactionOrchestrator(transactions).GenerateForecast(
                checking.Id, DateTime.Today, DateTime.Today.AddDays(40));

            Assert.That(forecast.Any(v => v.Date.Date == due.Date && Math.Abs(v.Amount) == 40m), Is.False);
            Assert.That(forecast.Any(v => v.Date.Date == due.AddMonths(1).Date && Math.Abs(v.Amount) == 40m), Is.True);
        }

        [Test]
        public void AddManual_ForStatementCoversDueBill()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var statement = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = DateTime.Today.AddDays(-15),
                DueDate = DateTime.Today.AddDays(7),
                AmountDue = 220,
                StatementBalance = 220
            };
            statements.Save(statement);
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);

            orchestrator.AddManual(card.Id, checking.Id, 220, statement.DueDate, "Card payment", statement.Id);

            var rows = orchestrator.GetBills(card.Id, DateTime.Today);
            var checkingRows = orchestrator.GetBills(checking.Id, DateTime.Today);
            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].Status, Is.EqualTo(BillStatuses.Scheduled));
            Assert.That(rows[0].FundingAccountId, Is.EqualTo(checking.Id));
            Assert.That(rows[0].Amount, Is.EqualTo(220m));
            Assert.That(rows[0].OtherAccountId, Is.EqualTo(checking.Id));
            Assert.That(rows[0].SourceId, Is.EqualTo(statement.Id));
            Assert.That(checkingRows, Has.Count.EqualTo(1));
            Assert.That(checkingRows[0].Amount, Is.EqualTo(-220m));
            Assert.That(checkingRows[0].OtherAccountId, Is.EqualTo(card.Id));
        }

        [Test]
        public void AddManual_ReplacesStatementDueWhenAmountAndDateDiffer()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var asOf = new DateTime(2026, 10, 5);
            var statement = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 9, 28),
                DueDate = new DateTime(2026, 10, 20),
                StatementBalance = 1000m,
                AmountDue = 220m
            };
            statements.Save(statement);
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var payDate = statement.DueDate.AddDays(2);

            orchestrator.AddManual(card.Id, checking.Id, 150m, payDate, "Card payment", statement.Id);

            var rows = orchestrator.GetBills(card.Id, asOf);
            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].Status, Is.EqualTo(BillStatuses.Scheduled));
            Assert.That(rows[0].Amount, Is.EqualTo(150m));
            Assert.That(rows[0].DueDate, Is.EqualTo(payDate));
            Assert.That(rows.Any(row => row.Status == BillStatuses.Due), Is.False);

            var projection = orchestrator.GetProjection(card.Id, asOf);
            Assert.That(projection.Rows.Select(row => row.Description), Is.EqualTo(new[] { "Card payment" }));
            Assert.That(projection.Rows[0].Amount, Is.EqualTo(150m));
            Assert.That(projection.Rows[0].Date, Is.EqualTo(payDate));
        }

        [Test]
        public void GetBills_UsesOnlyLatestStatementPerAccount()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var mortgage = new MortgageAccount
            {
                Name = "Mortgage: RoundPoint",
                WebsiteUrl = "https://roundpoint.example"
            };
            accounts.UpsertAccount(mortgage);
            statements.Save(new MortgageStatement
            {
                AccountId = mortgage.Id,
                StatementDate = new DateTime(2026, 7, 3),
                DueDate = new DateTime(2026, 8, 1),
                AmountDue = 3257.20m,
                StatementBalance = 39700
            });
            statements.Save(new MortgageStatement
            {
                AccountId = mortgage.Id,
                StatementDate = new DateTime(2026, 8, 3),
                DueDate = new DateTime(2026, 9, 1),
                AmountDue = 3257.20m,
                StatementBalance = 39650
            });
            statements.Save(new MortgageStatement
            {
                AccountId = mortgage.Id,
                StatementDate = new DateTime(2026, 9, 3),
                DueDate = new DateTime(2026, 10, 1),
                AmountDue = 3257.20m,
                StatementBalance = 39594.91m
            });

            var rows = new BillsOrchestrator(accounts, transactions, statements).GetBills(mortgage.Id, DateTime.Today);

            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].DueDate, Is.EqualTo(new DateTime(2026, 10, 1)));
            Assert.That(rows[0].Amount, Is.EqualTo(3257.20m));
            Assert.That(rows[0].Kind, Is.EqualTo(BillKinds.Statement));
            Assert.That(rows[0].WebsiteUrl, Is.EqualTo("https://roundpoint.example"));
        }

        [Test]
        public void GetBills_DropsScheduledIntentsForOlderStatements()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var mortgage = new MortgageAccount { Name = "Mortgage: RoundPoint", WebsiteUrl = "" };
            accounts.UpsertAccount(mortgage);
            var older = new MortgageStatement
            {
                AccountId = mortgage.Id,
                StatementDate = new DateTime(2026, 8, 3),
                DueDate = new DateTime(2026, 9, 1),
                AmountDue = 3257.20m,
                StatementBalance = 39650
            };
            var latest = new MortgageStatement
            {
                AccountId = mortgage.Id,
                StatementDate = new DateTime(2026, 9, 3),
                DueDate = new DateTime(2026, 10, 1),
                AmountDue = 3257.20m,
                StatementBalance = 39594.91m
            };
            statements.Save(older);
            statements.Save(latest);
            transactions.AddFutureTransferTransaction(new FutureTransferTransaction
            {
                FromAccountId = checking.Id,
                ToAccountId = mortgage.Id,
                Amount = older.AmountDue,
                Date = older.DueDate,
                Origin = ExpectedOrigin.StatementPay,
                OriginId = older.Id,
                Status = ExpectedStatus.Scheduled,
                IsUserCreated = true,
                Description = mortgage.Name
            });
            transactions.AddFutureTransferTransaction(new FutureTransferTransaction
            {
                FromAccountId = checking.Id,
                ToAccountId = mortgage.Id,
                Amount = latest.AmountDue,
                Date = latest.DueDate,
                Origin = ExpectedOrigin.StatementPay,
                OriginId = latest.Id,
                Status = ExpectedStatus.Scheduled,
                IsUserCreated = true,
                Description = mortgage.Name
            });

            var rows = new BillsOrchestrator(accounts, transactions, statements).GetBills(mortgage.Id, DateTime.Today);

            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].DueDate, Is.EqualTo(latest.DueDate));
            Assert.That(rows[0].Status, Is.EqualTo(BillStatuses.Scheduled));
            Assert.That(transactions.GetAllFutureTransferTransactions().Count(e => !e.IsRealized), Is.EqualTo(1));
            Assert.That(transactions.GetAllFutureTransferTransactions().Single(e => !e.IsRealized).OriginId, Is.EqualTo(latest.Id));
        }

        [Test]
        public void GetBills_KeepsAPaymentWhenTheLatestStatementHasNoAmountDue()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var payDate = new DateTime(2027, 1, 12);
            var statement = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 12, 18),
                DueDate = payDate,
                AmountDue = 0,
                StatementBalance = -58.23m
            };
            statements.Save(statement);
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);

            orchestrator.AddManual(card.Id, checking.Id, 58.23m, payDate, card.Name, statement.Id);

            var cardRows = orchestrator.GetBills(card.Id, new DateTime(2026, 12, 16));
            var checkingRows = orchestrator.GetBills(checking.Id, new DateTime(2026, 12, 16));
            Assert.That(cardRows.Single().Amount, Is.EqualTo(58.23m));
            Assert.That(cardRows.Single().Status, Is.EqualTo(BillStatuses.Scheduled));
            Assert.That(cardRows.Single().OtherAccountId, Is.EqualTo(checking.Id));
            Assert.That(checkingRows.Single().Amount, Is.EqualTo(-58.23m));
            Assert.That(checkingRows.Single().OtherAccountId, Is.EqualTo(card.Id));
            Assert.That(transactions.GetAllFutureTransferTransactions().Single(item => !item.IsRealized).Amount, Is.EqualTo(58.23m));
        }

        [Test]
        public void AddManual_KeepsAPaymentOnAnEarlierStatementAfterANewerStatementExists()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var earlier = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 11, 17),
                DueDate = new DateTime(2026, 12, 12),
                AmountDue = 25m,
                StatementBalance = -58.23m
            };
            var newest = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 12, 18),
                DueDate = new DateTime(2027, 1, 12),
                AmountDue = 0,
                StatementBalance = -58.23m
            };
            statements.Save(earlier);
            statements.Save(newest);
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var payDate = new DateTime(2026, 12, 16);

            orchestrator.AddManual(card.Id, checking.Id, 58.23m, payDate, card.Name, earlier.Id);

            var saved = transactions.GetAllFutureTransferTransactions().Single(item => !item.IsRealized);
            Assert.That(saved.Origin, Is.EqualTo(ExpectedOrigin.Pay));
            Assert.That(saved.StatementId, Is.EqualTo(earlier.Id));
            var cardRows = orchestrator.GetBills(card.Id, payDate);
            var checkingRows = orchestrator.GetBills(checking.Id, payDate);
            Assert.That(cardRows.Single().Amount, Is.EqualTo(58.23m));
            Assert.That(cardRows.Single().Status, Is.EqualTo(BillStatuses.Scheduled));
            Assert.That(checkingRows.Single().Amount, Is.EqualTo(-58.23m));
            Assert.That(transactions.GetAllFutureTransferTransactions().Single(item => !item.IsRealized).Id, Is.EqualTo(saved.Id));
        }

        [Test]
        public void GetBills_DropsAnOlderStatementPaymentWhenTheLatestStatementHasNoAmountDue()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var older = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 11, 17),
                DueDate = new DateTime(2026, 12, 12),
                AmountDue = 25m,
                StatementBalance = -25m
            };
            var latest = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 12, 18),
                DueDate = new DateTime(2027, 1, 12),
                AmountDue = 0,
                StatementBalance = -58.23m
            };
            statements.Save(older);
            statements.Save(latest);
            transactions.AddFutureTransferTransaction(new FutureTransferTransaction
            {
                FromAccountId = checking.Id,
                ToAccountId = card.Id,
                Amount = older.AmountDue,
                Date = older.DueDate,
                Origin = ExpectedOrigin.StatementPay,
                OriginId = older.Id,
                StatementId = older.Id,
                Status = ExpectedStatus.Scheduled,
                IsUserCreated = true,
                Description = card.Name
            });

            var rows = new BillsOrchestrator(accounts, transactions, statements).GetBills(card.Id, new DateTime(2026, 12, 16));

            Assert.That(rows, Is.Empty);
            Assert.That(transactions.GetAllFutureTransferTransactions().Any(item => !item.IsRealized), Is.False);
        }

        [Test]
        public void GetBills_RecordedChargeIsNotABill()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            new AccountActivityOrchestrator(transactions, transactions).AddPosted(
                card.Id, new DateTime(2026, 9, 28), -42.50m, "Coffee", DefaultExpenseCategories.RestaurantsId);

            var cardRows = new BillsOrchestrator(accounts, transactions, statements).GetBills(card.Id, DateTime.Today);
            var checkingRows = new BillsOrchestrator(accounts, transactions, statements).GetBills(checking.Id, DateTime.Today);

            Assert.That(cardRows, Has.None.Matches<BillRow>(r => r.Notes == "Coffee"));
            Assert.That(checkingRows, Has.None.Matches<BillRow>(r => r.Notes == "Coffee"));
            Assert.That(transactions.GetPostedTransactions(card.Id).Single().ImportedStatus, Is.EqualTo(ImportedStatus.Matched));
        }

        [Test]
        public void GetBills_IncludesSplitTransferNetOnTheOtherAccount()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var paycheck = new FutureSingleTransaction
            {
                AccountId = checking.Id,
                Date = DateTime.Today.AddDays(2),
                Amount = 1000,
                Description = "Paycheck",
                Origin = ExpectedOrigin.Manual,
                Status = ExpectedStatus.Planned,
                IsUserCreated = true,
                Splits =
                [
                    new SplitTransactionRow
                    {
                        Amount = 1100,
                        Type = SplitType.Income,
                        CategoryId = DefaultExpenseCategories.UncategorizedId
                    },
                    new SplitTransactionRow
                    {
                        Amount = -100,
                        Type = SplitType.Transfer,
                        TransferAccountId = card.Id
                    }
                ]
            };
            transactions.AddFutureSingleTransaction(paycheck);

            var checkingRows = new BillsOrchestrator(accounts, transactions, statements).GetBills(checking.Id, DateTime.Today);
            var cardRows = new BillsOrchestrator(accounts, transactions, statements).GetBills(card.Id, DateTime.Today);

            Assert.That(checkingRows, Has.Some.Matches<BillRow>(r => r.Notes == "Paycheck" && r.Amount == 1000m));
            Assert.That(cardRows, Has.Some.Matches<BillRow>(r => r.Notes == "Paycheck" && r.Amount == 100m && r.OtherAccountId == checking.Id));
        }

        [Test]
        public void MatchToImported_MatchesDueBill()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var due = DateTime.Today.AddDays(1);
            transactions.AddRecurringSingleRule(new RecurringSingleTransactionRule
            {
                AccountId = checking.Id,
                Description = "Netflix",
                Amount = -15.99m,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = due,
                IsActive = true
            });
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var bill = orchestrator.GetBills(checking.Id, DateTime.Today).Single();
            var posted = new PostedTransaction
            {
                AccountId = checking.Id,
                Date = due,
                Amount = -15.99m,
                Description = "NETFLIX.COM",
                ImportedStatus = ImportedStatus.Unreconciled
            };
            transactions.AddPostedTransaction(posted);

            orchestrator.MatchToImported(bill, posted.Id);

            Assert.That(transactions.GetPostedTransaction(posted.Id)!.ImportedStatus, Is.EqualTo(ImportedStatus.Matched));
            Assert.That(orchestrator.GetBills(checking.Id, DateTime.Today)
                .Any(r => r.Notes == "Netflix" && r.DueDate == due), Is.False);
        }

        [Test]
        public void AddEnteredBill_OneTimeWithoutCredit_IsATransactionOnTheBills()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var due = new DateTime(2026, 10, 20);

            orchestrator.AddEnteredBill(
                checking.Id, "Comcast", -80m, DefaultExpenseCategories.UtilityId, due,
                creditAccountId: null, creditCategoryId: null, frequency: null);

            var bill = orchestrator.GetBills(checking.Id, new DateTime(2026, 10, 2)).Single();
            Assert.That(bill.Notes, Is.EqualTo("Comcast"));
            Assert.That(bill.Amount, Is.EqualTo(-80m));
            Assert.That(bill.DueDate, Is.EqualTo(due));
            Assert.That(bill.Kind, Is.EqualTo(BillKinds.Manual));
            Assert.That(transactions.GetAllRecurringSingleRules(), Is.Empty);
            Assert.That(transactions.GetFutureSingleTransactions(checking.Id).Single().CategoryId,
                Is.EqualTo(DefaultExpenseCategories.UtilityId));
        }

        [Test]
        public void AddEnteredBill_StoresSplitAmountsForLoanAndEscrow()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var due = new DateTime(2026, 10, 20);
            var loan = Guid.NewGuid();
            var escrow = Guid.NewGuid();
            List<SplitTransactionRow> splits =
            [
                TransferSplit(-1600m, checking.Id, loan),
                TransferSplit(-400m, checking.Id, escrow)
            ];

            orchestrator.AddEnteredBill(
                checking.Id, "Mortgage", -2000m, DefaultExpenseCategories.UncategorizedId, due,
                creditAccountId: null, creditCategoryId: null, frequency: null, splits);

            var saved = transactions.GetFutureSingleTransactions(checking.Id).Single();
            Assert.That(saved.Splits, Has.Count.EqualTo(2));
            Assert.That(saved.Splits.Sum(split => split.Amount), Is.EqualTo(-2000m));
            Assert.That(saved.Splits.Select(split => split.ToAccountId), Is.EquivalentTo(new Guid?[] { loan, escrow }));

            orchestrator.AddEnteredBill(
                checking.Id, "Mortgage recurring", -2000m, DefaultExpenseCategories.UncategorizedId, due,
                creditAccountId: null, creditCategoryId: null, RecurrenceFrequency.Monthly, splits);
            var rule = transactions.GetAllRecurringSingleRules().Single();
            var planned = transactions.GetFutureSingleTransactions(checking.Id)
                .Single(item => item.Description == "Mortgage recurring");
            Assert.That(rule.Splits.Sum(split => split.Amount), Is.EqualTo(-2000m));
            Assert.That(planned.Splits.Sum(split => split.Amount), Is.EqualTo(-2000m));
        }

        private static SplitTransactionRow TransferSplit(decimal amount, Guid fromAccountId, Guid toAccountId) =>
            new()
            {
                Amount = amount,
                Type = SplitType.Transfer,
                CategoryId = DefaultExpenseCategories.PaymentId,
                Category = DefaultExpenseCategories.Payment,
                FromAccountId = fromAccountId,
                ToAccountId = toAccountId
            };

        [Test]
        public void AddEnteredBill_OneTimeWithCredit_IsATransferOnTheBills()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var due = new DateTime(2026, 10, 20);

            orchestrator.AddEnteredBill(
                card.Id, "Promo installment", 150m, DefaultExpenseCategories.PaymentId, due,
                checking.Id, DefaultExpenseCategories.PaymentId, frequency: null);

            var cardBill = orchestrator.GetBills(card.Id, new DateTime(2026, 10, 2)).Single();
            var checkingBill = orchestrator.GetBills(checking.Id, new DateTime(2026, 10, 2)).Single();
            Assert.That(cardBill.Amount, Is.EqualTo(150m));
            Assert.That(cardBill.OtherAccountId, Is.EqualTo(checking.Id));
            Assert.That(checkingBill.Amount, Is.EqualTo(-150m));
            Assert.That(transactions.GetAllRecurringTransferRules(), Is.Empty);
            var transfer = transactions.GetAllFutureTransferTransactions().Single();
            Assert.That(transfer.FromAccountId, Is.EqualTo(checking.Id));
            Assert.That(transfer.ToAccountId, Is.EqualTo(card.Id));
            Assert.That(transfer.CategoryId, Is.EqualTo(DefaultExpenseCategories.PaymentId));
            Assert.That(transfer.TargetCategoryId, Is.EqualTo(DefaultExpenseCategories.PaymentId));
        }

        [Test]
        public void RemoveStatementBill_DropsTheBillAndKeepsTheStatement()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var older = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = DateTime.Today.AddDays(-45),
                DueDate = DateTime.Today.AddDays(-20),
                AmountDue = 100,
                StatementBalance = 100
            };
            var latest = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = DateTime.Today.AddDays(-15),
                DueDate = DateTime.Today.AddDays(7),
                AmountDue = 220,
                StatementBalance = 220
            };
            statements.Save(older);
            statements.Save(latest);
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            Assert.That(orchestrator.GetBills(card.Id, DateTime.Today).Single().Kind, Is.EqualTo(BillKinds.Statement));

            orchestrator.AddManual(card.Id, checking.Id, 220, latest.DueDate, "Card payment", latest.Id);
            Assert.That(transactions.GetAllFutureTransferTransactions().Count(), Is.EqualTo(1));

            orchestrator.RemoveStatementBill(latest.Id);

            Assert.That(orchestrator.GetBills(card.Id, DateTime.Today), Is.Empty);
            Assert.That(orchestrator.GetBills(checking.Id, DateTime.Today), Is.Empty);
            Assert.That(transactions.GetAllFutureTransferTransactions().Count(), Is.EqualTo(0));
            Assert.That(transactions.GetPostedTransactions(checking.Id), Is.Empty);
            var saved = statements.Get(latest.Id);
            Assert.That(saved!.BillCleared, Is.True);
            Assert.That(saved.AmountDue, Is.EqualTo(220m));
            Assert.That(statements.Get(older.Id)!.BillCleared, Is.False);
        }

        [Test]
        public void AcceptMatch_RemovesStatementBillWhenPaymentCoversAmountDue()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var asOf = new DateTime(2026, 10, 17);
            var statement = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 10, 7),
                DueDate = new DateTime(2026, 11, 3),
                AmountDue = 200m,
                StatementBalance = 800m
            };
            statements.Save(statement);
            var expected = StatementPayment(checking.Id, card.Id, statement, "AMEX");
            transactions.AddFutureTransferTransaction(expected);
            var payment = CardPayment(card.Id, new DateTime(2026, 10, 10), 250m);
            transactions.AddPostedTransaction(payment);
            var bills = new BillsOrchestrator(accounts, transactions, statements);
            Assert.That(bills.GetBills(card.Id, asOf).Single().Notes, Is.EqualTo("AMEX"));

            new ReconciliationOrchestrator(transactions, statements).AcceptMatch(payment.Id, expected.Id, refreshBudgets: false);

            Assert.That(statements.Get(statement.Id)!.BillCleared, Is.True);
            Assert.That(bills.GetBills(card.Id, asOf), Is.Empty);
            Assert.That(transactions.GetPostedTransaction(payment.Id)!.Category, Is.EqualTo(DefaultExpenseCategories.Payment));
        }

        [Test]
        public void AcceptMatch_KeepsStatementBillWhenPaymentIsLessThanAmountDue()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var asOf = new DateTime(2026, 10, 17);
            var statement = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 10, 7),
                DueDate = new DateTime(2026, 11, 3),
                AmountDue = 200m,
                StatementBalance = 800m
            };
            statements.Save(statement);
            var expected = StatementPayment(checking.Id, card.Id, statement, "AMEX");
            transactions.AddFutureTransferTransaction(expected);
            var payment = CardPayment(card.Id, new DateTime(2026, 10, 10), 50m);
            transactions.AddPostedTransaction(payment);

            new ReconciliationOrchestrator(transactions, statements).AcceptMatch(payment.Id, expected.Id, refreshBudgets: false);

            var rows = new BillsOrchestrator(accounts, transactions, statements).GetBills(card.Id, asOf);
            Assert.That(statements.Get(statement.Id)!.BillCleared, Is.False);
            Assert.That(rows.Single().Notes, Is.EqualTo("Statement due"));
            Assert.That(rows.Single().Amount, Is.EqualTo(200m));
        }

        [Test]
        public void GetBills_RemovesStatementDueAlreadyMatchedByACoveringPayment()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var statement = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 10, 7),
                DueDate = new DateTime(2026, 11, 3),
                AmountDue = 200m,
                StatementBalance = 800m
            };
            statements.Save(statement);
            var payment = CardPayment(card.Id, new DateTime(2026, 10, 10), 200m);
            payment.ImportedStatus = ImportedStatus.Matched;
            transactions.AddPostedTransaction(payment);
            var expected = StatementPayment(checking.Id, card.Id, statement, "AMEX");
            expected.IsRealized = true;
            expected.PostedToTransactionId = payment.Id;
            transactions.AddFutureTransferTransaction(expected);

            var rows = new BillsOrchestrator(accounts, transactions, statements).GetBills(card.Id, new DateTime(2026, 10, 17));

            Assert.That(rows, Is.Empty);
            Assert.That(statements.Get(statement.Id)!.BillCleared, Is.True);
        }

        [Test]
        public void UndoMatch_RestoresStatementBill()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var asOf = new DateTime(2026, 10, 17);
            var statement = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 10, 7),
                DueDate = new DateTime(2026, 11, 3),
                AmountDue = 200m,
                StatementBalance = 800m
            };
            statements.Save(statement);
            var expected = StatementPayment(checking.Id, card.Id, statement, "AMEX");
            transactions.AddFutureTransferTransaction(expected);
            var payment = CardPayment(card.Id, new DateTime(2026, 10, 10), 250m);
            transactions.AddPostedTransaction(payment);
            var reconciliation = new ReconciliationOrchestrator(transactions, statements);
            reconciliation.AcceptMatch(payment.Id, expected.Id, refreshBudgets: false);

            reconciliation.UndoMatch(payment.Id);

            var rows = new BillsOrchestrator(accounts, transactions, statements).GetBills(card.Id, asOf);
            Assert.That(statements.Get(statement.Id)!.BillCleared, Is.False);
            Assert.That(rows.Single().Notes, Is.EqualTo("AMEX"));
            Assert.That(rows.Single().DueDate, Is.EqualTo(statement.DueDate));
        }

        private static FutureTransferTransaction StatementPayment(
            Guid checkingId,
            Guid cardId,
            CreditCardStatement statement,
            string description) =>
            new()
            {
                FromAccountId = checkingId,
                ToAccountId = cardId,
                Amount = statement.AmountDue,
                Date = statement.DueDate,
                Description = description,
                Origin = ExpectedOrigin.StatementPay,
                OriginId = statement.Id,
                StatementId = statement.Id,
                Status = ExpectedStatus.Scheduled,
                Category = DefaultExpenseCategories.Payment,
                CategoryId = DefaultExpenseCategories.PaymentId
            };

        private static PostedTransaction CardPayment(Guid cardId, DateTime date, decimal amount) =>
            new()
            {
                AccountId = cardId,
                Date = date,
                Amount = amount,
                Description = "Payment thank you"
            };

        [Test]
        public void UpdateDisplayedBill_ChangesTheScheduledStatementPaymentWithoutChangingTheStatement()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var asOf = new DateTime(2026, 10, 17);
            var statement = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 10, 7),
                DueDate = new DateTime(2026, 11, 3),
                AmountDue = 200m,
                StatementBalance = 800m,
                Notes = "October"
            };
            statements.Save(statement);
            var expected = StatementPayment(checking.Id, card.Id, statement, "AMEX");
            transactions.AddFutureTransferTransaction(expected);
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var row = orchestrator.GetBills(checking.Id, asOf).Single(item => item.IntentId == expected.Id);
            row.Notes = "AMEX payoff";
            row.DueDate = new DateTime(2026, 11, 5);
            row.Amount = -180m;

            orchestrator.UpdateDisplayedBill(row, checking.Id);

            var saved = transactions.GetFutureTransferTransaction(expected.Id);
            Assert.That(saved, Is.Not.Null);
            Assert.That(saved!.Description, Is.EqualTo("AMEX payoff"));
            Assert.That(saved.Date, Is.EqualTo(new DateTime(2026, 11, 5)));
            Assert.That(saved.Amount, Is.EqualTo(180m));
            Assert.That(saved.StatementId, Is.EqualTo(statement.Id));
            var storedStatement = statements.Get(statement.Id);
            Assert.That(storedStatement!.Notes, Is.EqualTo("October"));
            Assert.That(storedStatement.AmountDue, Is.EqualTo(200m));
            Assert.That(storedStatement.DueDate, Is.EqualTo(new DateTime(2026, 11, 3)));
        }

        [Test]
        public void UpdateDisplayedBill_ChangesDueNotesAndAmountOnTheRepresentedRow()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var asOf = new DateTime(2026, 10, 2);
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            transactions.AddRecurringSingleRule(new RecurringSingleTransactionRule
            {
                AccountId = checking.Id,
                Description = "Comcast",
                Amount = -80m,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = asOf,
                IsActive = true,
                IsUserCreated = true,
                CategoryId = DefaultExpenseCategories.UtilityId
            });
            var statement = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 9, 20),
                DueDate = new DateTime(2026, 10, 15),
                AmountDue = 220m,
                StatementBalance = 220m
            };
            statements.Save(statement);

            var ruleRow = orchestrator.GetBills(checking.Id, asOf).Single(item => item.Notes == "Comcast");
            ruleRow.Notes = "Xfinity";
            ruleRow.DueDate = new DateTime(2026, 10, 9);
            ruleRow.Amount = -90m;
            orchestrator.UpdateDisplayedBill(ruleRow, checking.Id);

            var statementRow = orchestrator.GetBills(card.Id, asOf).Single();
            statementRow.Notes = "Card minimum";
            statementRow.DueDate = new DateTime(2026, 10, 20);
            statementRow.Amount = 180m;
            orchestrator.UpdateDisplayedBill(statementRow, card.Id);

            var rule = transactions.GetAllRecurringSingleRules().Single();
            Assert.That(rule.Description, Is.EqualTo("Xfinity"));
            Assert.That(rule.NextOccurrence, Is.EqualTo(new DateTime(2026, 10, 9)));
            Assert.That(rule.Amount, Is.EqualTo(-90m));
            var savedStatement = statements.Get(statement.Id);
            Assert.That(savedStatement!.Notes, Is.EqualTo("Card minimum"));
            Assert.That(savedStatement.DueDate, Is.EqualTo(new DateTime(2026, 10, 20)));
            Assert.That(savedStatement.AmountDue, Is.EqualTo(180m));
        }

        [Test]
        public void DeleteEnteredBill_RemovesOneTimeTransactionAndTransfer()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var due = new DateTime(2026, 10, 20);
            orchestrator.AddEnteredBill(
                checking.Id, "Comcast", -80m, DefaultExpenseCategories.UtilityId, due,
                creditAccountId: null, creditCategoryId: null, frequency: null);
            orchestrator.AddEnteredBill(
                card.Id, "Promo installment", 150m, DefaultExpenseCategories.PaymentId, due,
                checking.Id, DefaultExpenseCategories.PaymentId, frequency: null);

            var single = orchestrator.GetBills(checking.Id, new DateTime(2026, 10, 2)).Single(r => r.Notes == "Comcast");
            var transfer = orchestrator.GetBills(card.Id, new DateTime(2026, 10, 2)).Single();
            orchestrator.DeleteEnteredBill(single.IntentId!.Value);
            orchestrator.DeleteEnteredBill(transfer.IntentId!.Value);

            Assert.That(orchestrator.GetBills(checking.Id, new DateTime(2026, 10, 2)), Is.Empty);
            Assert.That(orchestrator.GetBills(card.Id, new DateTime(2026, 10, 2)), Is.Empty);
        }

        [Test]
        public void AddEnteredBill_RecurringWithoutCredit_IsASingleAccountBill()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var due = new DateTime(2026, 10, 20);

            orchestrator.AddEnteredBill(
                checking.Id, "Spotify", -11.96m, DefaultExpenseCategories.UncategorizedId, due,
                creditAccountId: null, creditCategoryId: null, RecurrenceFrequency.Monthly);

            var rule = transactions.GetAllRecurringSingleRules().Single();
            Assert.That(rule.AccountId, Is.EqualTo(checking.Id));
            Assert.That(rule.Frequency, Is.EqualTo(RecurrenceFrequency.Monthly));
            Assert.That(rule.Amount, Is.EqualTo(-11.96m));
            Assert.That(rule.CategoryId, Is.EqualTo(DefaultExpenseCategories.UncategorizedId));
            Assert.That(orchestrator.GetBills(checking.Id, new DateTime(2026, 10, 2)).Single().Notes, Is.EqualTo("Spotify"));
        }

        [Test]
        public void AddEnteredBill_RecurringWithCredit_IsATransferBillWithBothCategories()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var due = new DateTime(2026, 10, 20);

            orchestrator.AddEnteredBill(
                card.Id, "Promo installment", 75m, DefaultExpenseCategories.InterestId, due,
                checking.Id, DefaultExpenseCategories.PaymentId, RecurrenceFrequency.BiWeekly);

            var rule = transactions.GetAllRecurringTransferRules().Single();
            Assert.That(rule.FromAccountId, Is.EqualTo(checking.Id));
            Assert.That(rule.ToAccountId, Is.EqualTo(card.Id));
            Assert.That(rule.Frequency, Is.EqualTo(RecurrenceFrequency.BiWeekly));
            Assert.That(rule.Amount, Is.EqualTo(75m));
            Assert.That(rule.CategoryId, Is.EqualTo(DefaultExpenseCategories.PaymentId));
            Assert.That(rule.TargetCategoryId, Is.EqualTo(DefaultExpenseCategories.InterestId));
            Assert.That(orchestrator.GetBills(card.Id, new DateTime(2026, 10, 2)), Has.Count.EqualTo(1));
            Assert.That(orchestrator.GetBills(checking.Id, new DateTime(2026, 10, 2)), Has.Count.EqualTo(1));
        }

        [Test]
        public void AddEnteredBill_RecurringContributionToInvestment_LeavesCheckingAndEntersTheInvestment()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var hsa = new InvestmentAccount
            {
                Name = "Fidelity HSA",
                Institution = "Fidelity",
                AccountNumber = "3",
                WebsiteUrl = "",
                Type = AccountType.Investment
            };
            accounts.UpsertAccount(hsa);
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var due = new DateTime(2026, 11, 13);

            orchestrator.AddEnteredBill(
                hsa.Id, "HSA contribution", 161m, DefaultExpenseCategories.UncategorizedId, due,
                checking.Id, DefaultExpenseCategories.UncategorizedId, RecurrenceFrequency.Monthly);

            var rule = transactions.GetAllRecurringTransferRules().Single();
            Assert.That(rule.FromAccountId, Is.EqualTo(checking.Id));
            Assert.That(rule.ToAccountId, Is.EqualTo(hsa.Id));
            Assert.That(rule.Amount, Is.EqualTo(161m));

            var asOf = new DateTime(2026, 11, 2);
            var checkingBill = orchestrator.GetBills(checking.Id, asOf).Single();
            var investmentBill = orchestrator.GetBills(hsa.Id, asOf).Single();
            Assert.That(checkingBill.Amount, Is.EqualTo(-161m));
            Assert.That(checkingBill.OtherAccountName, Is.EqualTo("To Fidelity HSA"));
            Assert.That(checkingBill.FundingAccountId, Is.EqualTo(checking.Id));
            Assert.That(checkingBill.FundingName, Is.EqualTo("Checking"));
            Assert.That(investmentBill.Amount, Is.EqualTo(161m));
            Assert.That(investmentBill.OtherAccountName, Is.EqualTo("From Checking"));
            Assert.That(investmentBill.FundingAccountId, Is.EqualTo(checking.Id));
            Assert.That(investmentBill.FundingName, Is.EqualTo("Checking"));
        }

        [Test]
        public void PaymentActions_RememberTheChosenCategoryForTheAccount()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var next = new DateTime(2026, 10, 9);
            var groceries = DefaultExpenseCategories.GroceriesId;

            orchestrator.SavePaymentPlan(
                card.Id, checking.Id, 200m, RecurrenceFrequency.Monthly, next, next.AddYears(1), groceries);

            var plan = orchestrator.GetPaymentPlan(card.Id);
            Assert.That(plan!.CategoryId, Is.EqualTo(groceries));
            Assert.That(plan.TargetCategoryId, Is.EqualTo(groceries));
            Assert.That(accounts.GetAllAccounts().Single(account => account.Id == card.Id).LastPaymentCategoryId, Is.EqualTo(groceries));
            Assert.That(orchestrator.LastPaymentCategoryId(card.Id), Is.EqualTo(groceries));

            var planned = transactions.GetAllFutureTransferTransactions()
                .Single(item => item.Origin == ExpectedOrigin.RecurringTransfer);
            Assert.That(planned.CategoryId, Is.EqualTo(groceries));
            Assert.That(planned.TargetCategoryId, Is.EqualTo(groceries));

            var paid = orchestrator.AddManual(card.Id, checking.Id, 50m, next, "Card payment");
            Assert.That(paid.CategoryId, Is.EqualTo(groceries));
            Assert.That(paid.TargetCategoryId, Is.EqualTo(groceries));

            statements.Save(new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = next.AddDays(-20),
                DueDate = next.AddDays(10),
                StatementBalance = 400m,
                AmountDue = 80m
            });
            orchestrator.DeletePaymentPlan(card.Id);
            var restaurants = DefaultExpenseCategories.RestaurantsId;
            var due = orchestrator.GetBills(card.Id, next).Single(row => row.Kind == BillKinds.Statement);
            due.Pay = true;
            due.FundingAccountId = checking.Id;
            due.PaymentCategoryId = restaurants;
            orchestrator.Schedule([due]);

            var scheduled = transactions.GetAllFutureTransferTransactions()
                .Single(item => item.Origin == ExpectedOrigin.StatementPay);
            Assert.That(scheduled.CategoryId, Is.EqualTo(restaurants));
            Assert.That(scheduled.TargetCategoryId, Is.EqualTo(restaurants));
            Assert.That(orchestrator.LastPaymentCategoryId(card.Id), Is.EqualTo(restaurants));
        }

        [Test]
        public void SavePaymentPlan_KeepsOneTransferAndShowsItOnBills()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var next = new DateTime(2026, 10, 9);
            var end = new DateTime(2027, 4, 9);

            orchestrator.SavePaymentPlan(card.Id, checking.Id, 200m, RecurrenceFrequency.BiWeekly, next, end);
            orchestrator.SavePaymentPlan(card.Id, checking.Id, 180m, RecurrenceFrequency.BiWeekly, next.AddDays(14), end);

            var plans = transactions.GetRecurringTransferRules(card.Id).Where(rule => rule.IsPaymentPlan).ToList();
            Assert.That(plans, Has.Count.EqualTo(1));
            Assert.That(plans[0].FromAccountId, Is.EqualTo(checking.Id));
            Assert.That(plans[0].ToAccountId, Is.EqualTo(card.Id));
            Assert.That(plans[0].Amount, Is.EqualTo(180m));
            Assert.That(plans[0].Frequency, Is.EqualTo(RecurrenceFrequency.BiWeekly));
            Assert.That(plans[0].NextOccurrence.Date, Is.EqualTo(next.AddDays(14)));
            Assert.That(plans[0].EndDate, Is.EqualTo(end));
            Assert.That(orchestrator.GetPaymentPlan(card.Id)!.Id, Is.EqualTo(plans[0].Id));

            var bills = orchestrator.GetBills(checking.Id, next);
            Assert.That(bills.Select(row => row.Notes), Is.EqualTo(new[] { "Card payment" }));
            Assert.That(bills[0].Amount, Is.EqualTo(-180m));
            Assert.That(bills[0].Kind, Is.EqualTo(BillKinds.Transfer));

            orchestrator.DeletePaymentPlan(card.Id);
            Assert.That(orchestrator.GetPaymentPlan(card.Id), Is.Null);
            Assert.That(orchestrator.GetBills(checking.Id, next), Is.Empty);
        }

        [Test]
        public void AddManual_AdvancesPaymentPlanByItsFrequency()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var next = new DateTime(2026, 10, 18);
            var end = new DateTime(2027, 4, 18);
            statements.Save(new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = next.AddDays(-20),
                DueDate = next.AddDays(5),
                StatementBalance = 900m,
                AmountDue = 180m
            });
            var statementId = statements.GetForAccount(card.Id).Single().Id;
            orchestrator.SavePaymentPlan(card.Id, checking.Id, 180m, RecurrenceFrequency.BiWeekly, next, end);

            orchestrator.AddManual(card.Id, checking.Id, 180m, next, "Card payment", statementId);

            var plan = orchestrator.GetPaymentPlan(card.Id);
            Assert.That(plan!.NextOccurrence.Date, Is.EqualTo(next.AddDays(14)));
            Assert.That(plan.LastOccurrence, Is.EqualTo(next));
            Assert.That(plan.IsActive, Is.True);

            var planned = transactions.GetAllFutureTransferTransactions()
                .Single(item => item.Origin == ExpectedOrigin.RecurringTransfer);
            var paid = transactions.GetAllFutureTransferTransactions()
                .Single(item => item.Origin == ExpectedOrigin.StatementPay);
            Assert.That(planned.Date, Is.EqualTo(next.AddDays(14)));
            Assert.That(paid.Date, Is.EqualTo(next));

            var checkingBills = orchestrator.GetBills(checking.Id, next);
            Assert.That(checkingBills.Select(row => row.DueDate), Is.EquivalentTo(new[] { next, next.AddDays(14) }));
            Assert.That(checkingBills.Select(row => row.Amount), Is.All.EqualTo(-180m));
            var cardBills = orchestrator.GetBills(card.Id, next);
            Assert.That(cardBills.Select(row => row.DueDate), Is.EquivalentTo(new[] { next, next.AddDays(14) }));
            Assert.That(cardBills.Select(row => row.Amount), Is.All.EqualTo(180m));

            orchestrator.AddManual(card.Id, checking.Id, 200m, next, "Card payment", statementId);
            Assert.That(orchestrator.GetPaymentPlan(card.Id)!.NextOccurrence.Date, Is.EqualTo(next.AddDays(14)));
        }

        [Test]
        public void AddManual_LeavesPaymentPlanWhenNextDateIsMoreThanHalfAnIntervalAfterThePayment()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var paidOn = new DateTime(2026, 10, 18);
            var next = paidOn.AddDays(8);
            var end = new DateTime(2027, 4, 18);
            orchestrator.SavePaymentPlan(card.Id, checking.Id, 180m, RecurrenceFrequency.BiWeekly, next, end);

            orchestrator.AddManual(card.Id, checking.Id, 180m, paidOn, "Card payment");

            var plan = orchestrator.GetPaymentPlan(card.Id);
            Assert.That(plan!.NextOccurrence.Date, Is.EqualTo(next));
            Assert.That(plan.LastOccurrence, Is.Null);
            var planned = transactions.GetAllFutureTransferTransactions()
                .Single(item => item.Origin == ExpectedOrigin.RecurringTransfer);
            Assert.That(planned.Date, Is.EqualTo(next));
            Assert.That(orchestrator.GetBills(checking.Id, paidOn).Select(row => row.DueDate), Is.EquivalentTo(new[] { paidOn, next }));
            Assert.That(orchestrator.GetBills(card.Id, paidOn).Select(row => row.DueDate), Is.EquivalentTo(new[] { paidOn, next }));
        }

        [Test]
        public void AddManual_AdvancesPaymentPlanWhenNextDateIsHalfAnIntervalAfterThePayment()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var paidOn = new DateTime(2026, 10, 18);
            var next = paidOn.AddDays(7);
            var end = new DateTime(2027, 4, 18);
            orchestrator.SavePaymentPlan(card.Id, checking.Id, 180m, RecurrenceFrequency.BiWeekly, next, end);

            orchestrator.AddManual(card.Id, checking.Id, 180m, paidOn, "Card payment");

            Assert.That(orchestrator.GetPaymentPlan(card.Id)!.NextOccurrence.Date, Is.EqualTo(next.AddDays(14)));
        }

        [Test]
        public void AddManual_StopsPaymentPlanWhenTheNextDatePassesTheEnd()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var next = new DateTime(2026, 10, 18);
            orchestrator.SavePaymentPlan(card.Id, checking.Id, 180m, RecurrenceFrequency.BiWeekly, next, next);

            orchestrator.AddManual(card.Id, checking.Id, 180m, next, "Card payment");

            var plan = orchestrator.GetPaymentPlan(card.Id);
            Assert.That(plan!.IsActive, Is.False);
            Assert.That(plan.NextOccurrence.Date, Is.EqualTo(next.AddDays(14)));
            Assert.That(
                transactions.GetAllFutureTransferTransactions().Any(item => item.Origin == ExpectedOrigin.RecurringTransfer),
                Is.False);
            Assert.That(orchestrator.GetBills(checking.Id, next).Select(row => row.DueDate), Is.EqualTo(new[] { next }));
            Assert.That(orchestrator.GetBills(card.Id, next).Select(row => row.DueDate), Is.EqualTo(new[] { next }));
        }

        [Test]
        public void SavePaymentPlan_ReplacesStatementDueWithPlanPayments()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var asOf = new DateTime(2026, 10, 5);
            var statement = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 9, 28),
                DueDate = new DateTime(2026, 10, 20),
                StatementBalance = 1000m,
                AmountDue = 220m
            };
            statements.Save(statement);
            transactions.AddFutureTransferTransaction(new FutureTransferTransaction
            {
                FromAccountId = checking.Id,
                ToAccountId = card.Id,
                Amount = statement.AmountDue,
                Date = statement.DueDate,
                Description = "Statement due",
                Origin = ExpectedOrigin.StatementPay,
                OriginId = statement.Id,
                StatementId = statement.Id,
                Status = ExpectedStatus.Scheduled
            });
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var next = new DateTime(2026, 10, 9);
            var end = new DateTime(2027, 4, 9);

            orchestrator.SavePaymentPlan(card.Id, checking.Id, 80m, RecurrenceFrequency.BiWeekly, next, end);

            Assert.That(
                transactions.GetAllFutureTransferTransactions().Any(item => item.Origin == ExpectedOrigin.StatementPay),
                Is.False);
            var cardBills = orchestrator.GetBills(card.Id, asOf);
            Assert.That(cardBills.Any(row => row.Kind == BillKinds.Statement), Is.False);
            Assert.That(cardBills.Single().Notes, Is.EqualTo("Card payment"));
            Assert.That(cardBills[0].Amount, Is.EqualTo(80m));
            Assert.That(cardBills[0].DueDate, Is.EqualTo(next));
            var checkingBills = orchestrator.GetBills(checking.Id, asOf);
            Assert.That(checkingBills.Single().Amount, Is.EqualTo(-80m));

            var projection = orchestrator.GetProjection(card.Id, asOf);
            Assert.That(projection.Rows, Is.Not.Empty);
            Assert.That(projection.Rows.Select(row => row.Description), Does.Not.Contain("Statement due"));
            Assert.That(projection.Rows.Select(row => row.Amount), Is.All.EqualTo(80m));

            statements.Save(new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 10, 28),
                DueDate = new DateTime(2026, 11, 20),
                StatementBalance = 900m,
                AmountDue = 200m
            });
            Assert.That(
                orchestrator.GetBills(card.Id, asOf).Any(row => row.Kind == BillKinds.Statement),
                Is.False);
        }

        [Test]
        public void GetBills_ExpiredPaymentPlanShowsStatementDue()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var asOf = new DateTime(2026, 10, 5);
            statements.Save(new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 9, 28),
                DueDate = new DateTime(2026, 10, 20),
                StatementBalance = 1000m,
                AmountDue = 220m
            });
            transactions.AddRecurringTransferRule(new RecurringTransferRule
            {
                FromAccountId = checking.Id,
                ToAccountId = card.Id,
                Description = "Card payment",
                Amount = 80m,
                Frequency = RecurrenceFrequency.BiWeekly,
                NextOccurrence = new DateTime(2026, 9, 25),
                EndDate = asOf.AddDays(-1),
                IsActive = true,
                IsPaymentPlan = true
            });

            var rows = new BillsOrchestrator(accounts, transactions, statements).GetBills(card.Id, asOf);

            Assert.That(rows.Single().Kind, Is.EqualTo(BillKinds.Statement));
            Assert.That(rows[0].Amount, Is.EqualTo(220m));
            Assert.That(rows[0].Status, Is.EqualTo(BillStatuses.Due));
        }

        [Test]
        public void GetProjection_StartsAtTodaysBalanceAndIncludesFutureBills()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var asOf = new DateTime(2026, 10, 5);
            statements.Save(new BankStatement
            {
                AccountId = checking.Id,
                StatementDate = new DateTime(2026, 9, 8),
                DueDate = new DateTime(2026, 9, 8),
                StatementBalance = 1000m
            });
            transactions.AddPostedTransaction(new PostedTransaction
            {
                AccountId = checking.Id,
                Date = new DateTime(2026, 9, 20),
                Amount = -100m,
                Description = "Groceries"
            });
            transactions.AddFutureSingleTransaction(new FutureSingleTransaction
            {
                AccountId = checking.Id,
                Date = asOf.AddDays(10),
                Amount = -50m,
                Description = "One time",
                Origin = ExpectedOrigin.Manual,
                Status = ExpectedStatus.Planned
            });
            var projection = new BillsOrchestrator(accounts, transactions, statements).GetProjection(checking.Id, asOf);

            Assert.That(projection.OpeningBalance, Is.EqualTo(900m));
            Assert.That(projection.Through, Is.EqualTo(asOf.AddMonths(1)));
            Assert.That(projection.Rows.Select(row => row.Description), Is.EqualTo(new[] { "One time" }));
            Assert.That(projection.Rows[0].Amount, Is.EqualTo(-50m));
            Assert.That(projection.Rows[0].Balance, Is.EqualTo(850m));
        }

        [Test]
        public void GetProjection_ExpandsRepeatingBillsThroughTheNextMonth()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var asOf = new DateTime(2026, 10, 5);
            checking.PostedBalance = 500m;
            accounts.UpsertAccount(checking);
            transactions.AddRecurringSingleRule(new RecurringSingleTransactionRule
            {
                AccountId = checking.Id,
                Description = "Payday bill",
                Amount = -40m,
                Frequency = RecurrenceFrequency.BiWeekly,
                NextOccurrence = asOf.AddDays(3),
                IsActive = true
            });

            var projection = new BillsOrchestrator(accounts, transactions, statements).GetProjection(checking.Id, asOf);

            Assert.That(projection.Rows.Select(row => row.Date), Is.EqualTo(new[]
            {
                new DateTime(2026, 10, 8),
                new DateTime(2026, 10, 22),
                new DateTime(2026, 11, 5)
            }));
            Assert.That(projection.Rows.Select(row => row.Balance), Is.EqualTo(new[] { 460m, 420m, 380m }));
        }

        [Test]
        public void GetProjection_ShowsAnEditedPaymentPlanAmountOnce()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var asOf = new DateTime(2026, 12, 1);
            checking.PostedBalance = 5000m;
            accounts.UpsertAccount(checking);
            var next = new DateTime(2026, 12, 11);
            var rule = new RecurringTransferRule
            {
                FromAccountId = checking.Id,
                ToAccountId = card.Id,
                Description = "Credit: Wells Fargo (Tim) payment",
                Amount = 0.01m,
                Frequency = RecurrenceFrequency.Weekly,
                NextOccurrence = next,
                EndDate = new DateTime(2026, 12, 25),
                IsActive = true,
                IsPaymentPlan = true
            };
            transactions.AddRecurringTransferRule(rule);
            transactions.AddFutureTransferTransaction(new FutureTransferTransaction
            {
                FromAccountId = checking.Id,
                ToAccountId = card.Id,
                Amount = 2000m,
                Date = next,
                Description = "Credit: Wells Fargo (Tim) payment",
                Origin = ExpectedOrigin.RecurringTransfer,
                OriginId = rule.Id,
                Status = ExpectedStatus.Scheduled
            });

            var projection = new BillsOrchestrator(accounts, transactions, statements).GetProjection(checking.Id, asOf);
            var payments = projection.Rows.Where(row => row.Description == "Credit: Wells Fargo (Tim) payment").ToList();

            Assert.That(payments.Select(row => row.Date), Is.EqualTo(new[]
            {
                next,
                next.AddDays(7),
                next.AddDays(14)
            }));
            Assert.That(payments.Select(row => row.Amount), Is.EqualTo(new[] { -2000m, -0.01m, -0.01m }));
        }

        [Test]
        public void GetProjection_ListsCreditsBeforeDebitsOnTheSameDay()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var asOf = new DateTime(2026, 10, 5);
            var day = new DateTime(2026, 10, 12);
            checking.PostedBalance = 1000m;
            accounts.UpsertAccount(checking);
            transactions.AddFutureSingleTransaction(Bill(checking.Id, day, -80m, "Large debit"));
            transactions.AddFutureSingleTransaction(Bill(checking.Id, day, 200m, "Deposit"));
            transactions.AddFutureSingleTransaction(Bill(checking.Id, day, -50m, "Small debit"));

            var projection = new BillsOrchestrator(accounts, transactions, statements).GetProjection(checking.Id, asOf);

            Assert.That(projection.Rows.Select(row => row.Description), Is.EqualTo(new[]
            {
                "Deposit",
                "Small debit",
                "Large debit"
            }));
            Assert.That(projection.Rows.Select(row => row.Balance), Is.EqualTo(new[] { 1200m, 1150m, 1070m }));
        }

        private static FutureSingleTransaction Bill(Guid accountId, DateTime date, decimal amount, string description) =>
            new()
            {
                AccountId = accountId,
                Date = date,
                Amount = amount,
                Description = description,
                Origin = ExpectedOrigin.Manual,
                Status = ExpectedStatus.Planned
            };

        [Test]
        public void GetProjection_IncludesUnpaidStatementDueAndSkipsItAfterPay()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var asOf = new DateTime(2026, 10, 5);
            var statement = new CreditCardStatement
            {
                AccountId = card.Id,
                StatementDate = new DateTime(2026, 9, 28),
                DueDate = new DateTime(2026, 10, 20),
                StatementBalance = -1000m,
                AmountDue = 200m
            };
            statements.Save(statement);
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);

            var beforePay = orchestrator.GetProjection(card.Id, asOf);
            Assert.That(beforePay.OpeningBalance, Is.EqualTo(-1000m));
            Assert.That(beforePay.Rows.Single().Description, Is.EqualTo("Statement due"));
            Assert.That(beforePay.Rows[0].Amount, Is.EqualTo(200m));
            Assert.That(beforePay.Rows[0].Balance, Is.EqualTo(-800m));

            transactions.AddFutureTransferTransaction(new FutureTransferTransaction
            {
                FromAccountId = checking.Id,
                ToAccountId = card.Id,
                Amount = 200m,
                Date = statement.DueDate,
                Description = "Card payment",
                Origin = ExpectedOrigin.StatementPay,
                OriginId = statement.Id,
                StatementId = statement.Id,
                Status = ExpectedStatus.Scheduled
            });

            var afterPay = orchestrator.GetProjection(card.Id, asOf);
            Assert.That(afterPay.Rows.Select(row => row.Description), Is.EqualTo(new[] { "Card payment" }));
            Assert.That(afterPay.Rows[0].Amount, Is.EqualTo(200m));
            Assert.That(afterPay.Rows[0].Balance, Is.EqualTo(-800m));
        }

        [Test]
        public void Post_MovesPendingLoanTransferOntoStatementTransactions()
        {
            var accounts = new InMemoryAccountDataStore();
            var transactions = new InMemoryTransactionDataStore();
            var statements = new InMemoryAccountStatementDataStore();
            var checking = new BankAccount
            {
                Name = "WF Checking",
                Institution = "X",
                AccountNumber = "1",
                WebsiteUrl = "",
                PostedBalance = 5000m
            };
            var loan = new LoanAccount
            {
                Name = "GoodLeap",
                Institution = "X",
                AccountNumber = "2",
                WebsiteUrl = "",
                Principal = -10000m
            };
            accounts.UpsertAccount(checking);
            accounts.UpsertAccount(loan);
            var paidOn = new DateTime(2026, 11, 23);
            statements.Save(new BankStatement
            {
                AccountId = checking.Id,
                StatementDate = new DateTime(2026, 10, 31),
                StatementBalance = 5000m,
                BillCleared = true
            });
            statements.Save(new LoanStatement
            {
                AccountId = loan.Id,
                StatementDate = new DateTime(2026, 10, 31),
                DueDate = paidOn,
                StatementBalance = -10000m,
                AmountDue = 393.86m,
                BillCleared = true
            });
            transactions.AddFutureTransferTransaction(new FutureTransferTransaction
            {
                FromAccountId = checking.Id,
                ToAccountId = loan.Id,
                Amount = 393.86m,
                Date = paidOn,
                Description = "Loan: GoodLeap payment",
                Origin = ExpectedOrigin.Manual,
                Status = ExpectedStatus.Planned,
                Category = DefaultExpenseCategories.Payment,
                CategoryId = DefaultExpenseCategories.PaymentId
            });

            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var asOf = new DateTime(2026, 11, 30);
            var bill = orchestrator.GetBills(loan.Id, asOf).Single(row => row.Notes == "Loan: GoodLeap payment");
            Assert.That(bill.Status, Is.EqualTo(BillStatuses.Pending));
            Assert.That(bill.Amount, Is.EqualTo(393.86m));

            orchestrator.Post(bill);

            Assert.That(
                orchestrator.GetBills(loan.Id, asOf).Any(row => row.Notes == "Loan: GoodLeap payment"),
                Is.False);
            Assert.That(
                orchestrator.GetBills(checking.Id, asOf).Any(row => row.Notes == "Loan: GoodLeap payment"),
                Is.False);

            var loanViews = StatementTransactions(transactions, loan.Id);
            Assert.That(loanViews, Has.Count.EqualTo(1));
            Assert.That(loanViews[0].Date, Is.EqualTo(paidOn));
            Assert.That(loanViews[0].Description, Is.EqualTo("Loan: GoodLeap payment"));
            Assert.That(loanViews[0].Amount, Is.EqualTo(393.86m));
            Assert.That(loanViews[0].Category, Is.EqualTo(DefaultExpenseCategories.Payment));

            var checkingViews = StatementTransactions(transactions, checking.Id);
            Assert.That(checkingViews, Has.Count.EqualTo(1));
            Assert.That(checkingViews[0].Amount, Is.EqualTo(-393.86m));
            Assert.That(checkingViews[0].Description, Is.EqualTo("Loan: GoodLeap payment"));

            var loanSide = transactions.GetPostedTransferTransactions(loan.Id).Single();
            var checkingSide = transactions.GetPostedTransferTransactions(checking.Id).Single();
            Assert.That(loanSide.RelatedPostedTransactionId, Is.EqualTo(checkingSide.Id));
            Assert.That(checkingSide.RelatedPostedTransactionId, Is.EqualTo(loanSide.Id));
            Assert.That(loanSide.ImportedStatus, Is.EqualTo(ImportedStatus.Matched));

            var savedLoan = accounts.GetAllAccounts().OfType<LoanAccount>().Single();
            var savedChecking = accounts.GetAllAccounts().OfType<BankAccount>().Single();
            Assert.That(savedLoan.Principal, Is.EqualTo(-9606.14m));
            Assert.That(savedChecking.PostedBalance, Is.EqualTo(4606.14m));
        }

        [Test]
        public void Post_AdvancesTheNextRecurringTransfer()
        {
            var (accounts, transactions, statements, checking, card) = SeedCheckingAndCard();
            var due = DateTime.Today.AddDays(-5);
            transactions.AddRecurringTransferRule(new RecurringTransferRule
            {
                FromAccountId = checking.Id,
                ToAccountId = card.Id,
                Description = "Card payment",
                Amount = 125m,
                Frequency = RecurrenceFrequency.Monthly,
                NextOccurrence = due,
                IsActive = true
            });
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            var bill = orchestrator.GetBills(card.Id, DateTime.Today).Single(row => row.Notes == "Card payment");

            orchestrator.Post(bill);

            Assert.That(
                orchestrator.GetBills(card.Id, DateTime.Today).Any(row => row.DueDate.Date == due.Date),
                Is.False);
            var rule = transactions.GetAllRecurringTransferRules().Single();
            Assert.That(rule.NextOccurrence.Date, Is.EqualTo(due.Date.AddMonths(1)));
            Assert.That(
                orchestrator.GetBills(card.Id, DateTime.Today).Single(row => row.Notes == "Card payment").DueDate.Date,
                Is.EqualTo(due.Date.AddMonths(1)));
            Assert.That(StatementTransactions(transactions, card.Id).Single().Amount, Is.EqualTo(125m));
        }

        [Test]
        public void Post_WritesASingleBillToThatAccount()
        {
            var (accounts, transactions, statements, checking, _) = SeedCheckingAndCard();
            var due = DateTime.Today.AddDays(-2);
            var orchestrator = new BillsOrchestrator(accounts, transactions, statements);
            orchestrator.AddEnteredBill(
                checking.Id, "Comcast", -80m, DefaultExpenseCategories.UtilityId, due,
                creditAccountId: null, creditCategoryId: null, frequency: null);
            var bill = orchestrator.GetBills(checking.Id, DateTime.Today).Single(row => row.Notes == "Comcast");

            orchestrator.Post(bill);

            Assert.That(orchestrator.GetBills(checking.Id, DateTime.Today).Any(row => row.Notes == "Comcast"), Is.False);
            var posted = StatementTransactions(transactions, checking.Id).Single();
            Assert.That(posted.Date, Is.EqualTo(due.Date));
            Assert.That(posted.Amount, Is.EqualTo(-80m));
            Assert.That(posted.Description, Is.EqualTo("Comcast"));
        }

        private static List<UnifiedTransactionView> StatementTransactions(ITransactionDataStore transactions, Guid accountId)
        {
            var txs = new TransactionOrchestrator(transactions).GetTransactionsForAccount(accountId);
            return UnifiedTransactionViewBuilder.Build(
                txs.Posted,
                txs.PostedTransfers,
                userFutureSingles: [],
                userFutureTransfers: [],
                accountId);
        }

        private static (InMemoryAccountDataStore accounts, InMemoryTransactionDataStore transactions, InMemoryAccountStatementDataStore statements, BankAccount checking, CreditAccount card) SeedCheckingAndCard()
        {
            var accounts = new InMemoryAccountDataStore();
            var transactions = new InMemoryTransactionDataStore();
            var statements = new InMemoryAccountStatementDataStore();
            var checking = new BankAccount
            {
                Name = "Checking",
                Institution = "X",
                AccountNumber = "1",
                WebsiteUrl = "",
                PostedBalance = 0
            };
            var card = new CreditAccount
            {
                Name = "Card",
                Institution = "X",
                AccountNumber = "2",
                WebsiteUrl = ""
            };
            accounts.UpsertAccount(checking);
            accounts.UpsertAccount(card);
            return (accounts, transactions, statements, checking, card);
        }
    }
}
