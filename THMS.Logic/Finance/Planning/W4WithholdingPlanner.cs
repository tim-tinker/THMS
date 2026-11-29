using THMS.Domain.Finance.Income;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Household;

namespace THMS.Logic.Finance.Planning
{
    public sealed class W4WithholdingRequest
    {
        public int TaxYear { get; init; }
        public DateTime AsOf { get; init; }
        public FilingStatus FilingStatus { get; init; } = FilingStatus.MarriedFilingJointly;
        public decimal OtherIncome { get; init; }
        public decimal Adjustments { get; init; }
        public decimal ItemizedDeductions { get; init; }
        public decimal Credits { get; init; }
        public decimal AdditionalStandardDeduction { get; init; }
        public PayFrequency DefaultFrequency { get; init; } = PayFrequency.Biweekly;
        public IReadOnlyDictionary<string, PayFrequency>? FrequencyOverrides { get; init; }
        public IReadOnlyList<Payslip> Payslips { get; init; } = [];
        public IReadOnlyList<FormW2> Forms { get; init; } = [];
        public IReadOnlyList<HouseholdPerson> People { get; init; } = [];
        public IReadOnlyList<FormW4> FormsW4 { get; init; } = [];
    }

    /// <summary>
    /// Projects the household's federal income tax from both spouses' wages, compares it with
    /// withholding, and fills in Form W-4 lines that close the gap.
    /// </summary>
    public static class W4WithholdingPlanner
    {
        public static string JobKey(Guid personId, string employer) =>
            personId.ToString("N") + "|" + employer.Trim().ToLowerInvariant();

        public static decimal AdditionalStandardDeductionForAge(
            FederalTaxYear year,
            FilingStatus status,
            IEnumerable<HouseholdPerson> people)
        {
            ArgumentNullException.ThrowIfNull(year);
            ArgumentNullException.ThrowIfNull(people);
            var each = status is FilingStatus.Single or FilingStatus.HeadOfHousehold
                ? year.AdditionalAgedOrBlindUnmarried
                : year.AdditionalAgedOrBlind;
            var count = people.Count(person => person.BirthYear > 0 && year.Year - person.BirthYear >= 65);
            return each * count;
        }

        public static WithholdingPlan Calculate(W4WithholdingRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);
            var year = FederalTaxYear.For(request.TaxYear)
                ?? throw new InvalidOperationException(
                    $"{request.TaxYear} federal brackets are not in the calculator. 2025 and 2026 are available.");

            var jobs = BuildJobs(request);
            var standard = year.StandardDeduction(request.FilingStatus) + NonNegative(request.AdditionalStandardDeduction);
            var itemized = NonNegative(request.ItemizedDeductions);
            var itemizing = itemized > standard;
            var deduction = (itemizing ? itemized : standard) + NonNegative(request.Adjustments);
            var step4b = FederalIncomeTax.Money(Math.Max(
                0m,
                deduction - year.WithholdingStandardDeduction(request.FilingStatus)));
            var wages = jobs.Sum(job => job.ProjectedWages);
            var taxable = Math.Max(0m, wages + NonNegative(request.OtherIncome) - deduction);
            var tax = FederalIncomeTax.Tax(taxable, year.Brackets(request.FilingStatus));
            var credits = NonNegative(request.Credits);
            var afterCredits = Math.Max(0m, tax - credits);
            var ytd = jobs.Sum(job => job.YearToDateWithheld);

