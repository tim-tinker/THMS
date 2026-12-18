using THMS.Domain.Finance.Transactions;
using THMS.Logic.Orchestrators.Finance;
using THMS.Logic.ViewModels.Finance;

namespace THMS.Logic.Finance.Forecast
{
    public static class ForecastCoverage
    {
        public static List<UnifiedTransactionView> ExceptCovered(
            IEnumerable<UnifiedTransactionView> forecast,
            IReadOnlyList<BaseTransaction> expected)
        {
            var rows = forecast.ToList();
            var coveredIds = new HashSet<Guid>();
            var matchedByAmount = new HashSet<BaseTransaction>();

            foreach (var row in rows)
            {
                var match = expected.FirstOrDefault(item => AmountDateAndAccountMatch(row, item));
                if (match is null)
                    continue;
                coveredIds.Add(row.Id);
                matchedByAmount.Add(match);
            }

            var uncovered = rows.Where(row => !coveredIds.Contains(row.Id)).ToList();
            foreach (var item in expected)
            {
                if (matchedByAmount.Contains(item) || RuleId(item) is not Guid ruleId)
                    continue;

                var occurrence = uncovered
                    .Where(row => !coveredIds.Contains(row.Id)
                        && row.ParentTransactionId == ruleId
                        && AccountsMatch(row, item))
                    .OrderBy(row => row.Date)
                    .ThenBy(row => row.Id)
                    .FirstOrDefault();
                if (occurrence is not null)
                    coveredIds.Add(occurrence.Id);
            }

            return rows.Where(row => !coveredIds.Contains(row.Id)).ToList();
        }

        private static bool AmountDateAndAccountMatch(UnifiedTransactionView row, BaseTransaction item) =>
            AccountsMatch(row, item)
            && Math.Abs(Math.Abs(item.Amount) - Math.Abs(row.Amount)) <= RecurringRulePattern.AmountTolerance
            && Math.Abs((item.Date.Date - row.Date.Date).TotalDays) <= BillsOrchestrator.MatchDayTolerance;

        private static bool AccountsMatch(UnifiedTransactionView row, BaseTransaction item) =>
            item switch
            {
                FutureSingleTransaction single => single.AccountId == row.AccountId,
                FutureTransferTransaction transfer =>
                    transfer.FromAccountId == row.AccountId || transfer.ToAccountId == row.AccountId,
                _ => false
            };

        private static Guid? RuleId(BaseTransaction item) =>
            item switch
            {
                FutureSingleTransaction { Origin: ExpectedOrigin.RecurringSingle, OriginId: Guid id } => id,
                FutureTransferTransaction { Origin: ExpectedOrigin.RecurringTransfer, OriginId: Guid id } => id,
                _ => null
            };
    }
}
