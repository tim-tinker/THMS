using THMS.Domain.Finance.Transactions;
using THMS.Logic.Finance.Budget;

namespace THMS.Logic.ViewModels.Finance
{
    public class FinanceDashboardSnapshot
    {
        public decimal BankBalance { get; init; }
        public decimal CreditOwed { get; init; }
        public decimal LoanPrincipal { get; init; }
        public decimal InvestmentCash { get; init; }
        public decimal NetLiquid { get; init; }
        public decimal NetPosition { get; init; }

        public List<FinanceDashboardAccountLine> BankAccounts { get; init; } = [];
        public List<FinanceDashboardAccountLine> CreditAccounts { get; init; } = [];
        public List<FinanceDashboardAccountLine> LoanAccounts { get; init; } = [];
        public List<FinanceDashboardAccountLine> InvestmentAccounts { get; init; } = [];

        public List<FinanceDashboardBudgetRow> Budgets { get; init; } = [];
        public List<FinanceDashboardPaymentRow> UpcomingPayments { get; init; } = [];
        public List<string> Alerts { get; init; } = [];
        public List<FinanceDashboardCategorySlice> CategorySlices { get; init; } = [];
        public List<FinanceDashboardMonthlyPoint> MonthlyTrend { get; init; } = [];
        public List<FinanceDashboardActivityRow> Activity { get; init; } = [];
        public BudgetBalanceResult Balance { get; init; } = new();
        public SpendingPlanResult Plan { get; init; } = new();
        public List<UnifiedTransactionView> RecentPosted { get; init; } = [];
        public List<UnifiedTransactionView> UpcomingForecast { get; init; } = [];
        public int UncategorizedCount { get; init; }
    }

    public class FinanceDashboardAccountLine
    {
        public Guid AccountId { get; init; }
        public string Name { get; init; } = "";
        public decimal Balance { get; init; }
    }

    public class FinanceDashboardBudgetRow
    {
        public Guid RuleId { get; init; }
        public string BudgetName { get; init; } = "";
        public decimal Remaining { get; init; }
        public DateTime PeriodStart { get; init; }
        public DateTime PeriodEnd { get; init; }
        public decimal Recommended { get; init; }
        public string Status { get; init; } = "";
        public CategoryRole Role { get; init; }
    }

    public class FinanceDashboardPaymentRow
    {
        public DateTime Date { get; init; }
        public string AccountName { get; init; } = "";
        public string Description { get; init; } = "";
        public decimal? Amount { get; init; }
    }

    public class FinanceDashboardCategorySlice
    {
        public Guid CategoryId { get; init; }
        public string Name { get; init; } = "";
        public decimal Amount { get; init; }
        public bool IsOther { get; init; }
        public List<FinanceDashboardCategorySlice> Folded { get; init; } = [];
    }

    public class FinanceDashboardActivityRow
    {
        public DateTime Month { get; init; }
        public DateTime Date { get; init; }
        public string Description { get; init; } = "";
        public string Account { get; init; } = "";
        public Guid CategoryId { get; init; }
        public string Category { get; init; } = "";
        public string Role { get; init; } = "";
        public decimal Amount { get; init; }
        public string Effect { get; init; } = "";
        public decimal Spending { get; init; }
        public decimal Income { get; init; }
        public decimal SetAside { get; init; }
    }

    public class FinanceDashboardMonthlyPoint
    {
        public DateTime Month { get; init; }
        public string Label { get; init; } = "";
        public decimal Spending { get; init; }
        public decimal Income { get; init; }
    }
}
