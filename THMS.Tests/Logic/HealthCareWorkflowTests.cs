using THMS.Data.Stores;
using THMS.Data.Stores.SQLite;
using THMS.Domain.Finance.Transactions;
using THMS.Domain.HealthCare;
using THMS.Ingestion.Importers.Finance;
using THMS.Logic.HealthCare;
using THMS.Logic.Orchestrators;
using THMS.Logic.ViewModels.HealthCare;

namespace THMS.Tests.Logic
{
    [TestFixture]
    public class HealthCareWorkflowTests
    {
        [Test]
        public void ClaimSummary_ReadsQuotedAmounts()
        {
            const string csv = """
                Service Date,Patient,Provider,Status,Billed,Plan Paid,Patient Responsibility,I Owe,My Payments
                11/30/2026,Timothy TINKER,"NLUC, PLLC",Processed,$250.00,$0.00,$180.00,$180.00,$0.00
                09/16/2026,Timothy TINKER,"Start Hearing, Inc",Processed,"$2,998.00",$0.00,"$2,998.00","$2,998.00",$0.00
                """;

            var claims = ClaimSummaryImporter.Read(new StringReader(csv));

            Assert.That(claims, Has.Count.EqualTo(2));
            Assert.That(claims[0].Provider, Is.EqualTo("NLUC, PLLC"));
            Assert.That(claims[0].PatientResponsibility, Is.EqualTo(180m));
            Assert.That(claims[1].Billed, Is.EqualTo(2998m));
            Assert.That(claims[1].ServiceDate, Is.EqualTo(new DateTime(2026, 9, 16)));
        }

        [Test]
        public void ClaimSummary_RejectsADifferentFile()
        {
            Assert.Throws<InvalidDataException>(() => ClaimSummaryImporter.Read(new StringReader("Date,Amount\n1/1/2026,5")));
        }

        [Test]
        public void Pharmacy_IsReadyFromThePaymentAlone()
        {
            var activity = Activity(expectsClaim: false);
            var queue = CareLedger.Evaluate(activity, [], [Payment(activity, 42m)], [Uncovered(activity, 42m)], []);

            Assert.That(queue.Single().Kind, Is.EqualTo(CareQueueKind.ReadyToReimburse));
            Assert.That(queue.Single().Amount, Is.EqualTo(42m));
        }

        [Test]
        public void CoveredVisit_WaitsUntilTheClaimAndThePaymentAreBothLinked()
        {
            var activity = Activity(expectsClaim: true);
            var paidOnly = CareLedger.Evaluate(activity, [], [Payment(activity, 250m)], [], []);
            Assert.That(paidOnly.Single().Kind, Is.EqualTo(CareQueueKind.PaidWaitingForClaim));

            var claim = Claim(activity, responsibility: 180m);
            var both = CareLedger.Evaluate(activity, [claim], [Payment(activity, 250m)], [], []);

            Assert.That(both.Select(row => (row.Kind, row.Amount)), Is.EqualTo(new[]
            {
                (CareQueueKind.ProviderRefund, 70m),
                (CareQueueKind.ReadyToReimburse, 180m)
            }));
        }

        [Test]
        public void UncoveredLens_CanBeReimbursedWhileTheClaimIsStillOut()
        {
            var activity = Activity(expectsClaim: true);
            var queue = CareLedger.Evaluate(
                activity,
                [],
                [Payment(activity, 1500m)],
                [Uncovered(activity, 1200m)],
                []);

            Assert.That(queue.Select(row => (row.Kind, row.Amount)), Is.EqualTo(new[]
            {
                (CareQueueKind.PaidWaitingForClaim, 300m),
                (CareQueueKind.ReadyToReimburse, 1200m)
            }));
        }

