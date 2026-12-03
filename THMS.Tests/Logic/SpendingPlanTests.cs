using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Finance.Transactions;
using THMS.Logic.Finance.Aggregation;
using THMS.Logic.Finance.Budget;

namespace THMS.Tests.Logic
{
    [TestFixture]
    public class SpendingPlanTests
    {
        private static readonly DateTime AsOf = new(2026, 11, 30);

        [Test]
        public void Compute_SignsIncomePositiveAndExpensesNegative_AndSortsByValue()
        {
            var income = Category("Paycheck", CategoryRole.Income);
            var retirement = Category("Retirement Income", CategoryRole.Income, income.Id);
            var food = Category("Food");
            var financial = Category("Financial");
            var tax = Category("Federal Tax", parentId: financial.Id);
            var loan = Category("Loan");
            var loanPayment = Category("Loan Payment", parentId: loan.Id);
            var invest = Category("Investment Contribution", CategoryRole.Investment);
            var hsa = Category("Tim's HSA", parentId: invest.Id);
            var transfer = Category("Transfer", CategoryRole.Transfer);
            var categories = new List<ExpenseCategory> { income, retirement, food, financial, tax, loan, loanPayment, invest, hsa, transfer };

            var paycheck = Rule("Paycheck", BudgetFrequency.Biweekly, 260m, income.Id);
            var annuity = Rule("Retirement Income", BudgetFrequency.Monthly, 100m, retirement.Id);
            var groceries = Rule("Food", BudgetFrequency.Monthly, 80m, food.Id);
            var federal = Rule("Federal Tax", BudgetFrequency.Monthly, 40m, tax.Id);
            var payment = Rule("Loan Payment", BudgetFrequency.Monthly, 50m, loanPayment.Id);
            var aside = Rule("Tim's HSA", BudgetFrequency.Monthly, 20m, hsa.Id);
            var move = Rule("Savings", BudgetFrequency.Monthly, 1000m, transfer.Id);
            var mixed = Rule("Mixed", BudgetFrequency.Monthly, 999m, food.Id, income.Id);

            var result = SpendingPlan.Compute(
                AsOf,
                [paycheck, annuity, groceries, federal, payment, aside, move, mixed],
                Periods(paycheck, annuity, groceries, federal, payment, aside, move, mixed),
                categories,
                [],
                [],
                []);

            Assert.That(result.Categories.Select(row => row.Name), Is.EqualTo(new[]
            {
                SpendingPlan.PlannedIncomeName,
                SpendingPlan.SetAsideName,
                "Federal Tax",
                SpendingPlan.LoanPaymentsName,
                SpendingPlan.LivingExpensesName
            }));
            Assert.That(result.Categories[0].Amount, Is.EqualTo(100m + (260m * 26m / 12m)));
            Assert.That(result.Categories.Single(row => row.Name == SpendingPlan.SetAsideName).Amount, Is.EqualTo(-20m));
            Assert.That(result.Categories.Single(row => row.Name == "Federal Tax").Amount, Is.EqualTo(-40m));
            var loanRow = result.Categories.Single(row => row.Name == SpendingPlan.LoanPaymentsName);
            Assert.That(loanRow.Amount, Is.EqualTo(-50m));
            Assert.That(loanRow.Items.Select(item => item.Name), Is.EqualTo(new[] { "Loan Payment" }));
            Assert.That(result.Categories.Single(row => row.Name == SpendingPlan.LivingExpensesName).Amount, Is.EqualTo(-80m));
            Assert.That(result.Categories.Any(row => row.Name == "Left"), Is.False);
            Assert.That(result.Left, Is.EqualTo(result.Categories.Sum(row => row.Amount)));

            var planned = result.Categories[0];
            Assert.That(planned.Items.Select(item => item.Name), Is.EqualTo(new[] { "Paycheck", "Retirement Income" }));
            Assert.That(planned.Items.Sum(item => item.Amount), Is.EqualTo(planned.Amount));
        }

