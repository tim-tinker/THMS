using THMS.Data.Stores;
using THMS.Data.Stores.SQLite;
using THMS.Domain.Finance.Income;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Household;
using THMS.Logic.Finance.Planning;
using THMS.Logic.Orchestrators;

namespace THMS.Tests.Logic
{
    [TestFixture]
    public class W4WithholdingTests
    {
        [Test]
        public void Tax_UsesThe2026JointBrackets()
        {
            var year = FederalTaxYear.For(2026);
            Assert.That(year, Is.Not.Null);
            var brackets = year!.Brackets(FilingStatus.MarriedFilingJointly);

            Assert.That(FederalIncomeTax.Tax(0m, brackets), Is.EqualTo(0m));
            Assert.That(FederalIncomeTax.Tax(24_800m, brackets), Is.EqualTo(2_480m));
            Assert.That(FederalIncomeTax.Tax(100_800m, brackets), Is.EqualTo(11_600m));
            Assert.That(FederalIncomeTax.Tax(768_700m, brackets), Is.EqualTo(206_583.50m));
            Assert.That(year.StandardDeduction(FilingStatus.MarriedFilingJointly), Is.EqualTo(32_200m));
            Assert.That(year.StandardDeduction(FilingStatus.Single), Is.EqualTo(16_100m));
            Assert.That(year.StandardDeduction(FilingStatus.HeadOfHousehold), Is.EqualTo(24_150m));
        }

        [Test]
        public void Tax_UsesThe2025ReturnStandardDeduction()
        {
            var year = FederalTaxYear.For(2025)!;

            Assert.That(year.StandardDeduction(FilingStatus.MarriedFilingJointly), Is.EqualTo(31_500m));
            Assert.That(year.WithholdingStandardDeduction(FilingStatus.MarriedFilingJointly), Is.EqualTo(30_000m));
            Assert.That(FederalIncomeTax.Tax(23_850m, year.Brackets(FilingStatus.MarriedFilingJointly)), Is.EqualTo(2_385m));
        }

        [Test]
        public void Withholding_MatchesPublication15TForOneHundredThousand()
        {
            var year = FederalTaxYear.For(2026)!;
            var blank = new W4Election { FilingStatus = FilingStatus.MarriedFilingJointly };

            Assert.That(FederalWithholding.TentativeAnnual(100_000m, year, blank), Is.EqualTo(7_640m));
            Assert.That(FederalWithholding.PerPeriod(100_000m, 26, year, blank), Is.EqualTo(293.85m));

            var bothJobs = blank with { MultipleJobs = true };
            Assert.That(FederalWithholding.TentativeAnnual(100_000m, year, bothJobs), Is.EqualTo(13_170m));
            Assert.That(FederalWithholding.PerPeriod(100_000m, 26, year, bothJobs), Is.EqualTo(506.54m));
        }

        [Test]
        public void AdditionalStandardDeduction_CountsEachPersonWhoIs65AtYearEnd()
        {
            var year = FederalTaxYear.For(2026)!;
            var people = new[]
            {
                new HouseholdPerson { BirthYear = 1961 },
                new HouseholdPerson { BirthYear = 1970 }
            };

            Assert.That(
                W4WithholdingPlanner.AdditionalStandardDeductionForAge(year, FilingStatus.MarriedFilingJointly, people),
                Is.EqualTo(1_650m));
            Assert.That(
                W4WithholdingPlanner.AdditionalStandardDeductionForAge(year, FilingStatus.Single, people.Take(1)),
                Is.EqualTo(2_050m));
        }

        [Test]
        public void RemainingChecks_CountPayDatesLeftInTheYear()
        {
            Assert.That(PayCalendar.RemainingPeriods(new DateTime(2026, 11, 13), PayFrequency.Biweekly), Is.EqualTo(3));
            Assert.That(PayCalendar.Infer(
                [new DateTime(2026, 10, 16), new DateTime(2026, 10, 30), new DateTime(2026, 11, 13)],
                PayFrequency.Monthly), Is.EqualTo(PayFrequency.Biweekly));
        }

