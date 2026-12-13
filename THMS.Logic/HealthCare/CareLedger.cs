using THMS.Domain.HealthCare;
using THMS.Logic.ViewModels.HealthCare;

namespace THMS.Logic.HealthCare
{
    public static class CareLedger
    {
        public static HealthCareScreen Compose(
            IReadOnlyList<CareActivity> activities,
            IReadOnlyList<CareClaim> claims,
            IReadOnlyList<CarePayment> payments,
            IReadOnlyList<CareUncoveredExpense> uncovered,
            IReadOnlyList<CareReimbursementRequest> requests)
        {
            var queues = activities.ToDictionary(
                activity => activity.Id,
                activity => Evaluate(activity, claims, payments, uncovered, requests));

            return new HealthCareScreen
            {
                Activities = activities
                    .OrderBy(activity => activity.OccurredOn)
                    .ThenBy(activity => activity.PersonName, StringComparer.OrdinalIgnoreCase)
                    .Select(activity => ToRow(activity, claims, payments, uncovered, queues[activity.Id]))
                    .ToList(),
                Claims = claims.OrderBy(claim => claim.ServiceDate).ThenBy(claim => claim.Provider).ToList(),
                Payments = payments.ToList(),
                Uncovered = uncovered.ToList(),
                Queue = queues.Values
                    .SelectMany(rows => rows)
                    .OrderBy(row => Rank(row.Kind))
                    .ThenBy(row => row.Date)
                    .ThenBy(row => row.Person, StringComparer.OrdinalIgnoreCase)
                    .ToList()
            };
        }

        public static IReadOnlyList<CareQueueRow> Evaluate(
            CareActivity activity,
            IEnumerable<CareClaim> claims,
            IEnumerable<CarePayment> payments,
            IEnumerable<CareUncoveredExpense> uncovered,
            IEnumerable<CareReimbursementRequest> requests)
        {
            var linked = claims.Where(claim => claim.ActivityId == activity.Id).ToList();
            var paid = Cents(payments.Where(payment => payment.ActivityId == activity.Id).Sum(payment => payment.Amount));
            var responsibility = Cents(linked.Sum(claim => claim.PatientResponsibility));
            var uncoveredSum = Cents(uncovered.Where(item => item.ActivityId == activity.Id).Sum(item => item.Amount));
            var mine = requests.Where(request => request.ActivityId == activity.Id).OrderBy(request => request.CreatedOn).ToList();
            var rows = new List<CareQueueRow>();

            decimal pool;
            if (!activity.ExpectsClaim)
            {
                pool = paid;
            }
            else
            {
                // The uncovered line is known before the insurer's share. Pay it from the linked
                // payments first so a special lens can be reimbursed while the claim is still out.
                var uncoveredReady = Math.Min(paid, uncoveredSum);
                var paidAfterUncovered = Cents(paid - uncoveredReady);
                decimal claimReady = 0;
                if (linked.Count == 0)
                {
                    if (paidAfterUncovered > 0)
                    {
                        rows.Add(Row(activity, CareQueueKind.PaidWaitingForClaim, paidAfterUncovered,
                            "Payment is linked. The claim is still expected."));
                    }
                }
                else
                {
                    claimReady = Math.Min(paidAfterUncovered, responsibility);
                    var unpaid = Cents(responsibility - claimReady);
                    var refund = Cents(paidAfterUncovered - claimReady);
                    if (unpaid > 0)
                    {
                        rows.Add(Row(activity, CareQueueKind.ClaimWaitingForPayment, unpaid,
                            claimReady > 0
                                ? "Part of the patient responsibility is still unpaid."
                                : "Claim is attached. The card payment does not cover it yet."));
                    }

                    if (refund > 0)
                    {
                        rows.Add(Row(activity, CareQueueKind.ProviderRefund, refund,
                            "Paid more than the patient responsibility and uncovered expenses."));
                    }
                }

                pool = Cents(uncoveredReady + claimReady);
            }

            var ready = Cents(pool - mine.Sum(request => request.Amount));
            if (ready > 0)
                rows.Add(Row(activity, CareQueueKind.ReadyToReimburse, ready, ReadyNote(activity, linked.Count, uncoveredSum, responsibility)));

            foreach (var request in mine)
            {
                var reconciled = request.TransactionId is Guid;
                rows.Add(new CareQueueRow
                {
                    ActivityId = activity.Id,
                    RequestId = request.Id,
                    AccountId = request.AccountId,
                    Kind = reconciled ? CareQueueKind.Reconciled : CareQueueKind.Requested,
                    Date = activity.OccurredOn,
                    Person = activity.PersonName,
                    Description = activity.Description,
                    Amount = request.Amount,
                    Notes = reconciled
                        ? "Reconciled with a withdrawal from this account."
                        : "Requested from this account. Reconcile it with the withdrawal."
                });
            }

            return rows;
        }