        [Test]
        public void Compute_UsesTheLargerOfTheCardPlanAndTheStatementMinimum()
        {
            var amex = new CreditAccount { Name = "AMEX" };
            var bestBuy = new CreditAccount { Name = "Best Buy" };
            var loan = new LoanAccount { Name = "Auto" };
            var ended = new CreditAccount { Name = "Closed" };
            var asOf = AsOf;
            var plans = new List<RecurringTransferRule>
            {
                Plan(amex.Id, 0.01m, RecurrenceFrequency.BiWeekly),
                Plan(bestBuy.Id, 255.55m, RecurrenceFrequency.BiWeekly),
                Plan(bestBuy.Id, 10m, RecurrenceFrequency.Monthly),
                Plan(loan.Id, 500m, RecurrenceFrequency.Monthly),
                Plan(ended.Id, 80m, RecurrenceFrequency.Monthly, asOf.AddDays(-1)),
                new RecurringTransferRule
                {
                    ToAccountId = amex.Id,
                    Amount = 400m,
                    Frequency = RecurrenceFrequency.Monthly,
                    IsPaymentPlan = false,
                    IsActive = true
                }
            };
            var statements = new List<AccountStatement>
            {
                Statement(amex.Id, new DateTime(2026, 10, 1), 50m),
                Statement(amex.Id, new DateTime(2026, 11, 8), 925.65m),
                Statement(bestBuy.Id, new DateTime(2026, 11, 16), 54m)
            };

            var result = SpendingPlan.Compute(
                asOf,
                [],
                new Dictionary<Guid, ExpenseBudgetHistory?>(),
                [],
                [amex, bestBuy, loan, ended],
                plans,
                statements);

            var cards = result.Categories.Single();
            Assert.That(cards.Name, Is.EqualTo(SpendingPlan.CreditCardsName));
            Assert.That(cards.Items.Select(item => item.Name), Is.EqualTo(new[] { "AMEX", "Best Buy" }));
            Assert.That(cards.Items[0].Amount, Is.EqualTo(-925.65m));
            Assert.That(cards.Items[0].Basis, Does.StartWith("Minimum"));
            var bestBuyMonthly = 255.55m * 26m / 12m;
            Assert.That(cards.Items[1].Amount, Is.EqualTo(-bestBuyMonthly));
            Assert.That(cards.Items[1].Basis, Does.Contain("minimum"));
            Assert.That(cards.Amount, Is.EqualTo(cards.Items.Sum(item => item.Amount)));
            Assert.That(result.Left, Is.EqualTo(cards.Amount));
        }

        [Test]
        public void Compute_ListsLoanAndMortgagePaymentsUnderTheLoanBudget()
        {
            var loanCategory = Category("Loan");
            var paymentCategory = Category("Loan Payment", parentId: loanCategory.Id);
            var budget = Rule("Loan Payment", BudgetFrequency.Monthly, 4982.77m, paymentCategory.Id);
            var mortgage = new MortgageAccount { Name = "Mortgage: RoundPoint" };
            var amex = new LoanAccount { Name = "Loan: AMEX" };
            var card = new CreditAccount { Name = "AMEX" };
            var ended = new LoanAccount { Name = "Loan: Paid Off" };

            var result = SpendingPlan.Compute(
                AsOf,
                [budget],
                Periods(budget),
                [loanCategory, paymentCategory],
                [mortgage, amex, card, ended],
                [
                    Plan(mortgage.Id, 3257.20m, RecurrenceFrequency.Monthly),
                    Plan(amex.Id, 953.86m, RecurrenceFrequency.Monthly),
                    Plan(card.Id, 200m, RecurrenceFrequency.BiWeekly),
                    Plan(ended.Id, 100m, RecurrenceFrequency.Monthly, AsOf.AddDays(-1))
                ],
                []);

            var loan = result.Categories.Single(row => row.Name == SpendingPlan.LoanPaymentsName);
            Assert.That(loan.Amount, Is.EqualTo(-(3257.20m + 953.86m)));
            Assert.That(loan.Amount, Is.EqualTo(loan.Items.Sum(item => item.Amount)));
            Assert.That(loan.Items.Select(item => item.Name), Is.EqualTo(new[] { "Mortgage: RoundPoint", "Loan: AMEX" }));
            Assert.That(loan.Items[0].Amount, Is.EqualTo(-3257.20m));
            Assert.That(loan.Items[1].Amount, Is.EqualTo(-953.86m));
            Assert.That(loan.Items[0].Basis, Is.EqualTo($"{3257.20m:C2} monthly"));
            Assert.That(loan.Items.Select(item => item.Name), Does.Not.Contain("AMEX"));
            Assert.That(result.Left, Is.EqualTo(result.Categories.Sum(row => row.Amount)));
        }

