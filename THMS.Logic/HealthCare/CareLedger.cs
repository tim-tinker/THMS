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
            IReadOnlyList<CareReimbursementRequest> requests,
            IReadOnlyList<CareSite>? sites = null)
        {
            var queues = activities.ToDictionary(
                activity => activity.Id,
                activity => Evaluate(activity, claims, payments, uncovered, requests));

            var activityRows = activities
                .OrderBy(activity => activity.OccurredOn)
                .ThenBy(activity => activity.PersonName, StringComparer.OrdinalIgnoreCase)
                .Select(activity => ToRow(activity, claims, payments, uncovered, queues[activity.Id]))
                .ToList();
            var history = HistoryWork(activities, queues);
            var historyIds = history.Select(row => row.ActivityId).ToHashSet();
            return new HealthCareScreen
            {
                Years = YearRows(activityRows, claims),
                Activities = activityRows,
                Claims = claims.OrderBy(claim => claim.ServiceDate).ThenBy(claim => claim.Provider).ToList(),
                Payments = payments.ToList(),
                Uncovered = uncovered.ToList(),
                Queue = queues.Values
                    .SelectMany(rows => rows)
                    .OrderBy(row => Rank(row.Kind))
                    .ThenBy(row => row.Date)
                    .ThenBy(row => row.Person, StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                QueueActivities = QueueWork(activities, queues),
                HistoryYears = YearRows(activityRows.Where(row => historyIds.Contains(row.Id)).ToList(), claims),
                History = history,
                Sites = sites?.ToList() ?? []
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
            // Payments and claim costs use the register's sign: money you paid out is negative,
            // and a provider refund is positive. The queue speaks in the positive amount you can act on.
            var spent = Outflow(paid);
            var owed = Outflow(responsibility);
            var uncoveredCost = Outflow(uncoveredSum);
            var mine = requests.Where(request => request.ActivityId == activity.Id).OrderBy(request => request.CreatedOn).ToList();
            var rows = new List<CareQueueRow>();

            decimal pool;
            if (!activity.ExpectsClaim)
            {
                pool = spent;
            }
            else
            {
                // The uncovered line is known before the insurer's share. Pay it from the linked
                // payments first so a special lens can be reimbursed while the claim is still out.
                var uncoveredReady = Math.Min(spent, uncoveredCost);
                var paidAfterUncovered = Cents(spent - uncoveredReady);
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
                    claimReady = Math.Min(paidAfterUncovered, owed);
                    var unpaid = Cents(owed - claimReady);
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
                rows.Add(Row(activity, CareQueueKind.ReadyToReimburse, ready, ReadyNote(activity, linked.Count, uncoveredCost, owed)));

            foreach (var request in mine)
            {
                var reconciled = request.TransactionId is Guid;
                rows.Add(new CareQueueRow
                {
                    ActivityId = activity.Id,
                    RequestId = request.Id,
                    AccountId = request.AccountId,
                    TransactionId = request.TransactionId,
                    Kind = reconciled ? CareQueueKind.Reconciled : CareQueueKind.Requested,
                    Date = activity.OccurredOn,
                    RequestedOn = request.RequestedOn == default ? null : request.RequestedOn,
                    Person = activity.PersonName,
                    Description = activity.Description,
                    Amount = request.Amount,
                    Notes = reconciled
                        ? "Reconciled with the deposit."
                        : "Requested from this account. Reconcile it with the deposit."
                });
            }

            return rows;
        }

        public static IReadOnlyList<CareReimbursementRecord> Deposits(
            IReadOnlyList<CareActivity> activities,
            IReadOnlyList<CareClaim> claims,
            IReadOnlyList<CarePayment> payments,
            IReadOnlyList<CareUncoveredExpense> uncovered,
            IReadOnlyList<CareReimbursementRequest> requests,
            Func<Guid, CareDeposit?> deposit)
        {
            var byActivity = activities.ToDictionary(activity => activity.Id);
            var totals = activities.ToDictionary(
                activity => activity.Id,
                activity => ActivityAmount(Evaluate(activity, claims, payments, uncovered, requests)));
            return requests
                .Where(request => request.TransactionId is Guid)
                .GroupBy(request => request.TransactionId!.Value)
                .Select(group =>
                {
                    var known = deposit(group.Key);
                    var assigned = Cents(group.Sum(request => request.Amount));
                    var received = known is CareDeposit money ? Cents(money.Amount) : 0m;
                    var lines = group
                        .Select(request =>
                        {
                            byActivity.TryGetValue(request.ActivityId, out var activity);
                            var share = Cents(request.Amount);
                            return new CareReimbursementActivity
                            {
                                RequestId = request.Id,
                                ActivityId = request.ActivityId,
                                Date = activity?.OccurredOn ?? default,
                                Person = activity?.PersonName ?? "",
                                Description = activity?.Description ?? "",
                                Assigned = share,
                                Total = totals.TryGetValue(request.ActivityId, out var total) && total > 0 ? total : share
                            };
                        })
                        .OrderBy(line => line.Date)
                        .ThenBy(line => line.Person, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(line => line.Description, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    return new CareReimbursementRecord
                    {
                        TransactionId = group.Key,
                        Date = known?.Date,
                        Account = known?.Account ?? "",
                        TargetAccountId = group.Select(request => request.AccountId).FirstOrDefault(id => id != Guid.Empty),
                        Received = received,
                        Assigned = assigned,
                        Unaccounted = Cents(received - assigned),
                        Activities = lines
                    };
                })
                .OrderBy(record => record.Date ?? DateTime.MaxValue)
                .ThenBy(record => record.Account, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static List<CareYearRow> YearRows(IReadOnlyList<CareActivityRow> activities, IReadOnlyList<CareClaim> claims)
        {
            return activities
                .GroupBy(activity => activity.Date.Year)
                .OrderBy(group => group.Key)
                .Select(group =>
                {
                    var ids = group.Select(activity => activity.Id).ToHashSet();
                    var linked = claims.Where(claim => claim.ActivityId is Guid id && ids.Contains(id)).ToList();
                    return new CareYearRow
                    {
                        Year = group.Key,
                        Activities = group.Count(),
                        Billed = Cents(linked.Sum(claim => claim.Billed)),
                        PlanPaid = Cents(linked.Sum(claim => claim.PlanPaid)),
                        PatientResponsibility = Cents(linked.Sum(claim => claim.PatientResponsibility)),
                        Paid = Cents(group.Sum(activity => activity.Paid)),
                        Uncovered = Cents(group.Sum(activity => activity.Uncovered))
                    };
                })
                .ToList();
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
                Cost = Cents(claims.Where(claim => claim.ActivityId == activity.Id).Sum(claim => claim.PatientResponsibility)),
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
                .GroupBy(row => row.Kind)
                .Select(group => Phrase(group.First()))
                .ToList();
            if (open.Count > 0)
                return JoinStatus(open);
            if (queue.Any(row => row.Kind == CareQueueKind.Reconciled))
                return "Reconciled";

            var responsibility = claims.Where(claim => claim.ActivityId == activity.Id).Sum(claim => claim.PatientResponsibility);
            var uncoveredSum = uncovered.Where(item => item.ActivityId == activity.Id).Sum(item => item.Amount);
            if (activity.ExpectsClaim && claims.Any(claim => claim.ActivityId == activity.Id) && responsibility == 0 && uncoveredSum == 0)
                return "Nothing to reimburse";
            return "No payment yet";
        }

        private static List<CareQueueActivity> QueueWork(
            IReadOnlyList<CareActivity> activities,
            IReadOnlyDictionary<Guid, IReadOnlyList<CareQueueRow>> queues) =>
            activities
                .Select(activity => (activity, rows: queues[activity.Id]))
                .Where(item => item.rows.Count > 0 && !IsComplete(item.rows))
                .OrderBy(item => WorkRank(item.rows))
                .ThenBy(item => item.activity.OccurredOn)
                .ThenBy(item => item.activity.PersonName, StringComparer.OrdinalIgnoreCase)
                .Select(item => ToQueueActivity(item.rows)!)
                .ToList();

        private static List<CareQueueActivity> HistoryWork(
            IReadOnlyList<CareActivity> activities,
            IReadOnlyDictionary<Guid, IReadOnlyList<CareQueueRow>> queues) =>
            activities
                .Select(activity => queues[activity.Id])
                .Where(IsComplete)
                .Select(rows => ToQueueActivity(rows)!)
                .OrderBy(row => row.Date)
                .ThenBy(row => row.Person, StringComparer.OrdinalIgnoreCase)
                .ToList();

        private static bool IsComplete(IReadOnlyList<CareQueueRow> rows) =>
            rows.Count > 0 && rows.All(row => row.Kind == CareQueueKind.Reconciled);

        private static int WorkRank(IReadOnlyList<CareQueueRow> rows)
        {
            if (rows.Any(row => row.Kind == CareQueueKind.ReadyToReimburse))
                return 0;
            if (rows.Any(row => row.Kind == CareQueueKind.ProviderRefund))
                return 1;
            if (rows.Any(row => row.Kind == CareQueueKind.Requested))
                return 2;
            if (rows.Any(row => row.Kind == CareQueueKind.ClaimWaitingForPayment))
                return 3;
            if (rows.Any(row => row.Kind == CareQueueKind.PaidWaitingForClaim))
                return 4;
            return 5;
        }

        private static CareQueueActivity? ToQueueActivity(IReadOnlyList<CareQueueRow> rows)
        {
            if (rows.Count == 0)
                return null;
            var first = rows[0];
            var requests = rows
                .Where(row => row.Kind is CareQueueKind.Requested or CareQueueKind.Reconciled)
                .ToList();
            var ready = Cents(rows.Where(row => row.Kind == CareQueueKind.ReadyToReimburse).Sum(row => row.Amount));
            var open = Cents(requests.Where(row => row.Kind == CareQueueKind.Requested).Sum(row => row.Amount));
            var completed = Cents(requests.Where(row => row.Kind == CareQueueKind.Reconciled).Sum(row => row.Amount));
            var parts = rows
                .Where(row => row.Kind is not CareQueueKind.Requested and not CareQueueKind.Reconciled)
                .Select(row => row.Kind == CareQueueKind.ProviderRefund ? $"Provider refund {row.Amount:C2}" : row.Status)
                .ToList();
            if (open > 0)
                parts.Add($"Requested {open:C2}");
            if (completed > 0)
                parts.Add($"Request for {completed:C2} completed");
            return new CareQueueActivity
            {
                ActivityId = first.ActivityId,
                Date = first.Date,
                Person = first.Person,
                Description = first.Description,
                Amount = ActivityAmount(rows),
                Ready = ready,
                Refund = Cents(rows.Where(row => row.Kind == CareQueueKind.ProviderRefund).Sum(row => row.Amount)),
                Status = JoinStatus(parts),
                Requests = requests
            };
        }

        private static decimal ActivityAmount(IReadOnlyList<CareQueueRow> rows)
        {
            var ready = Cents(rows.Where(row => row.Kind == CareQueueKind.ReadyToReimburse).Sum(row => row.Amount));
            var requested = Cents(rows.Where(row => row.Kind is CareQueueKind.Requested or CareQueueKind.Reconciled).Sum(row => row.Amount));
            var amount = Cents(ready + requested);
            if (amount == 0)
                amount = Cents(rows.Where(row => row.Kind is not CareQueueKind.Requested and not CareQueueKind.Reconciled).Sum(row => row.Amount));
            return amount;
        }

        private static string JoinStatus(List<string> parts)
        {
            var refund = parts.FirstOrDefault(part => part.StartsWith("Provider refund ", StringComparison.Ordinal));
            if (refund is null)
                return string.Join(", ", parts);
            var rest = parts.Where(part => part != refund).ToList();
            return rest.Count == 0 ? refund + "." : refund + ". " + string.Join(", ", rest) + ".";
        }

        private static string Phrase(CareQueueRow row) =>
            row.Kind == CareQueueKind.ProviderRefund
                ? $"Provider refund {row.Amount:C2}"
                : row.Status;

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

        private static decimal Outflow(decimal signed) => signed < 0 ? -signed : 0m;

        private static decimal Cents(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}