        private static CareActivityRow ToRow(
            CareActivity activity,
            IReadOnlyList<CareClaim> claims,
            IReadOnlyList<CarePayment> payments,
            IReadOnlyList<CareUncoveredExpense> uncovered,
            IReadOnlyList<CareQueueRow> queue)
        {
            var linked = claims.Count(claim => claim.ActivityId == activity.Id);
            return new CareActivityRow
            {
                Id = activity.Id,
                Date = activity.OccurredOn,
                Person = activity.PersonName,
                Kind = activity.Kind.ToString(),
                Description = activity.Description,
                Claims = activity.ExpectsClaim ? linked.ToString() : "None expected",
                ExpectsClaim = activity.ExpectsClaim,
                Paid = Cents(payments.Where(payment => payment.ActivityId == activity.Id).Sum(payment => payment.Amount)),
                Uncovered = Cents(uncovered.Where(item => item.ActivityId == activity.Id).Sum(item => item.Amount)),
                Status = Status(activity, queue, claims, uncovered)
            };
        }

        private static string Status(
            CareActivity activity,
            IReadOnlyList<CareQueueRow> queue,
            IReadOnlyList<CareClaim> claims,
            IReadOnlyList<CareUncoveredExpense> uncovered)
        {
            var open = queue
                .Where(row => row.Kind != CareQueueKind.Reconciled)
                .Select(row => row.Status)
                .Distinct()
                .ToList();
            if (open.Count > 0)
                return string.Join(", ", open);
            if (queue.Any(row => row.Kind == CareQueueKind.Reconciled))
                return "Reconciled";

            var responsibility = claims.Where(claim => claim.ActivityId == activity.Id).Sum(claim => claim.PatientResponsibility);
            var uncoveredSum = uncovered.Where(item => item.ActivityId == activity.Id).Sum(item => item.Amount);
            if (activity.ExpectsClaim && claims.Any(claim => claim.ActivityId == activity.Id) && responsibility == 0 && uncoveredSum == 0)
                return "Nothing to reimburse";
            return "No payment yet";
        }

        private static string ReadyNote(CareActivity activity, int claimCount, decimal uncovered, decimal responsibility)
        {
            if (!activity.ExpectsClaim)
                return "No claim expected. The linked payment is the expense.";
            if (claimCount == 0)
                return "Uncovered expense covered by the linked payment.";
            if (uncovered > 0 && responsibility > 0)
                return "Patient responsibility plus uncovered expenses, limited to what you have paid.";
            if (uncovered > 0)
                return "Uncovered expense covered by the linked payment.";
            return "Patient responsibility, limited to what you have paid.";
        }

        private static CareQueueRow Row(CareActivity activity, CareQueueKind kind, decimal amount, string notes) => new()
        {
            ActivityId = activity.Id,
            Kind = kind,
            Date = activity.OccurredOn,
            Person = activity.PersonName,
            Description = activity.Description,
            Amount = amount,
            Notes = notes
        };

        private static int Rank(CareQueueKind kind) => kind switch
        {
            CareQueueKind.PaidWaitingForClaim => 0,
            CareQueueKind.ClaimWaitingForPayment => 1,
            CareQueueKind.ReadyToReimburse => 2,
            CareQueueKind.Requested => 3,
            CareQueueKind.Reconciled => 4,
            CareQueueKind.ProviderRefund => 5,
            _ => 6
        };

        private static decimal Cents(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}