        [Test]
        public void Compute_RollsEveryDebtPlanUnderLoanPayments()
        {
            var loan = Category("Loan");
            var loanPayment = Category("Loan Payment", parentId: loan.Id);
            var solar = Category("Solar Payment", parentId: loanPayment.Id);
            var battery = Category("Battery Payment", parentId: loanPayment.Id);
            var car = Category("Car Payment", parentId: loanPayment.Id);
            var solarBudget = Rule("Solar Payment", BudgetFrequency.Monthly, 215.28m, solar.Id);
            var batteryBudget = Rule("Battery Payment", BudgetFrequency.Monthly, 393.86m, battery.Id);
            var carBudget = Rule("Car Payment", BudgetFrequency.Monthly, 729.65m, car.Id);
            var mortgage = new MortgageAccount { Name = "Mortgage: RoundPoint" };
            var kinecta = new LoanAccount { Name = "Loan: Kinecta" };
            var goodLeap = new LoanAccount { Name = "Loan: GoodLeap" };
            var ford = new LeaseAccount { Name = "Ford Credit" };
            var amex = new LoanAccount { Name = "Loan: AMEX" };

            var result = SpendingPlan.Compute(
                AsOf,
                [solarBudget, batteryBudget, carBudget],
                Periods(solarBudget, batteryBudget, carBudget),
                [loan, loanPayment, solar, battery, car],
                [mortgage, kinecta, goodLeap, ford, amex],
                [
                    Plan(mortgage.Id, 3257.20m, RecurrenceFrequency.Monthly),
                    Plan(kinecta.Id, 215.28m, RecurrenceFrequency.Monthly),
                    Plan(goodLeap.Id, 393.86m, RecurrenceFrequency.Monthly),
                    Plan(ford.Id, 729.65m, RecurrenceFrequency.Monthly),
                    Plan(amex.Id, 953.86m, RecurrenceFrequency.Monthly)
                ],
                []);

            var loanRow = result.Categories.Single(row => row.Name == SpendingPlan.LoanPaymentsName);
            Assert.That(result.Categories.Count(row => row.Name.Contains("Payment") || row.Name.Contains("Loan") || row.Name.Contains("Mortgage") || row.Name.Contains("Ford")), Is.EqualTo(1));
            Assert.That(loanRow.Items.Select(item => item.Name), Is.EqualTo(new[]
            {
                "Mortgage: RoundPoint",
                "Loan: AMEX",
                "Ford Credit",
                "Loan: GoodLeap",
                "Loan: Kinecta"
            }));
            Assert.That(loanRow.Amount, Is.EqualTo(-(3257.20m + 953.86m + 729.65m + 393.86m + 215.28m)));
            Assert.That(loanRow.Amount, Is.EqualTo(loanRow.Items.Sum(item => item.Amount)));
            Assert.That(result.Left, Is.EqualTo(result.Categories.Sum(row => row.Amount)));
        }

        [Test]
        public void Compose_PutsTheCardMinimumOnTheSnapshot()
        {
            var card = new CreditAccount { Name = "AMEX" };
            var snapshot = new FinanceDashboardComposer().Compose(
                AsOf,
                [card],
                [],
                [],
                [],
                new Dictionary<Guid, ExpenseBudgetHistory?>(),
                [],
                [],
                [],
                paymentPlans: [Plan(card.Id, 0.01m, RecurrenceFrequency.BiWeekly)],
                statements: [Statement(card.Id, AsOf, 925.65m)]);

            Assert.That(snapshot.Plan.Categories.Single().Amount, Is.EqualTo(-925.65m));
            Assert.That(snapshot.Plan.Left, Is.EqualTo(-925.65m));
        }

        private static ExpenseCategory Category(string name, CategoryRole? role = null, Guid? parentId = null) =>
            new()
            {
                Name = name,
                Role = role,
                ParentCategoryId = parentId,
                IsActive = true
            };

        private static ExpenseBudgetRule Rule(string name, BudgetFrequency frequency, decimal amount, params Guid[] categories) =>
            new()
            {
                BudgetName = name,
                BudgetFrequency = frequency,
                DefaultBudgetAmount = amount,
                IncludedCategoryIds = categories.ToList(),
                IsActive = true
            };

        private static Dictionary<Guid, ExpenseBudgetHistory?> Periods(params ExpenseBudgetRule[] rules)
        {
            var periods = new Dictionary<Guid, ExpenseBudgetHistory?>();
            foreach (var rule in rules)
            {
                periods[rule.Id] = new ExpenseBudgetHistory
                {
                    BudgetRuleId = rule.Id,
                    BudgetAmount = rule.DefaultBudgetAmount,
                    PeriodStart = AsOf,
                    PeriodEnd = AsOf.AddMonths(1)
                };
            }

            return periods;
        }

        private static RecurringTransferRule Plan(
            Guid accountId,
            decimal amount,
            RecurrenceFrequency frequency,
            DateTime? end = null) =>
            new()
            {
                ToAccountId = accountId,
                Amount = amount,
                Frequency = frequency,
                IsPaymentPlan = true,
                IsActive = true,
                EndDate = end
            };

        private static CreditCardStatement Statement(Guid accountId, DateTime statementDate, decimal amountDue) =>
            new()
            {
                AccountId = accountId,
                StatementDate = statementDate,
                DueDate = statementDate.AddDays(25),
                AmountDue = amountDue
            };
    }
}
