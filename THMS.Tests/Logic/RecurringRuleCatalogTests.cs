using THMS.Domain.Finance.Transactions;
using THMS.Logic.Finance.Recurrence;

namespace THMS.Tests.Logic
{
    [TestFixture]
    public class RecurringRuleCatalogTests
    {
        [Test]
        public void List_ShowsAccountsAmountAndSchedule_AndSortsByNextDate()
        {
            var checking = Guid.NewGuid();
            var amex = Guid.NewGuid();
            var savings = Guid.NewGuid();
            var names = new Dictionary<Guid, string>
            {
                [checking] = "WF Checking",
                [amex] = "AMEX",
                [savings] = "WF Way2Save"
            };

            var rows = RecurringRuleCatalog.List(
                [
                    new RecurringSingleTransactionRule
                    {
                        Id = Guid.NewGuid(),
                        AccountId = checking,
                        Description = "HRBlock",
                        Amount = -90.31m,
                        Frequency = RecurrenceFrequency.Yearly,
                        NextOccurrence = new DateTime(2026, 11, 21),
                        LastOccurrence = new DateTime(2025, 11, 21),
                        EndDate = new DateTime(2028, 11, 21),
                        IsActive = true,
                        Splits =
                        [
                            new SplitTransactionRow
                            {
                                Type = SplitType.Transfer,
                                ToAccountId = amex,
                                Amount = -90.31m
                            }
                        ]
                    },
                    new RecurringSingleTransactionRule
                    {
                        AccountId = checking,
                        Description = "Old",
                        Amount = -1m,
                        Frequency = RecurrenceFrequency.Monthly,
                        NextOccurrence = new DateTime(2026, 1, 1),
                        IsActive = false
                    }
                ],
                [
                    new RecurringTransferRule
                    {
                        FromAccountId = checking,
                        ToAccountId = savings,
                        Description = "Transfer to Savings",
                        Amount = 1000m,
                        Frequency = RecurrenceFrequency.BiWeekly,
                        NextOccurrence = new DateTime(2026, 12, 11),
                        IsActive = true
                    },
                    new RecurringTransferRule
                    {
                        FromAccountId = checking,
                        ToAccountId = amex,
                        Description = "AMEX payment",
                        Amount = 953.86m,
                        Frequency = RecurrenceFrequency.Monthly,
                        NextOccurrence = new DateTime(2026, 12, 1),
                        IsActive = true,
                        IsPaymentPlan = true
                    }
                ],
                names);

            Assert.That(rows.Select(row => row.Description), Is.EqualTo(new[]
            {
                "Old",
                "HRBlock",
                "AMEX payment",
                "Transfer to Savings"
            }));

            var hr = rows[1];
            Assert.That(hr.Kind, Is.EqualTo("Transaction"));
            Assert.That(hr.Account, Is.EqualTo("WF Checking"));
            Assert.That(hr.To, Is.EqualTo("AMEX"));
            Assert.That(hr.Amount, Is.EqualTo(-90.31m));
            Assert.That(hr.Frequency, Is.EqualTo("Yearly"));
            Assert.That(hr.Next, Is.EqualTo(new DateTime(2026, 11, 21)));
            Assert.That(hr.Last, Is.EqualTo(new DateTime(2025, 11, 21)));
            Assert.That(hr.End, Is.EqualTo(new DateTime(2028, 11, 21)));
            Assert.That(hr.Active, Is.EqualTo("Active"));
            Assert.That(hr.IsTransfer, Is.False);

            Assert.That(rows[0].Active, Is.EqualTo("Inactive"));
            Assert.That(rows[2].Kind, Is.EqualTo("Payment plan"));
            Assert.That(rows[2].Account, Is.EqualTo("WF Checking"));
            Assert.That(rows[2].To, Is.EqualTo("AMEX"));
            Assert.That(rows[3].Kind, Is.EqualTo("Transfer"));
            Assert.That(rows[3].Frequency, Is.EqualTo("Biweekly"));
            Assert.That(rows[3].To, Is.EqualTo("WF Way2Save"));
        }
    }
}