        [Test]
        public void Request_StaysOpenUntilAWithdrawalIsLinked()
        {
            var activity = Activity(expectsClaim: true);
            var claim = Claim(activity, 180m);
            var open = new CareReimbursementRequest
            {
                ActivityId = activity.Id,
                AccountId = Guid.NewGuid(),
                Amount = 100m
            };
            var queue = CareLedger.Evaluate(activity, [claim], [Payment(activity, 180m)], [], [open]);

            Assert.That(queue.Select(row => (row.Kind, row.Amount)), Is.EqualTo(new[]
            {
                (CareQueueKind.ReadyToReimburse, 80m),
                (CareQueueKind.Requested, 100m)
            }));

            open.TransactionId = Guid.NewGuid();
            var reconciled = CareLedger.Evaluate(activity, [claim], [Payment(activity, 180m)], [], [open]);
            Assert.That(reconciled.Select(row => row.Kind), Is.EqualTo(new[]
            {
                CareQueueKind.ReadyToReimburse,
                CareQueueKind.Reconciled
            }));
        }

        [Test]
        public void Import_UpdatesAClaimWithoutDroppingItsActivity()
        {
            var store = new InMemoryHealthCareStore();
            var care = new HealthCareOrchestrator(store);
            var activity = Activity(expectsClaim: true);
            care.SaveActivity(activity);
            var path = WriteClaim("11/30/2026,Timothy TINKER,\"NLUC, PLLC\",Processed,$250.00,$0.00,$180.00,$180.00,$0.00");
            try
            {
                care.ImportClaims(path);
                var claim = store.GetClaims().Single();
                care.LinkClaim(claim.Id, activity.Id);

                File.WriteAllText(path, """
                    Service Date,Patient,Provider,Status,Billed,Plan Paid,Patient Responsibility,I Owe,My Payments
                    11/30/2026,Timothy TINKER,"NLUC, PLLC",Processed,$250.00,$20.00,$160.00,$160.00,$0.00
                    """);
                var result = care.ImportClaims(path);

                var updated = store.GetClaims().Single();
                Assert.That(result.Added, Is.EqualTo(0));
                Assert.That(result.Updated, Is.EqualTo(1));
                Assert.That(updated.ActivityId, Is.EqualTo(activity.Id));
                Assert.That(updated.PatientResponsibility, Is.EqualTo(160m));
                Assert.That(updated.PlanPaid, Is.EqualTo(20m));
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        [Test]
        public void SqliteStore_RoundTripsAnActivityAndItsLinks()
        {
            var path = Path.Combine(Path.GetTempPath(), $"thms-care-{Guid.NewGuid():N}.db");
            try
            {
                var store = new SQLiteHealthCareStore(path);
                var activity = Activity(expectsClaim: true);
                store.SaveActivity(activity);
                var claim = Claim(activity, 180m);
                store.SaveClaim(claim);
                store.SavePayment(Payment(activity, 180m));
                store.SaveUncoveredExpense(Uncovered(activity, 50m));
                var request = new CareReimbursementRequest
                {
                    ActivityId = activity.Id,
                    AccountId = Guid.NewGuid(),
                    Amount = 50m
                };
                store.SaveRequest(request);

                var again = new SQLiteHealthCareStore(path);
                var loaded = again.GetActivity(activity.Id);
                Assert.That(loaded, Is.Not.Null);
                Assert.That(loaded!.Description, Is.EqualTo("Eye surgery"));
                Assert.That(again.GetClaims().Single().ActivityId, Is.EqualTo(activity.Id));
                Assert.That(again.GetPayments().Single().Amount, Is.EqualTo(180m));
                Assert.That(again.GetUncoveredExpenses().Single().Amount, Is.EqualTo(50m));
                Assert.That(again.GetRequests().Single().Amount, Is.EqualTo(50m));
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        [Test]
        public void SqliteStore_KeepsPatientResponsibilityWhenTheInsurerColumnsGoAway()
        {
            var path = Path.Combine(Path.GetTempPath(), $"thms-care-{Guid.NewGuid():N}.db");
            var id = Guid.NewGuid();
            try
            {
                using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path}"))
                {
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = @"
                        CREATE TABLE CareClaim (
                            Id TEXT PRIMARY KEY,
                            ServiceDate TEXT NOT NULL,
                            Patient TEXT NOT NULL,
                            Provider TEXT NOT NULL,
                            Status TEXT NOT NULL,
                            Billed REAL NOT NULL,
                            PlanPaid REAL NOT NULL,
                            PatientResponsibility REAL NOT NULL,
                            InsurerBalance REAL NOT NULL,
                            InsurerPayments REAL NOT NULL,
                            ActivityId TEXT,
                            CreatedOn TEXT NOT NULL,
                            ModifiedOn TEXT NOT NULL
                        );
                        INSERT INTO CareClaim (
                            Id, ServiceDate, Patient, Provider, Status, Billed, PlanPaid, PatientResponsibility,
                            InsurerBalance, InsurerPayments, ActivityId, CreatedOn, ModifiedOn)
                        VALUES (
                            @Id, '2026-11-30 00:00:00', 'Timothy TINKER', 'NLUC', 'Processed', 250, 0, 180,
                            180, 0, NULL, '2026-11-30 00:00:00', '2026-11-30 00:00:00');";
                    cmd.Parameters.AddWithValue("@Id", id.ToString());
                    cmd.ExecuteNonQuery();
                }

                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                var claim = new SQLiteHealthCareStore(path).GetClaims().Single();
                Assert.That(claim.Id, Is.EqualTo(id));
                Assert.That(claim.PatientResponsibility, Is.EqualTo(180m));
                Assert.That(claim.Provider, Is.EqualTo("NLUC"));
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        [Test]
        public void PostedActivity_KeepsTheDateRangeAndAccount()
        {
            var store = new InMemoryTransactionDataStore();
            var card = Guid.NewGuid();
            var hsa = Guid.NewGuid();
            store.AddPostedTransaction(new PostedTransaction
            {
                AccountId = card,
                Date = new DateTime(2026, 4, 2, 15, 0, 0),
                Amount = -40m,
                Description = "Clinic"
            });
            store.AddPostedTransaction(new PostedTransaction
            {
                AccountId = card,
                Date = new DateTime(2026, 1, 2),
                Amount = -10m,
                Description = "Old"
            });
            store.AddPostedTransaction(new PostedTransaction
            {
                AccountId = hsa,
                Date = new DateTime(2026, 4, 3),
                Amount = -40m,
                Description = "Withdrawal"
            });

            var orchestrator = new TransactionOrchestrator(store);
            var start = new DateTime(2026, 4, 1);
            var end = new DateTime(2026, 4, 30, 23, 59, 59);
            var onCard = orchestrator.GetPostedActivity(start, end, card);
            var anyAccount = orchestrator.GetPostedActivity(start, end, accountId: null);

            Assert.That(onCard.Posted.Select(item => item.Description), Is.EqualTo(new[] { "Clinic" }));
            Assert.That(anyAccount.Posted.Select(item => item.Description), Is.EquivalentTo(new[] { "Clinic", "Withdrawal" }));
        }

        private static string WriteClaim(string row)
        {
            var path = Path.Combine(Path.GetTempPath(), $"claims-{Guid.NewGuid():N}.csv");
            File.WriteAllText(path, "Service Date,Patient,Provider,Status,Billed,Plan Paid,Patient Responsibility,I Owe,My Payments\n" + row + "\n");
            return path;
        }

        private static CareActivity Activity(bool expectsClaim) => new()
        {
            PersonName = "Tim",
            OccurredOn = new DateTime(2026, 11, 30),
            Kind = expectsClaim ? CareActivityKind.Medical : CareActivityKind.Pharmacy,
            Description = expectsClaim ? "Eye surgery" : "Prescription",
            ExpectsClaim = expectsClaim
        };

        private static CareClaim Claim(CareActivity activity, decimal responsibility) => new()
        {
            ActivityId = activity.Id,
            ServiceDate = activity.OccurredOn,
            Patient = "Timothy TINKER",
            Provider = "NLUC, PLLC",
            Status = "Processed",
            Billed = 250m,
            PatientResponsibility = responsibility
        };

        private static CarePayment Payment(CareActivity activity, decimal amount) => new()
        {
            ActivityId = activity.Id,
            TransactionId = Guid.NewGuid(),
            Amount = amount
        };

        private static CareUncoveredExpense Uncovered(CareActivity activity, decimal amount) => new()
        {
            ActivityId = activity.Id,
            Description = "Special lens",
            Amount = amount
        };
    }
}
