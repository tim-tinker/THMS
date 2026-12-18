namespace THMS.Logic.HealthCare
{
    public readonly record struct CareRequestSlice(Guid ActivityId, decimal Ready);

    /// <summary>
    /// Splits one requested total across activities. The first activity is filled
    /// before any later one, and a later activity can take a partial amount.
    /// </summary>
    public static class CareRequestSplit
    {
        public static decimal Ceiling(IReadOnlyList<CareRequestSlice> activities, decimal openedReady)
        {
            var sum = activities.Sum(activity => Positive(activity.Ready));
            return Math.Max(0.01m, Math.Max(Positive(openedReady), sum));
        }

        public static IReadOnlyList<(Guid ActivityId, decimal Amount)> Apply(
            IReadOnlyList<CareRequestSlice> activities,
            decimal total)
        {
            var left = Positive(total);
            var shares = new List<(Guid ActivityId, decimal Amount)>();
            foreach (var activity in activities)
            {
                if (left <= 0)
                    break;
                var ready = Positive(activity.Ready);
                if (ready <= 0 || activity.ActivityId == Guid.Empty)
                    continue;
                var take = Math.Min(ready, left);
                shares.Add((activity.ActivityId, take));
                left -= take;
            }

            return shares;
        }

        private static decimal Positive(decimal amount)
        {
            var cents = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
            return cents > 0 ? cents : 0;
        }
    }
}