        [Test]
        public void TwoJobs_FileNowClosesTheGapAgainstTheFormOnFile()
        {
            var tim = Guid.NewGuid();
            var alex = Guid.NewGuid();
            var plan = W4WithholdingPlanner.Calculate(new W4WithholdingRequest
            {
                TaxYear = 2026,
                AsOf = new DateTime(2026, 11, 28),
                FilingStatus = FilingStatus.MarriedFilingJointly,
                DefaultFrequency = PayFrequency.Biweekly,
                People =
                [
                    new HouseholdPerson { Id = tim, Name = "Tim" },
                    new HouseholdPerson { Id = alex, Name = "Alex" }
                ],
                Payslips =
                [
                    Slip(tim, "Acme", 4_000m, 80_000m, 200m, 4_000m),
                    Slip(alex, "Northwind", 3_000m, 60_000m, 150m, 3_000m)
                ],
                FormsW4 =
                [
                    new FormW4
                    {
                        PersonId = tim,
                        Employer = "Acme",
                        EffectiveDate = new DateTime(2021, 5, 25),
                        FilingStatus = FilingStatus.Single,
                        ExtraWithholding = 1m
                    }
                ]
            });

            var acme = plan.Jobs.Single(job => job.Employer == "Acme");
            var other = plan.Jobs.Single(job => job.Employer == "Northwind");
            Assert.That(plan.BalanceIfUnchanged, Is.GreaterThan(1000m));
            Assert.That(Math.Abs(plan.BalanceIfRestOfYear), Is.LessThan(1m));
            Assert.That(Math.Abs(plan.BalanceIfFullYear), Is.LessThan(1m));
            Assert.That(acme.HasOnFile, Is.True);
            Assert.That(acme.OnFileText, Does.Contain("4(c) $1.00"));
            Assert.That(acme.RestOfYear.ExtraWithholding, Is.GreaterThan(1m));
            Assert.That(other.HasOnFile, Is.False);
            Assert.That(other.OnFileText, Does.Contain("No W-4 on file"));
            Assert.That(acme.RestOfYear.FilingStatus, Is.EqualTo(FilingStatus.MarriedFilingJointly));
            Assert.That(other.RestOfYear.ExtraWithholding, Is.EqualTo(0m));
            Assert.That(acme.RemainingPeriods, Is.EqualTo(3));
            Assert.That(plan.CanReviseThisYear, Is.True);
        }

        [Test]
        public void AlreadyOverwithheld_StopsTheRemainingChecks()
        {
            var tim = Guid.NewGuid();
            var plan = W4WithholdingPlanner.Calculate(new W4WithholdingRequest
            {
                TaxYear = 2026,
                AsOf = new DateTime(2026, 11, 28),
                FilingStatus = FilingStatus.Single,
                People = [new HouseholdPerson { Id = tim, Name = "Tim" }],
                Payslips = [Slip(tim, "Acme", 4_000m, 80_000m, 2_000m, 40_000m)]
            });

            Assert.That(plan.BalanceIfUnchanged, Is.LessThan(0m));
            Assert.That(plan.WithholdingIfRestOfYear, Is.EqualTo(plan.YearToDateWithheld).Within(1m));
            Assert.That(plan.BalanceIfRestOfYear, Is.EqualTo(plan.TaxAfterCredits - plan.YearToDateWithheld).Within(1m));
        }

