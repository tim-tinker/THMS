using THMS.Domain.Finance.Planning;

namespace THMS.Logic.Finance.Planning
{
    public static class PayCalendar
    {
        public static int PeriodsPerYear(PayFrequency frequency) =>
            Retirement401kCalculator.PeriodsPerYear(frequency);

        public static PayFrequency Infer(IEnumerable<DateTime> payDates, PayFrequency fallback)
        {
            ArgumentNullException.ThrowIfNull(payDates);
            var ordered = payDates.Select(date => date.Date).Distinct().OrderBy(date => date).ToList();
            if (ordered.Count < 2)
                return fallback;

            var gaps = new List<int>(ordered.Count - 1);
            for (var i = 1; i < ordered.Count; i++)
                gaps.Add((ordered[i] - ordered[i - 1]).Days);
            gaps.Sort();
            var median = gaps[gaps.Count / 2];
            if (median <= 9)
                return PayFrequency.Weekly;
            if (median <= 18)
                return PayFrequency.Biweekly;
            if (median <= 20)
                return PayFrequency.Semimonthly;
            if (median <= 35)
                return PayFrequency.Monthly;
            return fallback;
        }

        /// <summary>Pay dates after <paramref name="payDate"/> that still fall in that calendar year.</summary>
        public static int RemainingPeriods(DateTime payDate, PayFrequency frequency)
        {
            var start = payDate.Date;
            var remaining = 0;
            for (var step = 1; step <= 54; step++)
            {
                if (PayDateAfter(start, frequency, step).Year != start.Year)
                    break;
                remaining++;
            }

            return remaining;
        }

        private static DateTime PayDateAfter(DateTime start, PayFrequency frequency, int step) => frequency switch
        {
            PayFrequency.Weekly => start.AddDays(7 * step),
            PayFrequency.Biweekly => start.AddDays(14 * step),
            PayFrequency.Monthly => MonthLater(start, step),
            PayFrequency.Semimonthly => SemimonthlyAfter(start, step),
            _ => start.AddDays(14 * step)
        };

        private static DateTime MonthLater(DateTime start, int months)
        {
            var shifted = start.AddMonths(months);
            var day = Math.Min(start.Day, DateTime.DaysInMonth(shifted.Year, shifted.Month));
            return new DateTime(shifted.Year, shifted.Month, day);
        }

        private static DateTime SemimonthlyAfter(DateTime start, int step)
        {
            var date = start.Date;
            for (var i = 0; i < step; i++)
                date = NextSemimonthly(date);
            return date;
        }

        private static DateTime NextSemimonthly(DateTime date)
        {
            if (date.Day < 15)
                return new DateTime(date.Year, date.Month, 15);

            var last = DateTime.DaysInMonth(date.Year, date.Month);
            if (date.Day < last)
                return new DateTime(date.Year, date.Month, last);

            var nextMonth = date.AddMonths(1);
            return new DateTime(nextMonth.Year, nextMonth.Month, 15);
        }
    }
}
