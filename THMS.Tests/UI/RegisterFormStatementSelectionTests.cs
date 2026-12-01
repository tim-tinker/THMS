using THMS.Domain.Finance.Planning;
using THMS.UI.WinForms;

namespace THMS.Tests.UI
{
    [TestFixture]
    public class RegisterFormStatementSelectionTests
    {
        [Test]
        public void AccountSelectionChoosesALaterEstimateOverTheLatestActualStatement()
        {
            var estimate = Guid.NewGuid();
            var latestActual = Guid.NewGuid();
            var older = Guid.NewGuid();
            var rows = new[]
            {
                new RegisterForm.ListedStatement(estimate, null),
                new RegisterForm.ListedStatement(latestActual, Statement(latestActual, new DateTime(2026, 10, 31))),
                new RegisterForm.ListedStatement(older, Statement(older, new DateTime(2026, 9, 30)))
            };

            var selected = RegisterForm.ChooseStatementId(rows, rows, preferStatementId: Guid.NewGuid());

            Assert.That(selected, Is.EqualTo(estimate));
        }

        [Test]
        public void KeepsAVisibleStatementAndFallsThroughToTheNextOlderOneWhenItIsHidden()
        {
            var estimate = Guid.NewGuid();
            var latestActual = Guid.NewGuid();
            var older = Guid.NewGuid();
            var ordered = new[]
            {
                new RegisterForm.ListedStatement(estimate, null),
                new RegisterForm.ListedStatement(latestActual, Statement(latestActual, new DateTime(2026, 10, 31))),
                new RegisterForm.ListedStatement(older, Statement(older, new DateTime(2026, 9, 30)))
            };
            var withoutLatest = ordered.Where(row => row.Id != latestActual).ToList();

            Assert.That(RegisterForm.ChooseStatementId(ordered, ordered, older), Is.EqualTo(older));
            Assert.That(RegisterForm.ChooseStatementId(ordered, withoutLatest, latestActual), Is.EqualTo(older));
        }

        private static LoanStatement Statement(Guid id, DateTime date) =>
            new() { Id = id, StatementDate = date };
    }
}