            var restAnchor = jobs
                .Where(job => job.RemainingPeriods > 0)
                .OrderByDescending(job => job.ProjectedWages)
                .ThenBy(job => job.PersonName, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            var fullAnchor = jobs
                .Where(job => job.ProjectedWages > 0m)
                .OrderByDescending(job => job.ProjectedWages)
                .ThenBy(job => job.PersonName, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            var rest = Adjust(jobs, restAnchor, year, request, step4b, afterCredits - ytd, fullYear: false);
            var full = Adjust(jobs, fullAnchor, year, request, step4b, afterCredits, fullYear: true);

            var unchanged = jobs.Sum(job => Future(job, job.OnFile, year, fullYear: false));
            var restFuture = jobs.Sum(job => Future(job, rest[job.Key], year, fullYear: false));
            var fullWithholding = jobs.Sum(job => Future(job, full[job.Key], year, fullYear: true));
            var withholdingNow = ytd + unchanged;
            var withholdingRest = ytd + restFuture;
            var incomplete = jobs.Any(job => job.ProjectedWages > 0m && !job.WithholdingKnown);

            var results = jobs.Select(job => ToResult(job, rest[job.Key], full[job.Key])).ToList();
            return new WithholdingPlan
            {
                TaxYear = request.TaxYear,
                ProjectedWages = FederalIncomeTax.Money(wages),
                DeductionUsed = FederalIncomeTax.Money(deduction),
                Itemizing = itemizing,
                TaxableIncome = FederalIncomeTax.Money(taxable),
                IncomeTax = tax,
                TaxAfterCredits = FederalIncomeTax.Money(afterCredits),
                YearToDateWithheld = FederalIncomeTax.Money(ytd),
                WithholdingIfUnchanged = FederalIncomeTax.Money(withholdingNow),
                BalanceIfUnchanged = FederalIncomeTax.Money(afterCredits - withholdingNow),
                WithholdingIfRestOfYear = FederalIncomeTax.Money(withholdingRest),
                BalanceIfRestOfYear = FederalIncomeTax.Money(afterCredits - withholdingRest),
                WithholdingIfFullYear = FederalIncomeTax.Money(fullWithholding),
                BalanceIfFullYear = FederalIncomeTax.Money(afterCredits - fullWithholding),
                CanReviseThisYear = restAnchor is not null,
                WithholdingIncomplete = incomplete,
                Explanation = Explain(request, year, itemizing, standard, jobs, afterCredits, ytd, withholdingNow, withholdingRest, fullWithholding, incomplete, restAnchor is not null),
                Jobs = results
            };
        }

        private static Dictionary<string, W4Election> Adjust(
            IReadOnlyList<JobDraft> jobs,
            JobDraft? anchor,
            FederalTaxYear year,
            W4WithholdingRequest request,
            decimal step4b,
            decimal targetFuture,
            bool fullYear)
        {
            var elections = new Dictionary<string, W4Election>(StringComparer.Ordinal);
            foreach (var job in jobs)
            {
                var structural = job == anchor
                    ? new W4Election
                    {
                        FilingStatus = request.FilingStatus,
                        Credits = NonNegative(request.Credits),
                        OtherIncome = NonNegative(request.OtherIncome),
                        Deductions = step4b
                    }
                    : new W4Election { FilingStatus = request.FilingStatus };
                elections[job.Key] = structural;
            }

            if (anchor is null)
                return elections;

            var target = Math.Max(0m, targetFuture);
            decimal previousGap = decimal.MaxValue;
            for (var pass = 0; pass < 4; pass++)
            {
                var total = jobs.Sum(job => Future(job, elections[job.Key], year, fullYear));
                var gap = FederalIncomeTax.Money(target - total);
                if (Math.Abs(gap) < 0.05m || Math.Abs(gap) >= Math.Abs(previousGap) - 0.001m && pass > 0)
                    break;
                previousGap = gap;

                var carrier = Carrier(jobs, elections, year, fullYear, gap > 0m);
                if (carrier is null)
                    break;
                var units = Units(carrier, fullYear);
                if (units <= 0)
                    break;

                var election = elections[carrier.Key];
                if (gap > 0m)
                {
                    var extra = FederalIncomeTax.Money(election.ExtraWithholding + gap / units);
                    if (extra == election.ExtraWithholding)
                        break;
                    elections[carrier.Key] = election with { ExtraWithholding = extra };
                    continue;
                }

                var current = Future(carrier, election, year, fullYear);
                if (current <= 0m)
                    break;
                var take = Math.Min(current, -gap);
                var perCheck = take / units;
                if (election.ExtraWithholding > 0m)
                {
                    var drop = Math.Min(election.ExtraWithholding, perCheck);
                    election = election with
                    {
                        ExtraWithholding = FederalIncomeTax.Money(election.ExtraWithholding - drop)
                    };
                    perCheck -= drop;
                }

                if (perCheck > 0m)
                {
                    var add = FederalIncomeTax.Money(perCheck * carrier.PeriodsPerYear);
                    if (add == 0m && election.ExtraWithholding == elections[carrier.Key].ExtraWithholding)
                        break;
                    election = election with { Credits = FederalIncomeTax.Money(election.Credits + add) };
                }

                if (election.Matches(elections[carrier.Key]))
                    break;
                elections[carrier.Key] = election;
            }

            return elections;
        }

        private static JobDraft? Carrier(
            IReadOnlyList<JobDraft> jobs,
            Dictionary<string, W4Election> elections,
            FederalTaxYear year,
            bool fullYear,
            bool needMore)
        {
            var candidates = jobs.Where(job => Units(job, fullYear) > 0).ToList();
            if (needMore)
            {
                return candidates
                    .OrderByDescending(job => job.ProjectedWages)
                    .FirstOrDefault();
            }

            return candidates
                .Select(job => (job, withheld: Future(job, elections[job.Key], year, fullYear)))
                .Where(item => item.withheld > 0m)
                .OrderByDescending(item => item.withheld)
                .Select(item => item.job)
                .FirstOrDefault();
        }

        private static int Units(JobDraft job, bool fullYear) =>
            fullYear ? (job.ProjectedWages > 0m ? job.PeriodsPerYear : 0) : job.RemainingPeriods;

        private static decimal Future(JobDraft job, W4Election election, FederalTaxYear year, bool fullYear)
        {
            var units = Units(job, fullYear);
            if (units <= 0)
                return 0m;
            var annual = fullYear ? job.ProjectedWages : job.PeriodWages * job.PeriodsPerYear;
            return FederalWithholding.PerPeriod(annual, job.PeriodsPerYear, year, election) * units;
        }

        private static WithholdingJobResult ToResult(JobDraft job, W4Election rest, W4Election full)
        {
            var restText = job.RemainingPeriods == 0
                ? "No checks left this year"
                : rest.DifferenceFrom(job.OnFile, job.HasOnFile);
            var fullText = job.ProjectedWages <= 0m
                ? "No wages to withhold on"
                : full.DifferenceFrom(job.OnFile, job.HasOnFile);
            return new WithholdingJobResult
            {
                Key = job.Key,
                PersonId = job.PersonId,
                PersonName = job.PersonName,
                Employer = job.Employer,
                Frequency = job.Frequency,
                LatestPayDate = job.LatestPayDate,
                RemainingPeriods = job.RemainingPeriods,
                PeriodsPerYear = job.PeriodsPerYear,
                ProjectedWages = FederalIncomeTax.Money(job.ProjectedWages),
                YearToDateWithheld = FederalIncomeTax.Money(job.YearToDateWithheld),
                WithholdingKnown = job.WithholdingKnown,
                WageDetail = job.WageDetail,
                HasOnFile = job.HasOnFile,
                OnFile = job.OnFile,
                RestOfYear = rest,
                FullYear = full,
                OnFileText = job.HasOnFile ? job.OnFile.Describe() : "No W-4 on file. Payroll withholds as Single until you submit one.",
                RestOfYearText = restText,
                FullYearText = fullText,
                ReviseThisYear = job.RemainingPeriods > 0 && job.PersonId != Guid.Empty && job.Employer.Length > 0,
                ReviseForFullYear = job.ProjectedWages > 0m && job.PersonId != Guid.Empty && job.Employer.Length > 0
            };
        }

        private static string Explain(
            W4WithholdingRequest request,
            FederalTaxYear year,
            bool itemizing,
            decimal standard,
            IReadOnlyList<JobDraft> jobs,
            decimal afterCredits,
            decimal ytd,
            decimal withholdingNow,
            decimal withholdingRest,
            decimal fullWithholding,
            bool incomplete,
            bool canRevise)
        {
            if (jobs.Count == 0)
                return $"No payslips or W-2s for {request.TaxYear}. Add them under Income, then open this calculator again.";

            var lines = new List<string>
            {
                $"{request.TaxYear} federal income tax is {afterCredits:c2} after credits, on wages of {jobs.Sum(job => job.ProjectedWages):c0}."
                + (itemizing
                    ? $" Itemized deductions of {request.ItemizedDeductions:c0} are used."
                    : $" The standard deduction used is {standard:c0}."),
                $"Paychecks have withheld {ytd:c2}. Leaving the W-4s as they are, withholding for the year is {withholdingNow:c2}: {Balance(afterCredits - withholdingNow)}"
            };
            if (canRevise)
            {
                lines.Add(
                    $"The File now column is for the checks still left in {request.TaxYear}. Withholding then lands at {withholdingRest:c2}: {Balance(afterCredits - withholdingRest)} File a new W-4 in January. The January column withholds {fullWithholding:c2} over a full year at this income ({Balance(afterCredits - fullWithholding)}), using {request.TaxYear} brackets.");
            }
            else
            {
                lines.Add(
                    $"No paychecks remain in {request.TaxYear}, so a new W-4 cannot change this year's balance. The January column withholds {fullWithholding:c2} over a full year at this income ({Balance(afterCredits - fullWithholding)}).");
            }

            if (incomplete)
            {
                var names = jobs.Where(job => job.ProjectedWages > 0m && !job.WithholdingKnown)
                    .Select(job => string.IsNullOrEmpty(job.Employer) ? job.PersonName : $"{job.PersonName}, {job.Employer}");
                lines.Add("Federal income tax withheld is missing for " + string.Join("; ", names) + ", so it is counted as zero.");
            }

            if (jobs.Any(job => job.ProjectedWages > 0m && !job.HasOnFile))
                lines.Add("A job with no W-4 on file is withheld as Single with the rest of the form blank.");

            var withholdingDeduction = year.WithholdingStandardDeduction(request.FilingStatus);
            var taxDeduction = year.StandardDeduction(request.FilingStatus);
            if (withholdingDeduction != taxDeduction)
                lines.Add($"{year.Year} payroll tables use a {withholdingDeduction:c0} standard deduction. The tax estimate uses {taxDeduction:c0}. Step 4(b) includes the difference.");

            lines.Add("Taxable wages are gross pay, minus traditional 401(k) and HSA, plus group-term life. The latest paycheck is repeated for the remaining checks. Adjustments for other income, deductions, and credits go on the highest-paying job that still has checks. Other income is taxed at ordinary rates, and credits are not treated as refundable.");
            foreach (var job in jobs)
                lines.Add(job.WageDetail);
            return string.Join(Environment.NewLine + Environment.NewLine, lines);
        }

        private static string Balance(decimal balance)
        {
            var amount = Math.Abs(FederalIncomeTax.Money(balance));
            if (amount < 1m)
                return "withholding matches the tax within a dollar.";
            return balance > 0m ? $"{amount:c2} due with the return." : $"{amount:c2} refund.";
        }

        private static List<JobDraft> BuildJobs(W4WithholdingRequest request)
        {
            var people = request.People ?? [];
            var names = people.ToDictionary(person => person.Id, person => person.Name.Trim());
            var personCount = people.Count;
            var slips = (request.Payslips ?? [])
                .Select(slip => (slip, person: Resolve(slip.PersonId, people, personCount), employer: slip.Employer.Trim()))
                .ToList();
            var forms = (request.Forms ?? [])
                .Select(form => (form, person: Resolve(form.PersonId, people, personCount), employer: form.Employer.Trim()))
                .ToList();
            var certificates = (request.FormsW4 ?? [])
                .Select(form => (form, person: form.PersonId, employer: form.Employer.Trim()))
                .ToList();

            var personIds = slips.Select(item => item.person)
                .Concat(forms.Select(item => item.person))
                .Distinct()
                .ToList();
            foreach (var personId in personIds)
            {
                var employers = slips.Where(item => item.person == personId).Select(item => item.employer)
                    .Concat(forms.Where(item => item.person == personId).Select(item => item.employer))
                    .Where(name => name.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (employers.Count != 1)
                    continue;
                var only = employers[0];
                for (var i = 0; i < slips.Count; i++)
                {
                    if (slips[i].person == personId && slips[i].employer.Length == 0)
                        slips[i] = (slips[i].slip, personId, only);
                }
                for (var i = 0; i < forms.Count; i++)
                {
                    if (forms[i].person == personId && forms[i].employer.Length == 0)
                        forms[i] = (forms[i].form, personId, only);
                }
            }

            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in slips.Where(item => item.slip.PayDate.Year == request.TaxYear))
                keys.Add(JobKey(item.person, item.employer));
            foreach (var item in forms.Where(item => item.form.TaxYear == request.TaxYear))
                keys.Add(JobKey(item.person, item.employer));

            var asOf = request.TaxYear < request.AsOf.Year
                ? new DateTime(request.TaxYear, 12, 31)
                : request.AsOf.Date;
            var jobs = new List<JobDraft>();
            foreach (var key in keys)
            {
                var separator = key.IndexOf('|');
                var personId = Guid.Parse(key[..separator]);
                var employer = DisplayEmployer(slips, forms, personId, key[(separator + 1)..]);
                var personSlips = slips
                    .Where(item => item.person == personId && Same(item.employer, employer) && item.slip.PayDate.Year == request.TaxYear)
                    .Select(item => item.slip)
                    .ToList();
                var personForms = forms
                    .Where(item => item.person == personId && Same(item.employer, employer) && item.form.TaxYear == request.TaxYear)
                    .Select(item => item.form)
                    .ToList();
                var latest = personSlips
                    .OrderByDescending(slip => slip.PayDate.Date)
                    .ThenByDescending(slip => slip.GrossYearToDate)
                    .ThenByDescending(slip => slip.ModifiedOn)
                    .FirstOrDefault();
                var frequency = FrequencyFor(request, key, personSlips);
                var periods = PayCalendar.PeriodsPerYear(frequency);
                var onFileForm = certificates
                    .Where(item => item.person == personId && Same(item.employer, employer) && item.form.EffectiveDate.Date <= asOf)
                    .Select(item => item.form)
                    .OrderByDescending(form => form.EffectiveDate)
                    .ThenByDescending(form => form.ModifiedOn)
                    .FirstOrDefault();

                decimal projected;
                decimal periodWages;
                int remaining;
                string detail;
                bool known;
                decimal withheld;
                DateTime? latestDate;
                if (latest is not null)
                {
                    periodWages = FitWages(latest.Gross, latest.Traditional401k, latest.Hsa, latest.GroupTermLifeTaxable);
                    var ytdWages = FitWages(
                        latest.GrossYearToDate,
                        latest.Traditional401kYearToDate,
                        latest.HsaYearToDate,
                        latest.GroupTermLifeTaxableYearToDate);
                    remaining = PayCalendar.RemainingPeriods(latest.PayDate, frequency);
                    projected = ytdWages + remaining * periodWages;
                    withheld = Math.Max(0m, latest.FederalIncomeTaxYearToDate);
                    known = true;
                    latestDate = latest.PayDate.Date;
                    var who = EmployerLabel(employer);
                    detail = remaining == 0
                        ? $"{NameOf(names, personId)} {who}: taxable wages through {latest.PayDate:d} are {ytdWages:c2}. No checks remain in {request.TaxYear}."
                        : $"{NameOf(names, personId)} {who}: taxable wages through {latest.PayDate:d} are {ytdWages:c2}, plus {remaining} {Retirement401kCalculator.PeriodName(frequency)} checks at {periodWages:c2}.";
                }
                else
                {
                    var form = personForms
                        .OrderByDescending(item => item.ModifiedOn)
                        .ThenByDescending(item => item.CreatedOn)
                        .First();
                    periodWages = 0m;
                    remaining = 0;
                    projected = Math.Max(0m, form.Wages);
                    withheld = 0m;
                    known = false;
                    latestDate = null;
                    detail = $"{NameOf(names, personId)} {EmployerLabel(employer)}: {request.TaxYear} W-2 box 1 is {projected:c2}. No payslip, so federal income tax withheld is unknown.";
                }

                jobs.Add(new JobDraft
                {
                    Key = key,
                    PersonId = personId,
                    PersonName = NameOf(names, personId),
                    Employer = employer,
                    Frequency = frequency,
                    LatestPayDate = latestDate,
                    RemainingPeriods = remaining,
                    PeriodsPerYear = periods,
                    PeriodWages = periodWages,
                    ProjectedWages = projected,
                    YearToDateWithheld = withheld,
                    WithholdingKnown = known,
                    WageDetail = detail,
                    HasOnFile = onFileForm is not null,
                    OnFile = onFileForm is null ? W4Election.NoneOnFile() : W4Election.From(onFileForm)
                });
            }

            return jobs
                .OrderBy(job => job.PersonName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(job => job.Employer, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string DisplayEmployer(
            List<(Payslip slip, Guid person, string employer)> slips,
            List<(FormW2 form, Guid person, string employer)> forms,
            Guid personId,
            string normalized)
        {
            foreach (var item in slips)
            {
                if (item.person == personId && Same(item.employer, normalized) && item.employer.Length > 0)
                    return item.employer;
            }

            foreach (var item in forms)
            {
                if (item.person == personId && Same(item.employer, normalized) && item.employer.Length > 0)
                    return item.employer;
            }

            return normalized;
        }

        private static PayFrequency FrequencyFor(W4WithholdingRequest request, string key, IReadOnlyList<Payslip> slips)
        {
            if (request.FrequencyOverrides is not null
                && request.FrequencyOverrides.TryGetValue(key, out var chosen))
                return chosen;
            return PayCalendar.Infer(slips.Select(slip => slip.PayDate), request.DefaultFrequency);
        }

        private static Guid Resolve(Guid personId, IReadOnlyList<HouseholdPerson> people, int personCount)
        {
            if (personId != Guid.Empty)
                return personId;
            return personCount == 1 ? people[0].Id : Guid.Empty;
        }

        private static string NameOf(Dictionary<Guid, string> names, Guid personId)
        {
            if (personId == Guid.Empty)
                return "Unassigned";
            return names.TryGetValue(personId, out var name) && name.Length > 0 ? name : "Unknown person";
        }

        private static string EmployerLabel(string employer) =>
            employer.Length == 0 ? "with no employer on the payslip" : "at " + employer;

        private static bool Same(string left, string right) =>
            string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);

        private static decimal FitWages(decimal gross, decimal traditional, decimal hsa, decimal groupTermLife) =>
            Math.Max(0m, gross - traditional - hsa + groupTermLife);

        private static decimal NonNegative(decimal amount) => amount < 0m ? 0m : amount;

        private sealed class JobDraft
        {
            public string Key { get; init; } = "";
            public Guid PersonId { get; init; }
            public string PersonName { get; init; } = "";
            public string Employer { get; init; } = "";
            public PayFrequency Frequency { get; init; }
            public DateTime? LatestPayDate { get; init; }
            public int RemainingPeriods { get; init; }
            public int PeriodsPerYear { get; init; }
            public decimal PeriodWages { get; init; }
            public decimal ProjectedWages { get; init; }
            public decimal YearToDateWithheld { get; init; }
            public bool WithholdingKnown { get; init; }
            public string WageDetail { get; init; } = "";
            public bool HasOnFile { get; init; }
            public W4Election OnFile { get; init; } = W4Election.NoneOnFile();
        }
    }
}
