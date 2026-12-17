using THMS.Domain.Finance.Income;
using THMS.Logic.Finance.Income;

namespace THMS.Tests.Logic
{
    [TestFixture]
    public class PayslipDraftTests
    {
        private static readonly Guid PersonId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        private static readonly DateTime Today = new(2026, 4, 8);

        [Test]
        public void NextPayDate_UsesTodayUntilTwoDatesExist()
        {
            Assert.That(PayslipDraft.NextPayDate([], Today), Is.EqualTo(Today));
            Assert.That(PayslipDraft.NextPayDate([new DateTime(2026, 3, 20)], Today), Is.EqualTo(Today));
        }

        [Test]
        public void NextPayDate_ContinuesTwoWeeks_AndOneMonth()
        {
            Assert.That(
                PayslipDraft.NextPayDate([new DateTime(2026, 3, 6), new DateTime(2026, 3, 20)], Today),
                Is.EqualTo(new DateTime(2026, 4, 3)));
            Assert.That(
                PayslipDraft.NextPayDate([new DateTime(2026, 3, 7), new DateTime(2026, 3, 20)], Today),
                Is.EqualTo(new DateTime(2026, 4, 3)));
            Assert.That(
                PayslipDraft.NextPayDate([new DateTime(2026, 1, 15), new DateTime(2026, 2, 15)], Today),
                Is.EqualTo(new DateTime(2026, 3, 15)));
            Assert.That(
                PayslipDraft.NextPayDate([new DateTime(2026, 1, 31), new DateTime(2026, 2, 28)], Today),
                Is.EqualTo(new DateTime(2026, 3, 31)));
            Assert.That(
                PayslipDraft.NextPayDate([new DateTime(2026, 2, 28), new DateTime(2026, 3, 31)], Today),
                Is.EqualTo(new DateTime(2026, 4, 30)));
        }

        [Test]
        public void NextPayDate_RepeatsAnIntervalThatIsNeitherTwoWeeksNorAMonth()
        {
            Assert.That(
                PayslipDraft.NextPayDate([new DateTime(2026, 3, 6), new DateTime(2026, 3, 13)], Today),
                Is.EqualTo(new DateTime(2026, 3, 20)));
            Assert.That(
                PayslipDraft.NextPayDate([new DateTime(2026, 1, 2), new DateTime(2026, 3, 3)], Today),
                Is.EqualTo(new DateTime(2026, 5, 2)));
        }

        [Test]
        public void Create_CopiesTheLatestAmounts_AndAddsThemToThisYearsYearToDate()
        {
            var earlier = Slip(new DateTime(2026, 3, 6), 2800m, 5600m);
            earlier.Traditional401k = 300m;
            earlier.Traditional401kYearToDate = 600m;
            var latest = Slip(new DateTime(2026, 3, 20), 3000m, 9000m);
            latest.Traditional401k = 400m;
            latest.Traditional401kYearToDate = 1000m;
            latest.Roth401k = 50m;
            latest.Roth401kYearToDate = 100m;
            latest.SocialSecurityTax = 180m;
            latest.SocialSecurityTaxYearToDate = 540m;
            latest.MedicareTax = 42m;
            latest.MedicareTaxYearToDate = 126m;
            latest.FederalIncomeTax = 450m;
            latest.FederalIncomeTaxYearToDate = 1350m;
            latest.GroupTermLifeTaxable = 18m;
            latest.GroupTermLifeTaxableYearToDate = 54m;
            latest.Hsa = 120m;
            latest.HsaYearToDate = 360m;

            var draft = PayslipDraft.Create([latest, earlier], PersonId, "Contoso", Today);

            Assert.That(draft.PayDate, Is.EqualTo(new DateTime(2026, 4, 3)));
            Assert.That(draft.Gross, Is.EqualTo(3000m));
            Assert.That(draft.GrossYearToDate, Is.EqualTo(12000m));
            Assert.That(draft.Traditional401k, Is.EqualTo(400m));
            Assert.That(draft.Traditional401kYearToDate, Is.EqualTo(1400m));
            Assert.That(draft.Roth401kYearToDate, Is.EqualTo(150m));
            Assert.That(draft.SocialSecurityTaxYearToDate, Is.EqualTo(720m));
            Assert.That(draft.MedicareTaxYearToDate, Is.EqualTo(168m));
            Assert.That(draft.FederalIncomeTaxYearToDate, Is.EqualTo(1800m));
            Assert.That(draft.GroupTermLifeTaxableYearToDate, Is.EqualTo(72m));
            Assert.That(draft.Hsa, Is.EqualTo(120m));
            Assert.That(draft.HsaYearToDate, Is.EqualTo(480m));
        }

        [Test]
        public void Create_KeepsACorrectedYearToDate_WhenEarlierPaychecksWereNotEntered()
        {
            var first = Slip(new DateTime(2026, 6, 5), 1000m, 7000m);
            var second = Slip(new DateTime(2026, 6, 19), 1000m, 8000m);

            var draft = PayslipDraft.Create([first, second], PersonId, "Contoso", Today);

            Assert.That(draft.PayDate, Is.EqualTo(new DateTime(2026, 7, 3)));
            Assert.That(draft.GrossYearToDate, Is.EqualTo(9000m));
        }

        [Test]
        public void Create_StartsYearToDateOver_WhenTheNextPaycheckIsInANewYear()
        {
            var december = Slip(new DateTime(2026, 12, 18), 3000m, 78000m);
            var january = Slip(new DateTime(2027, 1, 1), 3100m, 3100m);

            var draft = PayslipDraft.Create([december, january], PersonId, "Contoso", new DateTime(2027, 1, 20));

            Assert.That(draft.PayDate, Is.EqualTo(new DateTime(2027, 1, 15)));
            Assert.That(draft.Gross, Is.EqualTo(3100m));
            Assert.That(draft.GrossYearToDate, Is.EqualTo(6200m));
        }

        [Test]
        public void Create_UsesTodayAndStillCopiesAmounts_WhenOnlyOnePayslipExists()
        {
            var only = Slip(new DateTime(2026, 3, 20), 3000m, 9000m);

            var draft = PayslipDraft.Create([only], PersonId, " contoso ", Today);

            Assert.That(draft.PayDate, Is.EqualTo(Today));
            Assert.That(draft.Gross, Is.EqualTo(3000m));
            Assert.That(draft.GrossYearToDate, Is.EqualTo(12000m));
            Assert.That(draft.Employer, Is.EqualTo("contoso"));
        }

        [Test]
        public void Create_IgnoresAnotherPerson_AndAnotherEmployer()
        {
            var mine = Slip(new DateTime(2026, 3, 6), 2000m, 2000m);
            var otherPerson = Slip(new DateTime(2026, 3, 20), 9000m, 9000m);
            otherPerson.PersonId = Guid.NewGuid();
            var otherJob = Slip(new DateTime(2026, 3, 20), 8000m, 8000m);
            otherJob.Employer = "Northwind";

            var draft = PayslipDraft.Create([mine, otherPerson, otherJob], PersonId, "Contoso", Today);

            Assert.That(draft.PayDate, Is.EqualTo(Today));
            Assert.That(draft.Gross, Is.EqualTo(2000m));
            Assert.That(draft.GrossYearToDate, Is.EqualTo(4000m));
        }

        private static Payslip Slip(DateTime payDate, decimal gross, decimal grossYearToDate) => new()
        {
            PersonId = PersonId,
            Employer = "Contoso",
            PayDate = payDate,
            Gross = gross,
            GrossYearToDate = grossYearToDate
        };
    }
}
