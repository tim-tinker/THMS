using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Finance.Transactions;
using THMS.Logic.Finance.Categories;

namespace THMS.Logic.Finance.Budget
{
    public sealed class SpendingPlanResult
    {
        public List<SpendingPlanCategory> Categories { get; init; } = [];
        public decimal Left { get; init; }
    }

    public sealed class SpendingPlanCategory
    {
        public string Name { get; init; } = "";
        public decimal Amount { get; init; }
        public List<SpendingPlanItem> Items { get; init; } = [];
    }

    public sealed class SpendingPlanItem
    {
        public string Name { get; init; } = "";
        public decimal Amount { get; init; }
        public string Basis { get; init; } = "";
    }

    public static class SpendingPlan
    {
        public const string PlannedIncomeName = "Planned income";
        public const string LivingExpensesName = "Living expenses";
        public const string SetAsideName = "Set aside";
        public const string CreditCardsName = "Credit cards";
        public const string LoanPaymentsName = "Loan Payments";

        // Taxes, benefits, and loan payments stay visible as their own lines.
        // Other expense budgets roll into living expenses.
        private static readonly HashSet<string> SeparateExpenseRoots = new(StringComparer.OrdinalIgnoreCase)
        {
            "Financial",
            "Loan"
        };

        private const string LoanRootName = "Loan";

        public static SpendingPlanResult Compute(
            DateTime asOf,
            IReadOnlyList<ExpenseBudgetRule> rules,
            IReadOnlyDictionary<Guid, ExpenseBudgetHistory?> activePeriods,
            IReadOnlyList<ExpenseCategory> categories,
            IReadOnlyList<Account> accounts,
            IReadOnlyList<RecurringTransferRule> paymentPlans,
            IReadOnlyList<AccountStatement> statements)
        {
            var day = asOf.Date;
            var byId = categories.ToDictionary(category => category.Id);
            var roles = CategoryRoleResolver.Map(categories);
            var income = new List<SpendingPlanItem>();
            var living = new List<SpendingPlanItem>();
            var aside = new List<SpendingPlanItem>();
            var separate = new List<SpendingPlanCategory>();
            var loanBudgets = new List<SpendingPlanItem>();

            foreach (var rule in rules.Where(rule => rule.IsActive))
            {
                var expanded = ExpenseCategoryTree.ExpandWithDescendants(rule.IncludedCategoryIds, categories);
                var role = CategoryRoleResolver.UniformRole(expanded, roles);
                if (role is null || role == CategoryRole.Transfer)
                    continue;

                activePeriods.TryGetValue(rule.Id, out var period);
                var monthly = BudgetBalance.ToMonthly(BudgetBalance.BudgetAmount(rule, period), rule.BudgetFrequency);
                if (monthly == 0)
                    continue;

                var signed = role == CategoryRole.Income ? monthly : -monthly;
                var item = new SpendingPlanItem
                {
                    Name = ItemName(rule, byId),
                    Amount = signed,
                    Basis = $"{BudgetBalance.BudgetAmount(rule, period):C2} {FrequencyLabel(rule.BudgetFrequency)}"
                };

                switch (role)
                {
                    case CategoryRole.Income:
                        income.Add(item);
                        break;
                    case CategoryRole.Investment:
                        aside.Add(item);
                        break;
                    default:
                        if (IsLoanBudget(rule, byId))
                            loanBudgets.Add(item);
                        else if (StandsAlone(rule, byId))
                            separate.Add(Single(item));
                        else
                            living.Add(item);
                        break;
                }
            }

            separate.AddRange(LoanRows(loanBudgets, DebtPayments(day, accounts, paymentPlans)));

            var rows = new List<SpendingPlanCategory>();
            Add(rows, Group(PlannedIncomeName, income));
            Add(rows, Group(LivingExpensesName, living));
            Add(rows, Group(SetAsideName, aside));
            Add(rows, Group(CreditCardsName, CreditCards(day, accounts, paymentPlans, statements)));
            rows.AddRange(separate);
            rows = rows
                .OrderByDescending(row => row.Amount)
                .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            return new SpendingPlanResult
            {
                Categories = rows,
                Left = rows.Sum(row => row.Amount)
            };
        }

