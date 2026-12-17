namespace THMS.Logic.Finance.Planning
{
    public static class StatementCadence
    {
        public static int Months(IEnumerable<DateTime> statementDates)
        {
            var ordered = statementDates
                .Select(date => date.Date)
                .Distinct()
                .OrderBy(date => date)
                .ToList();
            if (ordered.Count < 2)
                return 1;

            var gaps = new List<int>();
            for (var i = 1; i < ordered.Count; i++)
            {
                var days = (ordered[i] - ordered[i - 1]).Days;
                if (days > 0)
                    gaps.Add(days);
            }

            if (gaps.Count == 0)
                return 1;

            gaps.Sort();
            var median = gaps[gaps.Count / 2];
            if (median >= 300)
                return 12;

            var months = (int)Math.Round(median / 30.4375, MidpointRounding.AwayFromZero);
            return Math.Max(1, months);
        }
    }
}
