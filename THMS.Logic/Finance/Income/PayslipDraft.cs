using THMS.Domain.Finance.Income;

namespace THMS.Logic.Finance.Income
{
    /// <summary>
    /// Suggested values for a payslip that has not been entered.
    /// The pay date continues the interval between the two most recent pay dates.
    /// Current amounts are copied from the latest payslip. Year-to-date amounts are the
    /// previous payslip from this calendar year plus this paycheck, so a year-to-date total
    /// corrected for paychecks that were not entered carries forward.
    /// </summary>
    public static class PayslipDraft
    {
        public static Payslip Create(IEnumerable<Payslip> history, Guid personId, string employer, DateTime today)
        {
            ArgumentNullException.ThrowIfNull(history);
            var job = ForJob(history, personId, employer);
            var latest = job.Count == 0 ? null : job[^1];
            var draft = new Payslip
            {
                PayDate = NextPayDate(job.Select(slip => slip.PayDate), today),
                Employer = employer.Trim(),
                PersonId = personId
            };
            if (latest is not null)
                CopyCurrent(draft, latest);
            AddYearToDate(draft, PreviousThisYear(job, draft.PayDate));
            return draft;
        }

        public static DateTime NextPayDate(IEnumerable<DateTime> payDates, DateTime today)
        {
            ArgumentNullException.ThrowIfNull(payDates);
            var ordered = payDates.Select(date => date.Date).Distinct().OrderBy(date => date).ToList();
            if (ordered.Count < 2)
                return today.Date;
            return Advance(ordered[^2], ordered[^1]);
        }

        public static Payslip? PreviousThisYear(
            IEnumerable<Payslip> history,
            Guid personId,
            string employer,
            DateTime payDate)
        {
            ArgumentNullException.ThrowIfNull(history);
            return PreviousThisYear(ForJob(history, personId, employer), payDate);
        }

        private static DateTime Advance(DateTime previous, DateTime latest)
        {
            var days = (latest - previous).Days;
            if (days >= 12 && days <= 17)
                return latest.AddDays(14);
            if (days >= 26 && days <= 35)
                return MonthAfter(previous, latest);
            if (days > 0)
                return latest.AddDays(days);
            return latest;
        }

        private static DateTime MonthAfter(DateTime previous, DateTime latest)
        {
            var next = latest.AddMonths(1);
            if (!IsLastDay(previous) || !IsLastDay(latest))
                return next;
            return new DateTime(next.Year, next.Month, DateTime.DaysInMonth(next.Year, next.Month));
        }

        private static bool IsLastDay(DateTime date) =>
            date.Day == DateTime.DaysInMonth(date.Year, date.Month);

        private static List<Payslip> ForJob(IEnumerable<Payslip> history, Guid personId, string employer)
        {
            if (personId == Guid.Empty)
                return [];
            var name = employer.Trim();
            return history
                .Where(slip => slip.PersonId == personId && SameEmployer(slip.Employer, name))
                .OrderBy(slip => slip.PayDate.Date)
                .ThenBy(slip => slip.CreatedOn)
                .ThenBy(slip => slip.Id)
                .ToList();
        }

        private static Payslip? PreviousThisYear(IReadOnlyList<Payslip> job, DateTime payDate) =>
            job.Where(slip => slip.PayDate.Year == payDate.Year && slip.PayDate.Date <= payDate.Date)
                .LastOrDefault();

        private static void CopyCurrent(Payslip target, Payslip source)
        {
            target.Gross = source.Gross;
            target.Traditional401k = source.Traditional401k;
            target.Roth401k = source.Roth401k;
            target.SocialSecurityTax = source.SocialSecurityTax;
            target.MedicareTax = source.MedicareTax;
            target.FederalIncomeTax = source.FederalIncomeTax;
            target.GroupTermLifeTaxable = source.GroupTermLifeTaxable;
            target.Hsa = source.Hsa;
        }

        private static void AddYearToDate(Payslip target, Payslip? previous)
        {
            target.GrossYearToDate = (previous?.GrossYearToDate ?? 0) + target.Gross;
            target.Traditional401kYearToDate = (previous?.Traditional401kYearToDate ?? 0) + target.Traditional401k;
            target.Roth401kYearToDate = (previous?.Roth401kYearToDate ?? 0) + target.Roth401k;
            target.SocialSecurityTaxYearToDate = (previous?.SocialSecurityTaxYearToDate ?? 0) + target.SocialSecurityTax;
            target.MedicareTaxYearToDate = (previous?.MedicareTaxYearToDate ?? 0) + target.MedicareTax;
            target.FederalIncomeTaxYearToDate = (previous?.FederalIncomeTaxYearToDate ?? 0) + target.FederalIncomeTax;
            target.GroupTermLifeTaxableYearToDate = (previous?.GroupTermLifeTaxableYearToDate ?? 0) + target.GroupTermLifeTaxable;
            target.HsaYearToDate = (previous?.HsaYearToDate ?? 0) + target.Hsa;
        }

        private static bool SameEmployer(string left, string right) =>
            string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