        private static List<SpendingPlanItem> CreditCards(
            DateTime asOf,
            IReadOnlyList<Account> accounts,
            IReadOnlyList<RecurringTransferRule> paymentPlans,
            IReadOnlyList<AccountStatement> statements)
        {
            var creditIds = accounts.OfType<CreditAccount>().Select(account => account.Id).ToHashSet();
            var names = accounts.ToDictionary(account => account.Id, account => account.Name ?? "");
            var minimums = statements
                .Where(statement => creditIds.Contains(statement.AccountId))
                .GroupBy(statement => statement.AccountId)
                .ToDictionary(
                    group => group.Key,
                    group => Math.Abs(group
                        .OrderByDescending(statement => statement.StatementDate)
                        .ThenByDescending(statement => statement.DueDate)
                        .First()
                        .AmountDue));

            var items = new List<SpendingPlanItem>();
            foreach (var group in paymentPlans
                         .Where(rule => IsCurrentCardPlan(rule, asOf, creditIds))
                         .GroupBy(rule => rule.ToAccountId))
            {
                var plan = group
                    .OrderByDescending(rule => BudgetBalance.ToMonthly(Math.Abs(rule.Amount), AsBudgetFrequency(rule.Frequency)))
                    .First();
                var planMonthly = BudgetBalance.ToMonthly(Math.Abs(plan.Amount), AsBudgetFrequency(plan.Frequency));
                minimums.TryGetValue(plan.ToAccountId, out var minimum);
                var chosen = Math.Max(planMonthly, minimum);
                if (chosen == 0)
                    continue;

                names.TryGetValue(plan.ToAccountId, out var name);
                items.Add(new SpendingPlanItem
                {
                    Name = string.IsNullOrWhiteSpace(name) ? "Credit card" : name,
                    Amount = -chosen,
                    Basis = CardBasis(plan, planMonthly, minimum)
                });
            }

            return items;
        }

        private static bool IsCurrentCardPlan(RecurringTransferRule rule, DateTime asOf, HashSet<Guid> creditIds) =>
            rule.IsPaymentPlan
            && rule.IsActive
            && creditIds.Contains(rule.ToAccountId)
            && (rule.EndDate is null || rule.EndDate.Value.Date >= asOf);

        private static string CardBasis(RecurringTransferRule plan, decimal planMonthly, decimal minimum)
        {
            var planText = $"{Math.Abs(plan.Amount):C2} {FrequencyLabel(plan.Frequency)}";
            if (minimum > planMonthly)
                return $"Minimum {minimum:C2} (plan {planText})";
            if (minimum > 0 && minimum < planMonthly)
                return $"{planText} (minimum {minimum:C2})";
            return planText;
        }

        private static bool StandsAlone(ExpenseBudgetRule rule, IReadOnlyDictionary<Guid, ExpenseCategory> byId)
        {
            var ids = rule.IncludedCategoryIds.Where(id => id != Guid.Empty).Distinct().ToList();
            if (ids.Count == 0)
                return false;

            foreach (var id in ids)
            {
                var root = Root(id, byId);
                if (root is null || !SeparateExpenseRoots.Contains(root.Name))
                    return false;
            }

            return true;
        }

        private static ExpenseCategory? Root(Guid id, IReadOnlyDictionary<Guid, ExpenseCategory> byId)
        {
            if (!byId.TryGetValue(id, out var current))
                return null;

            var seen = new HashSet<Guid>();
            while (current.ParentCategoryId is Guid parent
                   && seen.Add(current.Id)
                   && byId.TryGetValue(parent, out var next))
            {
                current = next;
            }

            return current;
        }

        private static string ItemName(ExpenseBudgetRule rule, IReadOnlyDictionary<Guid, ExpenseCategory> byId)
        {
            if (!string.IsNullOrWhiteSpace(rule.BudgetName))
                return rule.BudgetName;

            foreach (var id in rule.IncludedCategoryIds)
            {
                if (byId.TryGetValue(id, out var category) && !string.IsNullOrWhiteSpace(category.Name))
                    return category.Name;
            }

            return "Budget";
        }