        [Test]
        public void NoChecksLeft_LeavesTheBalanceUnchanged()
        {
            var tim = Guid.NewGuid();
            var plan = W4WithholdingPlanner.Calculate(new W4WithholdingRequest
            {
                TaxYear = 2026,
                AsOf = new DateTime(2026, 12, 31),
                FilingStatus = FilingStatus.Single,
                People = [new HouseholdPerson { Id = tim, Name = "Tim" }],
                Payslips = [Slip(tim, "Acme", 4_000m, 104_000m, 400m, 10_400m, new DateTime(2026, 12, 18))]
            });

            Assert.That(plan.CanReviseThisYear, Is.False);
            Assert.That(plan.BalanceIfRestOfYear, Is.EqualTo(plan.BalanceIfUnchanged));
            Assert.That(plan.Explanation, Does.Contain("cannot change"));
        }

        [Test]
        public void Save_RoundTripsAFormAndOneSetOfAssumptions()
        {
            var path = Path.Combine(Path.GetTempPath(), $"thms-w4-{Guid.NewGuid():N}.db");
            try
            {
                var orchestrator = new WithholdingOrchestrator(new SQLiteWithholdingStore(path));
                var person = Guid.NewGuid();
                orchestrator.Save(new FormW4
                {
                    PersonId = person,
                    Employer = "Acme",
                    EffectiveDate = new DateTime(2021, 5, 25),
                    FilingStatus = FilingStatus.Single,
                    ExtraWithholding = 1m,
                    Notes = @"C:\Taxes\Form W-4 05-25-2021 signed.pdf"
                });
                orchestrator.Save(new WithholdingAssumptions
                {
                    TaxYear = 2026,
                    FilingStatus = FilingStatus.MarriedFilingJointly,
                    OtherIncome = 500m,
                    Credits = 2_200m
                });

                var loaded = new WithholdingOrchestrator(new SQLiteWithholdingStore(path));
                var form = loaded.GetForms().Single();
                Assert.That(form.PersonId, Is.EqualTo(person));
                Assert.That(form.Employer, Is.EqualTo("Acme"));
                Assert.That(form.EffectiveDate, Is.EqualTo(new DateTime(2021, 5, 25)));
                Assert.That(form.FilingStatus, Is.EqualTo(FilingStatus.Single));
                Assert.That(form.MultipleJobs, Is.False);
                Assert.That(form.ExtraWithholding, Is.EqualTo(1m));
                Assert.That(form.Notes, Does.Contain("W-4"));

                var assumptions = loaded.GetAssumptions(2026);
                Assert.That(assumptions, Is.Not.Null);
                Assert.That(assumptions!.FilingStatus, Is.EqualTo(FilingStatus.MarriedFilingJointly));
                Assert.That(assumptions.OtherIncome, Is.EqualTo(500m));
                Assert.That(assumptions.Credits, Is.EqualTo(2_200m));

                loaded.Save(new WithholdingAssumptions
                {
                    TaxYear = 2026,
                    FilingStatus = FilingStatus.MarriedFilingJointly,
                    Credits = 4_400m
                });
                Assert.That(new SQLiteWithholdingStore(path).GetAssumptions(2026)!.Credits, Is.EqualTo(4_400m));
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        [Test]
        public void Save_RejectsAFormWithoutAnEmployer()
        {
            var withholding = new WithholdingOrchestrator(new InMemoryWithholdingStore());
            var error = Assert.Throws<InvalidOperationException>(() => withholding.Save(new FormW4
            {
                PersonId = Guid.NewGuid(),
                EffectiveDate = new DateTime(2026, 11, 28)
            }));

            Assert.That(error!.Message, Does.Contain("Employer"));
        }

        private static Payslip Slip(
            Guid person,
            string employer,
            decimal gross,
            decimal grossYearToDate,
            decimal federal,
            decimal federalYearToDate,
            DateTime? payDate = null) => new()
        {
            PersonId = person,
            Employer = employer,
            PayDate = payDate ?? new DateTime(2026, 11, 13),
            Gross = gross,
            GrossYearToDate = grossYearToDate,
            FederalIncomeTax = federal,
            FederalIncomeTaxYearToDate = federalYearToDate
        };
    }
}
