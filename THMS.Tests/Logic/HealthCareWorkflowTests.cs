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
            Assert.That(claims[0].PatientResponsibility, Is.EqualTo(-180m));
            Assert.That(claims[1].Billed, Is.EqualTo(-2998m));
            Assert.That(claims[1].ServiceDate, Is.EqualTo(new DateTime(2026, 9, 16)));
        }

        [Test]
        public void PlanPaid_OffsetsTheBilledAmount()
        {
            const string csv = """
                Service Date,Patient,Provider,Status,Billed,Plan Paid,Patient Responsibility,I Owe,My Payments
                1/5/2026,Timothy TINKER,Felicia Jordan,Processed,$679.00,$343.98,$335.02,$335.02,$0.00
                """;

            var claim = ClaimSummaryImporter.Read(new StringReader(csv)).Single();

            Assert.That(claim.Billed, Is.EqualTo(-679m));
            Assert.That(claim.PlanPaid, Is.EqualTo(343.98m));
            Assert.That(claim.PatientResponsibility, Is.EqualTo(-335.02m));
            Assert.That(claim.Billed + claim.PlanPaid, Is.EqualTo(claim.PatientResponsibility));
        }

        [Test]
        public void ClaimSummary_RejectsADifferentFile()
        {
            Assert.Throws<InvalidDataException>(() => ClaimSummaryImporter.Read(new StringReader("Date,Amount\n1/1/2026,5")));
        }

        [Test]
        public void DentalClaimFile_MapsPlanPaidAndPatientResponsibilityByName()
        {
            const string csv = """
                "Service Date","Patient","Provider","Status","Billed","Not Allowed","Covered Amount","Contracted Amount","Remaining Balance","Plan Paid","Not Covered By Plan","Applied To Deductible","Patient Responsibility","My Payments"
                "09/01/2026","Timothy","Ramzey Helal","Processed","$42.00","$0.00","$14.00","$14.00","$0.00","$14.00","$0.00","$0.00","$0.00","$0.00"
                "08/24/2026","Timothy","Ramzey Helal","Processed","$2,237.00","$130.00","$570.00","$893.00","$590.20","$302.80","$193.00","$100.00","$460.20","$0.00"
                """;

            var sheet = ClaimSummaryImporter.ReadSheet(new StringReader(csv));
            var map = CareClaimColumnMapping.Suggest(sheet.Headers);
            var claims = ClaimSummaryImporter.Apply(sheet, map);

            Assert.That(map.PlanPaidColumn, Is.EqualTo("Plan Paid"));
            Assert.That(map.PatientResponsibilityColumn, Is.EqualTo("Patient Responsibility"));
            var crown = claims.Single(claim => claim.ServiceDate == new DateTime(2026, 8, 24));
            Assert.That(crown.Billed, Is.EqualTo(-2237m));
            Assert.That(crown.PlanPaid, Is.EqualTo(302.80m));
            Assert.That(crown.PatientResponsibility, Is.EqualTo(-460.20m));
            Assert.That(crown.Patient, Is.EqualTo("Timothy"));
            Assert.That(crown.Provider, Is.EqualTo("Ramzey Helal"));
            Assert.That(claims.Single(claim => claim.Billed == -42m).PlanPaid, Is.EqualTo(14m));
        }

        [Test]
        public void ClaimColumnMaps_StaySeparateForEachHeadingRow()
        {
            var store = new InMemoryHealthCareStore();
            var care = new HealthCareOrchestrator(store);
            var medical = new[]
            {
                "Service Date", "Patient", "Provider", "Status", "Billed", "Plan Paid", "Patient Responsibility", "I Owe", "My Payments"
            };
            var dental = new[]
            {
                "Service Date", "Patient", "Provider", "Status", "Billed", "Not Allowed", "Covered Amount",
                "Contracted Amount", "Remaining Balance", "Plan Paid", "Not Covered By Plan",
                "Applied To Deductible", "Patient Responsibility", "My Payments"
            };
            var medicalMap = CareClaimColumnMapping.Suggest(medical);
            var dentalMap = CareClaimColumnMapping.Suggest(dental);
            dentalMap.PlanPaidColumn = "Covered Amount";
            care.SaveClaimColumnMap(medicalMap);
            care.SaveClaimColumnMap(dentalMap);

            Assert.That(care.GetClaimColumnMap(medical)!.PlanPaidColumn, Is.EqualTo("Plan Paid"));
            Assert.That(care.GetClaimColumnMap(dental)!.PlanPaidColumn, Is.EqualTo("Covered Amount"));
            Assert.That(care.GetClaimColumnMap(medical)!.HeaderKey, Is.Not.EqualTo(care.GetClaimColumnMap(dental)!.HeaderKey));
        }

        [Test]
        public void Pharmacy_IsReadyFromThePaymentAlone()
        {
            var activity = Activity(expectsClaim: false);
            var queue = CareLedger.Evaluate(activity, [], [Payment(activity, -42m)], [Uncovered(activity, -42m)], []);

            Assert.That(queue.Single().Kind, Is.EqualTo(CareQueueKind.ReadyToReimburse));
            Assert.That(queue.Single().Amount, Is.EqualTo(42m));
        }

        [Test]
        public void CoveredVisit_WaitsUntilTheClaimAndThePaymentAreBothLinked()
        {
            var activity = Activity(expectsClaim: true);
            var paidOnly = CareLedger.Evaluate(activity, [], [Payment(activity, -250m)], [], []);
            Assert.That(paidOnly.Single().Kind, Is.EqualTo(CareQueueKind.PaidWaitingForClaim));

            var claim = Claim(activity, responsibility: -180m);
            var both = CareLedger.Evaluate(activity, [claim], [Payment(activity, -250m)], [], []);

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
                [Payment(activity, -1500m)],
                [Uncovered(activity, -1200m)],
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
            var claim = Claim(activity, -180m);
            var asked = new DateTime(2026, 8, 1);
            var open = new CareReimbursementRequest
            {
                ActivityId = activity.Id,
                AccountId = Guid.NewGuid(),
                Amount = 100m,
                RequestedOn = asked
            };
            var queue = CareLedger.Evaluate(activity, [claim], [Payment(activity, -180m)], [], [open]);

            Assert.That(queue.Select(row => (row.Kind, row.Amount)), Is.EqualTo(new[]
            {
                (CareQueueKind.ReadyToReimburse, 80m),
                (CareQueueKind.Requested, 100m)
            }));
            Assert.That(queue.Single(row => row.Kind == CareQueueKind.Requested).RequestedOn, Is.EqualTo(asked));
            Assert.That(queue.Single(row => row.Kind == CareQueueKind.ReadyToReimburse).RequestedOn, Is.Null);

            open.TransactionId = Guid.NewGuid();
            var reconciled = CareLedger.Evaluate(activity, [claim], [Payment(activity, -180m)], [], [open]);
            Assert.That(reconciled.Select(row => row.Kind), Is.EqualTo(new[]
            {
                CareQueueKind.ReadyToReimburse,
                CareQueueKind.Reconciled
            }));
            Assert.That(reconciled.Single(row => row.Kind == CareQueueKind.Reconciled).RequestedOn, Is.EqualTo(asked));
        }

        [Test]
        public void Deposit_ShowsWhatTheHsaPaidBeyondTheActivities()
        {
            var depositId = Guid.NewGuid();
            var hsa = Guid.NewGuid();
            var crown = Activity(expectsClaim: true);
            crown.Description = "Crown";
            var visit = Activity(expectsClaim: true);
            visit.Description = "Visit";
            var requests = new[]
            {
                new CareReimbursementRequest
                {
                    ActivityId = crown.Id,
                    AccountId = hsa,
                    Amount = 273.54m,
                    TransactionId = depositId,
                    RequestedOn = new DateTime(2026, 2, 1)
                },
                new CareReimbursementRequest
                {
                    ActivityId = visit.Id,
                    AccountId = hsa,
                    Amount = 180m,
                    TransactionId = depositId,
                    RequestedOn = new DateTime(2026, 2, 1)
                }
            };

            var record = CareLedger.Deposits(
                [crown, visit],
                [],
                [],
                [],
                requests,
                id => id == depositId ? new CareDeposit(new DateTime(2026, 2, 10), "WF Checking", 490.54m) : null).Single();

            Assert.That(record.Received, Is.EqualTo(490.54m));
            Assert.That(record.Assigned, Is.EqualTo(453.54m));
            Assert.That(record.Unaccounted, Is.EqualTo(37m));
            Assert.That(record.Account, Is.EqualTo("WF Checking"));
            Assert.That(record.Activities.Select(line => (line.Description, line.Assigned, line.Total)), Is.EqualTo(new[]
            {
                ("Crown", 273.54m, 273.54m),
                ("Visit", 180m, 180m)
            }));
        }

        [Test]
        public void ApplyUnaccounted_AssignsTheExtraDepositToALaterActivity()
        {
            var store = new InMemoryHealthCareStore();
            var care = new HealthCareOrchestrator(store);
            var hsa = Guid.NewGuid();
            var deposit = Guid.NewGuid();
            var crown = ReadyActivity(care, store, "Crown", 273.54m);
            var visit = ReadyActivity(care, store, "Visit", 180m);
            var later = ReadyActivity(care, store, "Later", 100m);

            var crownRequest = care.RequestReimbursement(crown.Id, hsa, 273.54m, new DateTime(2026, 2, 1));
            care.Reconcile(crownRequest, deposit, 490.54m);
            var visitRequest = care.RequestReimbursement(visit.Id, hsa, 180m, new DateTime(2026, 2, 1));
            care.Reconcile(visitRequest, deposit, 490.54m);

            var tooMuch = ReadyActivity(care, store, "Too much", 50m);
            var extraRequest = care.RequestReimbursement(tooMuch.Id, hsa, 50m, new DateTime(2026, 2, 2));
            var rejected = Assert.Throws<InvalidOperationException>(() => care.Reconcile(extraRequest, deposit, 490.54m));
            Assert.That(rejected!.Message, Does.Contain(37m.ToString("c2")));

            var applied = care.ApplyUnaccounted(deposit, later.Id, 37m, 490.54m);

            Assert.That(store.GetRequests().Single(request => request.Id == applied).TransactionId, Is.EqualTo(deposit));
            Assert.That(care.ReadyAmount(later.Id), Is.EqualTo(63m));
            var record = care.ReimbursementDeposits(id =>
                id == deposit ? new CareDeposit(new DateTime(2026, 2, 10), "WF Checking", 490.54m) : null).Single();
            Assert.That(record.Unaccounted, Is.EqualTo(0m));
            Assert.That(record.Assigned, Is.EqualTo(490.54m));
            Assert.That(record.Activities.Select(line => line.Description), Is.EquivalentTo(new[] { "Crown", "Visit", "Later" }));
            var laterLine = record.Activities.Single(line => line.Description == "Later");
            Assert.That(laterLine.Assigned, Is.EqualTo(37m));
            Assert.That(laterLine.Total, Is.EqualTo(100m));
            Assert.Throws<InvalidOperationException>(() => care.ApplyUnaccounted(deposit, later.Id, 1m, 490.54m));
        }

        [Test]
        public void Queue_ShowsTheActivityAndTheRequestsBeneathIt()
        {
            var activity = Activity(expectsClaim: true);
            var request = new CareReimbursementRequest
            {
                ActivityId = activity.Id,
                AccountId = Guid.NewGuid(),
                Amount = 100m,
                RequestedOn = new DateTime(2026, 1, 9)
            };
            var screen = CareLedger.Compose(
                [activity],
                [Claim(activity, -180m)],
                [Payment(activity, -180m)],
                [],
                [request]);

            var row = screen.QueueActivities.Single();
            Assert.That(row.Amount, Is.EqualTo(180m));
            Assert.That(row.Ready, Is.EqualTo(80m));
            Assert.That(row.Status, Is.EqualTo($"Ready to reimburse, Requested {100m:C2}"));
            Assert.That(row.Requests.Single().Amount, Is.EqualTo(100m));
            Assert.That(row.Requests.Single().RequestedOn, Is.EqualTo(new DateTime(2026, 1, 9)));
            Assert.That(row.Requests.Single().TransactionId, Is.Null);
        }

        [Test]
        public void Queue_SaysTheRequestIsCompletedOnceItIsReconciled()
        {
            var activity = Activity(expectsClaim: true);
            var request = new CareReimbursementRequest
            {
                ActivityId = activity.Id,
                AccountId = Guid.NewGuid(),
                Amount = 180m,
                RequestedOn = new DateTime(2026, 1, 9),
                TransactionId = Guid.NewGuid()
            };
            var screen = CareLedger.Compose(
                [activity],
                [Claim(activity, -180m)],
                [Payment(activity, -180m)],
                [],
                [request]);

            Assert.That(screen.QueueActivities, Is.Empty);
            Assert.That(screen.History.Single().Status, Is.EqualTo($"Request for {180m:C2} completed"));
            Assert.That(screen.HistoryYears.Single().Year, Is.EqualTo(activity.OccurredOn.Year));
            Assert.That(screen.HistoryYears.Single().Activities, Is.EqualTo(1));
        }

        [Test]
        public void Queue_ListsReadyToReimburseBeforeOtherWork()
        {
            var waiting = new CareActivity { PersonName = "Julia", OccurredOn = new DateTime(2026, 1, 2), Description = "Waiting", ExpectsClaim = true };
            var ready = new CareActivity { PersonName = "Tim", OccurredOn = new DateTime(2026, 3, 4), Description = "Ready", ExpectsClaim = true };
            var requested = new CareActivity { PersonName = "Julia", OccurredOn = new DateTime(2026, 2, 1), Description = "Asked", ExpectsClaim = true };
            var screen = CareLedger.Compose(
                [waiting, ready, requested],
                [Claim(waiting, -40m), Claim(ready, -80m), Claim(requested, -50m)],
                [Payment(ready, -80m), Payment(requested, -50m)],
                [],
                [new CareReimbursementRequest { ActivityId = requested.Id, AccountId = Guid.NewGuid(), Amount = 50m }]);

            Assert.That(screen.QueueActivities.Select(row => row.Description), Is.EqualTo(new[] { "Ready", "Asked", "Waiting" }));
        }

        [Test]
        public void History_WaitsUntilTheProviderRefundIsReceived()
        {
            var activity = Activity(expectsClaim: true);
            var request = new CareReimbursementRequest
            {
                ActivityId = activity.Id,
                AccountId = Guid.NewGuid(),
                Amount = 512.20m,
                TransactionId = Guid.NewGuid()
            };
            var open = CareLedger.Compose(
                [activity],
                [Claim(activity, -460.20m), Claim(activity, -52m)],
                [Payment(activity, -586m)],
                [],
                [request]);

            Assert.That(open.QueueActivities.Single().Refund, Is.EqualTo(73.80m));
            Assert.That(open.History, Is.Empty);

            var received = CareLedger.Compose(
                [activity],
                [Claim(activity, -460.20m), Claim(activity, -52m)],
                [Payment(activity, -586m), Payment(activity, 73.80m)],
                [],
                [request]);

            Assert.That(received.QueueActivities, Is.Empty);
            Assert.That(received.History.Single().Refund, Is.EqualTo(0m));
            Assert.That(received.History.Single().Status, Is.EqualTo($"Request for {512.20m:C2} completed"));
        }

        [Test]
        public void RequestReimbursement_RecordsTheDateYouAsked()
        {
            var store = new InMemoryHealthCareStore();
            var care = new HealthCareOrchestrator(store);
            var activity = Activity(expectsClaim: true);
            care.SaveActivity(activity);
            store.SaveClaim(Claim(activity, -180m));
            care.LinkPayment(activity.Id, Guid.NewGuid(), -180m, -180m);

            var asked = new DateTime(2026, 4, 2);
            var id = care.RequestReimbursement(activity.Id, Guid.NewGuid(), 180m, asked);

            Assert.That(store.GetRequests().Single().Id, Is.EqualTo(id));
            Assert.That(store.GetRequests().Single().RequestedOn, Is.EqualTo(asked));
            Assert.That(care.Load().Queue.Single(row => row.Kind == CareQueueKind.Requested).RequestedOn, Is.EqualTo(asked));
        }

        [Test]
        public void Crown_ShowsTheClaimCostAndTheProviderRefundOwed()
        {
            var activity = Activity(expectsClaim: true);
            var screen = CareLedger.Compose(
                [activity],
                [
                    Claim(activity, -460.20m),
                    Claim(activity, 0m),
                    Claim(activity, -52m)
                ],
                [Payment(activity, -586m)],
                [],
                []);

            var row = screen.Activities.Single();
            Assert.That(row.Cost, Is.EqualTo(-512.20m));
            Assert.That(row.Paid, Is.EqualTo(-586m));
            Assert.That(row.Uncovered, Is.EqualTo(0m));
            Assert.That(row.Status, Is.EqualTo($"Provider refund {73.80m:C2}. Ready to reimburse."));
            Assert.That(screen.Queue.Single(item => item.Kind == CareQueueKind.ProviderRefund).Amount, Is.EqualTo(73.80m));
        }

        [Test]
        public void Payments_KeepTheTransactionSignWhenTheyAreTotaled()
        {
            var activity = Activity(expectsClaim: true);
            var screen = CareLedger.Compose(
                [activity],
                [Claim(activity, -300.04m)],
                [Payment(activity, -300.04m), Payment(activity, 34.90m)],
                [],
                []);

            Assert.That(screen.Activities.Single().Paid, Is.EqualTo(-265.14m));
            Assert.That(screen.Queue.Select(row => (row.Kind, row.Amount)), Is.EqualTo(new[]
            {
                (CareQueueKind.ClaimWaitingForPayment, 34.90m),
                (CareQueueKind.ReadyToReimburse, 265.14m)
            }));
        }

        [Test]
        public void AlignPaymentSigns_FollowsTheRegister()
        {
            var store = new InMemoryHealthCareStore();
            var care = new HealthCareOrchestrator(store);
            var activity = Activity(expectsClaim: true);
            care.SaveActivity(activity);
            var payment = Payment(activity, 300.04m);
            var refund = Payment(activity, 34.90m);
            store.SavePayment(payment);
            store.SavePayment(refund);

            var signs = new Dictionary<Guid, decimal>
            {
                [payment.TransactionId] = -300.04m,
                [refund.TransactionId] = 34.90m
            };
            Assert.That(care.AlignPaymentSigns(signs), Is.True);

            var amounts = store.GetPayments().ToDictionary(item => item.TransactionId, item => item.Amount);
            Assert.That(amounts[payment.TransactionId], Is.EqualTo(-300.04m));
            Assert.That(amounts[refund.TransactionId], Is.EqualTo(34.90m));
            Assert.That(care.AlignPaymentSigns(signs), Is.False);

            var screen = care.Load();
            Assert.That(screen.Activities.Single().Paid, Is.EqualTo(-265.14m));
        }

        [Test]
        public void Load_StoresClaimCostsAsNegative()
        {
            var store = new InMemoryHealthCareStore();
            var care = new HealthCareOrchestrator(store);
            var activity = Activity(expectsClaim: true);
            care.SaveActivity(activity);
            var claim = Claim(activity, 180m);
            claim.Billed = 250m;
            claim.PlanPaid = 20m;
            store.SaveClaim(claim);
            store.SaveUncoveredExpense(Uncovered(activity, 50m));

            var screen = care.Load();

            var loaded = screen.Claims.Single();
            Assert.That(loaded.Billed, Is.EqualTo(-250m));
            Assert.That(loaded.PlanPaid, Is.EqualTo(20m));
            Assert.That(loaded.PatientResponsibility, Is.EqualTo(-180m));
            Assert.That(screen.Uncovered.Single().Amount, Is.EqualTo(-50m));
            var stored = store.GetClaims().Single();
            stored.PlanPaid = -20m;
            store.SaveClaim(stored);
            care.Load();
            Assert.That(store.GetClaims().Single().PlanPaid, Is.EqualTo(20m));
            Assert.That(store.GetClaims().Single().PatientResponsibility, Is.EqualTo(-180m));
        }

        [Test]
        public void AnnualSummary_TotalsTheActivitiesInEachYear()
        {
            var store = new InMemoryHealthCareStore();
            var care = new HealthCareOrchestrator(store);
            var older = new CareActivity
            {
                PersonName = "Tim",
                OccurredOn = new DateTime(2025, 3, 2),
                Kind = CareActivityKind.Medical,
                Description = "Older"
            };
            var newer = new CareActivity
            {
                PersonName = "Julia",
                OccurredOn = new DateTime(2026, 1, 5),
                Kind = CareActivityKind.Dental,
                Description = "Newer"
            };
            care.SaveActivity(older);
            care.SaveActivity(newer);
            care.LinkPayment(older.Id, Guid.NewGuid(), -25m, -25m);
            care.AddUncoveredExpense(older.Id, "Lens", 12m);
            store.SaveClaim(new CareClaim
            {
                ActivityId = older.Id,
                ServiceDate = older.OccurredOn,
                Patient = "Tim",
                Provider = "Clinic",
                Status = "Processed",
                Billed = -100m,
                PlanPaid = 40m,
                PatientResponsibility = -60m
            });
            store.SaveClaim(new CareClaim
            {
                ServiceDate = older.OccurredOn,
                Patient = "Tim",
                Provider = "Unattached",
                Status = "Processed",
                Billed = -999m,
                PlanPaid = 1m,
                PatientResponsibility = -998m
            });

            var years = care.Load().Years;

            Assert.That(years.Select(year => year.Year), Is.EqualTo(new[] { 2025, 2026 }));
            var year2025 = years.Single(year => year.Year == 2025);
            Assert.That(year2025.Activities, Is.EqualTo(1));
            Assert.That(year2025.Billed, Is.EqualTo(-100m));
            Assert.That(year2025.PlanPaid, Is.EqualTo(40m));
            Assert.That(year2025.PatientResponsibility, Is.EqualTo(-60m));
            Assert.That(year2025.Paid, Is.EqualTo(-25m));
            Assert.That(year2025.Uncovered, Is.EqualTo(-12m));
            Assert.That(years.Single(year => year.Year == 2026).Activities, Is.EqualTo(1));
            Assert.That(years.Single(year => year.Year == 2026).Paid, Is.EqualTo(0m));
        }

        [Test]
        public void UpdatePaymentAmount_ChangesOnlyThatShareOfTheCharge()
        {
            var store = new InMemoryHealthCareStore();
            var care = new HealthCareOrchestrator(store);
            var crown = new CareActivity
            {
                PersonName = "Tim",
                OccurredOn = new DateTime(2026, 6, 1),
                Kind = CareActivityKind.Dental,
                Description = "Crown"
            };
            var support = new CareActivity
            {
                PersonName = "Tim",
                OccurredOn = new DateTime(2026, 6, 1),
                Kind = CareActivityKind.Dental,
                Description = "Crown support"
            };
            care.SaveActivity(crown);
            care.SaveActivity(support);
            var transactionId = Guid.NewGuid();
            care.LinkPayment(crown.Id, transactionId, -586m, -586m);
            Assert.Throws<InvalidOperationException>(() => care.LinkPayment(support.Id, transactionId, -125.80m, -586m));

            var crownPayment = store.GetPayments().Single(payment => payment.ActivityId == crown.Id);
            care.UpdatePaymentAmount(crownPayment.Id, -460.20m, -586m);
            care.LinkPayment(support.Id, transactionId, -125.80m, -586m);
            Assert.Throws<InvalidOperationException>(() => care.UpdatePaymentAmount(crownPayment.Id, -500m, -586m));

            var payments = store.GetPayments().ToDictionary(payment => payment.ActivityId);
            Assert.That(payments[crown.Id].Amount, Is.EqualTo(-460.20m));
            Assert.That(payments[crown.Id].TransactionId, Is.EqualTo(transactionId));
            Assert.That(payments[support.Id].Amount, Is.EqualTo(-125.80m));
            Assert.That(payments[support.Id].TransactionId, Is.EqualTo(transactionId));
            Assert.Throws<InvalidOperationException>(() => care.UpdatePaymentAmount(crownPayment.Id, 0, -586m));
            Assert.That(store.GetPayments().Single(payment => payment.Id == crownPayment.Id).Amount, Is.EqualTo(-460.20m));
        }

        [Test]
        public void OverAppliedPayments_ChecksActivitiesInTheDateRange()
        {
            var store = new InMemoryHealthCareStore();
            var care = new HealthCareOrchestrator(store);
            var crown = new CareActivity
            {
                PersonName = "Tim",
                OccurredOn = new DateTime(2026, 6, 1),
                Kind = CareActivityKind.Dental,
                Description = "Crown"
            };
            var support = new CareActivity
            {
                PersonName = "Tim",
                OccurredOn = new DateTime(2026, 6, 1),
                Kind = CareActivityKind.Dental,
                Description = "Crown support"
            };
            var later = new CareActivity
            {
                PersonName = "Tim",
                OccurredOn = new DateTime(2026, 8, 1),
                Kind = CareActivityKind.Dental,
                Description = "Later visit"
            };
            care.SaveActivity(crown);
            care.SaveActivity(support);
            care.SaveActivity(later);
            var shared = Guid.NewGuid();
            var laterCharge = Guid.NewGuid();
            store.SavePayment(new CarePayment { ActivityId = crown.Id, TransactionId = shared, Amount = -400m });
            store.SavePayment(new CarePayment { ActivityId = support.Id, TransactionId = shared, Amount = -300m });
            store.SavePayment(new CarePayment { ActivityId = later.Id, TransactionId = laterCharge, Amount = -50m });
            var amounts = new Dictionary<Guid, decimal> { [shared] = -586m, [laterCharge] = -40m };

            var june = care.OverAppliedPayments(new DateTime(2026, 6, 1), new DateTime(2026, 6, 30), id => amounts.GetValueOrDefault(id));
            Assert.That(june, Has.Count.EqualTo(1));
            Assert.That(june[0].TransactionAmount, Is.EqualTo(-586m));
            Assert.That(june[0].Applied, Is.EqualTo(-700m));
            Assert.That(june[0].Activities, Is.EqualTo(new[]
            {
                $"Tim Crown ({new DateTime(2026, 6, 1):d})",
                $"Tim Crown support ({new DateTime(2026, 6, 1):d})"
            }));

            var may = care.OverAppliedPayments(new DateTime(2026, 5, 1), new DateTime(2026, 5, 31), id => amounts[id]);
            Assert.That(may, Is.Empty);

            store.DeletePayment(store.GetPayments().Single(payment => payment.ActivityId == support.Id).Id);
            store.SavePayment(new CarePayment { ActivityId = support.Id, TransactionId = shared, Amount = -186m });
            var fitted = care.OverAppliedPayments(new DateTime(2026, 6, 1), new DateTime(2026, 6, 30), id => amounts[id]);
            Assert.That(fitted, Is.Empty);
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
                Assert.That(updated.PatientResponsibility, Is.EqualTo(-160m));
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
                var asked = new DateTime(2026, 6, 15);
                var request = new CareReimbursementRequest
                {
                    ActivityId = activity.Id,
                    AccountId = Guid.NewGuid(),
                    Amount = 50m,
                    RequestedOn = asked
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
                Assert.That(again.GetRequests().Single().RequestedOn, Is.EqualTo(asked));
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
        public void SqliteStore_UsesTheSavedDateWhenARequestHadNoRequestDate()
        {
            var path = Path.Combine(Path.GetTempPath(), $"thms-care-{Guid.NewGuid():N}.db");
            var id = Guid.NewGuid();
            var activityId = Guid.NewGuid();
            var accountId = Guid.NewGuid();
            try
            {
                using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path}"))
                {
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = @"
                        CREATE TABLE CareReimbursementRequest (
                            Id TEXT PRIMARY KEY,
                            ActivityId TEXT NOT NULL,
                            AccountId TEXT NOT NULL,
                            Amount REAL NOT NULL,
                            TransactionId TEXT,
                            CreatedOn TEXT NOT NULL,
                            ModifiedOn TEXT NOT NULL
                        );
                        INSERT INTO CareReimbursementRequest (
                            Id, ActivityId, AccountId, Amount, TransactionId, CreatedOn, ModifiedOn)
                        VALUES (
                            @Id, @ActivityId, @AccountId, 40, NULL, '2026-02-03 15:00:00', '2026-02-03 15:00:00');";
                    cmd.Parameters.AddWithValue("@Id", id.ToString());
                    cmd.Parameters.AddWithValue("@ActivityId", activityId.ToString());
                    cmd.Parameters.AddWithValue("@AccountId", accountId.ToString());
                    cmd.ExecuteNonQuery();
                }

                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                var request = new SQLiteHealthCareStore(path).GetRequests().Single();
                Assert.That(request.Id, Is.EqualTo(id));
                Assert.That(request.Amount, Is.EqualTo(40m));
                Assert.That(request.RequestedOn, Is.EqualTo(new DateTime(2026, 2, 3)));
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        [Test]
        public void RequestSplit_FillsTheOpenedActivityBeforeTheOthers()
        {
            var crown = Guid.NewGuid();
            var visit = Guid.NewGuid();
            var later = Guid.NewGuid();
            var activities = new[]
            {
                new CareRequestSlice(crown, 100m),
                new CareRequestSlice(visit, 80m),
                new CareRequestSlice(later, 50m)
            };

            Assert.That(CareRequestSplit.Ceiling(activities, 100m), Is.EqualTo(230m));
            Assert.That(CareRequestSplit.Apply(activities, 100m), Is.EqualTo(new[] { (crown, 100m) }));
            Assert.That(CareRequestSplit.Apply(activities, 150m), Is.EqualTo(new[] { (crown, 100m), (visit, 50m) }));
            Assert.That(CareRequestSplit.Apply(activities, 230m), Is.EqualTo(new[]
            {
                (crown, 100m),
                (visit, 80m),
                (later, 50m)
            }));
        }

        [Test]
        public void Sites_SaveANameAndUrlAndComeBackByKind()
        {
            var care = new HealthCareOrchestrator(new InMemoryHealthCareStore());
            care.SaveSite(new CareSite { Kind = CareSiteKind.Provider, Name = "NLUC", Url = "https://example.com/provider" });
            care.SaveSite(new CareSite { Kind = CareSiteKind.Insurance, Name = "Cigna", Url = "https://www.cigna.com" });
            care.SaveSite(new CareSite { Kind = CareSiteKind.Savings, Name = "Fidelity HSA", Url = "https://www.fidelity.com" });

            var sites = care.Load().Sites;
            Assert.That(sites.Select(site => site.Name), Is.EqualTo(new[] { "Cigna", "Fidelity HSA", "NLUC" }));
            Assert.That(sites.Select(site => site.Kind), Is.EqualTo(new[]
            {
                CareSiteKind.Insurance, CareSiteKind.Savings, CareSiteKind.Provider
            }));
            Assert.That(sites.Single(site => site.Kind == CareSiteKind.Savings).Url, Is.EqualTo("https://www.fidelity.com"));

            var saved = sites.Single(site => site.Kind == CareSiteKind.Insurance);
            saved.Url = "https://my.cigna.com";
            care.SaveSite(saved);
            care.DeleteSite(sites.Single(site => site.Kind == CareSiteKind.Provider).Id);
            var again = care.Load().Sites;
            Assert.That(again.Select(site => site.Name), Is.EqualTo(new[] { "Cigna", "Fidelity HSA" }));
            Assert.That(again.Single(site => site.Name == "Cigna").Url, Is.EqualTo("https://my.cigna.com"));
            Assert.Throws<InvalidOperationException>(() => care.SaveSite(new CareSite { Name = "  " }));
        }

        [Test]
        public void AddClaim_StoresTheCostSignsOnTheActivity()
        {
            var store = new InMemoryHealthCareStore();
            var care = new HealthCareOrchestrator(store);
            var activity = Activity(true);
            care.SaveActivity(activity);

            var id = care.AddClaim(activity.Id, activity.OccurredOn, " Tim ", " Clinic ", "", 42m, -14m, 0m);

            var claim = store.GetClaim(id);
            Assert.That(claim, Is.Not.Null);
            Assert.That(claim!.ActivityId, Is.EqualTo(activity.Id));
            Assert.That(claim.Patient, Is.EqualTo("Tim"));
            Assert.That(claim.Provider, Is.EqualTo("Clinic"));
            Assert.That(claim.Status, Is.EqualTo("Processed"));
            Assert.That(claim.Billed, Is.EqualTo(-42m));
            Assert.That(claim.PlanPaid, Is.EqualTo(14m));
            Assert.That(claim.PatientResponsibility, Is.EqualTo(0m));
            Assert.That(care.Load().Claims.Single(item => item.Id == id).ActivityId, Is.EqualTo(activity.Id));
        }

        [Test]
        public void SqliteStore_RemembersASite()
        {
            var path = Path.Combine(Path.GetTempPath(), $"thms-care-{Guid.NewGuid():N}.db");
            try
            {
                var site = new CareSite { Kind = CareSiteKind.Savings, Name = "Fidelity HSA", Url = "https://www.fidelity.com" };
                var store = new SQLiteHealthCareStore(path);
                store.SaveSite(site);
                site.Name = "Tim HSA";
                store.SaveSite(site);

                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                var loaded = new SQLiteHealthCareStore(path).GetSites().Single();
                Assert.That(loaded.Id, Is.EqualTo(site.Id));
                Assert.That(loaded.Kind, Is.EqualTo(CareSiteKind.Savings));
                Assert.That(loaded.Name, Is.EqualTo("Tim HSA"));
                Assert.That(loaded.Url, Is.EqualTo("https://www.fidelity.com"));

                new SQLiteHealthCareStore(path).DeleteSite(site.Id);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                Assert.That(new SQLiteHealthCareStore(path).GetSites(), Is.Empty);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        [Test]
        public void SqliteStore_RemembersAClaimColumnMapForItsHeadings()
        {
            var path = Path.Combine(Path.GetTempPath(), $"thms-care-{Guid.NewGuid():N}.db");
            var headers = new[]
            {
                "Service Date", "Patient", "Provider", "Status", "Billed", "Not Allowed", "Plan Paid", "Patient Responsibility"
            };
            try
            {
                var map = CareClaimColumnMapping.Suggest(headers);
                new SQLiteHealthCareStore(path).SaveClaimColumnMap(map);

                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                var loaded = new SQLiteHealthCareStore(path).GetClaimColumnMap(map.HeaderKey);
                Assert.That(loaded, Is.Not.Null);
                Assert.That(loaded!.PlanPaidColumn, Is.EqualTo("Plan Paid"));
                Assert.That(loaded.PatientResponsibilityColumn, Is.EqualTo("Patient Responsibility"));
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

        private static CareActivity ReadyActivity(HealthCareOrchestrator care, InMemoryHealthCareStore store, string description, decimal amount)
        {
            var activity = Activity(expectsClaim: true);
            activity.Description = description;
            care.SaveActivity(activity);
            store.SaveClaim(Claim(activity, -amount));
            care.LinkPayment(activity.Id, Guid.NewGuid(), -amount, -amount);
            return activity;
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