        private static bool IsLoanBudget(ExpenseBudgetRule rule, IReadOnlyDictionary<Guid, ExpenseCategory> byId)
        {
            var ids = rule.IncludedCategoryIds.Where(id => id != Guid.Empty).Distinct().ToList();
            if (ids.Count == 0)
                return false;

            foreach (var id in ids)
            {
                var root = Root(id, byId);
                if (root is null || !string.Equals(root.Name, LoanRootName, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            return true;
        }

        private static List<SpendingPlanCategory> LoanRows(
            List<SpendingPlanItem> budgets,
            List<SpendingPlanItem> payments)
        {
            if (budgets.Count == 0)
                return [];

            // Loan budgets mark the group. The line is Loan Payments, and each current
            // loan, mortgage, and lease plan is a detail. The line equals those details.
            var items = payments.Count == 0
                ? budgets
                : payments;
            var sorted = items
                .OrderByDescending(item => Math.Abs(item.Amount))
                .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            return
            [
                new SpendingPlanCategory
                {
                    Name = LoanPaymentsName,
                    Amount = sorted.Sum(item => item.Amount),
                    Items = sorted
                }
            ];
        }

        private static List<SpendingPlanItem> DebtPayments(
            DateTime asOf,
            IReadOnlyList<Account> accounts,
            IReadOnlyList<RecurringTransferRule> paymentPlans)
        {
            var debtIds = accounts
                .Where(account => account is LoanAccount or MortgageAccount)
                .Select(account => account.Id)
                .ToHashSet();
            var names = accounts.ToDictionary(account => account.Id, account => account.Name ?? "");
            var items = new List<SpendingPlanItem>();
            foreach (var group in paymentPlans
                         .Where(rule => IsCurrentDebtPlan(rule, asOf, debtIds))
                         .GroupBy(rule => rule.ToAccountId))
            {
                var plan = group
                    .OrderByDescending(rule => BudgetBalance.ToMonthly(Math.Abs(rule.Amount), AsBudgetFrequency(rule.Frequency)))
                    .First();
                var monthly = BudgetBalance.ToMonthly(Math.Abs(plan.Amount), AsBudgetFrequency(plan.Frequency));
                if (monthly == 0)
                    continue;

                names.TryGetValue(plan.ToAccountId, out var name);
                items.Add(new SpendingPlanItem
                {
                    Name = string.IsNullOrWhiteSpace(name) ? "Loan payment" : name,
                    Amount = -monthly,
                    Basis = $"{Math.Abs(plan.Amount):C2} {FrequencyLabel(plan.Frequency)}"
                });
            }

            return items;
        }

        private static bool IsCurrentDebtPlan(RecurringTransferRule rule, DateTime asOf, HashSet<Guid> debtIds) =>
            rule.IsPaymentPlan
            && rule.IsActive
            && debtIds.Contains(rule.ToAccountId)
            && (rule.EndDate is null || rule.EndDate.Value.Date >= asOf);

        private static SpendingPlanCategory Single(SpendingPlanItem item) =>
            new()
            {
                Name = item.Name,
                Amount = item.Amount,
                Items = [item]
            };

        private static SpendingPlanCategory? Group(string name, List<SpendingPlanItem> items)
        {
            if (items.Count == 0)
                return null;

            var sorted = items
                .OrderByDescending(item => Math.Abs(item.Amount))
                .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            return new SpendingPlanCategory
            {
                Name = name,
                Amount = sorted.Sum(item => item.Amount),
                Items = sorted
            };
        }

        private static void Add(List<SpendingPlanCategory> rows, SpendingPlanCategory? row)
        {
            if (row is not null)
                rows.Add(row);
        }

        private static BudgetFrequency AsBudgetFrequency(RecurrenceFrequency frequency) => frequency switch
        {
            RecurrenceFrequency.Weekly => BudgetFrequency.Weekly,
            RecurrenceFrequency.BiWeekly => BudgetFrequency.Biweekly,
            RecurrenceFrequency.Quarterly => BudgetFrequency.Quarterly,
            RecurrenceFrequency.Yearly => BudgetFrequency.Annual,
            _ => BudgetFrequency.Monthly
        };

        private static string FrequencyLabel(BudgetFrequency frequency) => frequency switch
        {
            BudgetFrequency.Weekly => "weekly",
            BudgetFrequency.Biweekly => "biweekly",
            BudgetFrequency.Quarterly => "quarterly",
            BudgetFrequency.Annual => "annual",
            _ => "monthly"
        };

        private static string FrequencyLabel(RecurrenceFrequency frequency) => frequency switch
        {
            RecurrenceFrequency.Weekly => "weekly",
            RecurrenceFrequency.BiWeekly => "biweekly",
            RecurrenceFrequency.Quarterly => "quarterly",
            RecurrenceFrequency.Yearly => "yearly",
            _ => "monthly"
        };
    }
}
