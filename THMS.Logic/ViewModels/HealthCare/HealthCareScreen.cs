using THMS.Domain.HealthCare;

namespace THMS.Logic.ViewModels.HealthCare
{
    public enum CareQueueKind
    {
        PaidWaitingForClaim,
        ClaimWaitingForPayment,
        ReadyToReimburse,
        Requested,
        Reconciled,
        ProviderRefund
    }

    public sealed class CareYearRow
    {
        public int Year { get; init; }
        public int Activities { get; init; }
        public decimal Billed { get; init; }
        public decimal PlanPaid { get; init; }
        public decimal PatientResponsibility { get; init; }
        public decimal Paid { get; init; }
        public decimal Uncovered { get; init; }
    }

    public sealed class CareActivityRow
    {
        public Guid Id { get; init; }
        public DateTime Date { get; init; }
        public string Person { get; init; } = "";
        public string Kind { get; init; } = "";
        public string Description { get; init; } = "";
        public string Claims { get; init; } = "";
        public bool ExpectsClaim { get; init; } = true;
        public decimal Cost { get; init; }
        public decimal Paid { get; init; }
        public decimal Uncovered { get; init; }
        public string Status { get; init; } = "";
    }

    public sealed class CareQueueRow
    {
        public Guid ActivityId { get; init; }
        public Guid? RequestId { get; init; }
        public Guid? AccountId { get; set; }
        public CareQueueKind Kind { get; init; }
        public DateTime Date { get; init; }
        public DateTime? RequestedOn { get; init; }
        public DateTime? DepositOn { get; set; }
        public Guid? TransactionId { get; init; }
        public string Person { get; init; } = "";
        public string Description { get; init; } = "";
        public decimal Amount { get; init; }
        public string Account { get; set; } = "";
        public string Notes { get; init; } = "";

        public string Status => Kind switch
        {
            CareQueueKind.PaidWaitingForClaim => "Paid, waiting for a claim",
            CareQueueKind.ClaimWaitingForPayment => "Claim, waiting for payment",
            CareQueueKind.ReadyToReimburse => "Ready to reimburse",
            CareQueueKind.Requested => "Requested",
            CareQueueKind.Reconciled => "Reconciled",
            CareQueueKind.ProviderRefund => "Provider refund",
            _ => ""
        };
    }

    public sealed class CareQueueActivity
    {
        public Guid ActivityId { get; init; }
        public DateTime Date { get; init; }
        public string Person { get; init; } = "";
        public string Description { get; init; } = "";
        public decimal Amount { get; init; }
        public decimal Ready { get; init; }
        public decimal Refund { get; init; }
        public string Status { get; init; } = "";
        public IReadOnlyList<CareQueueRow> Requests { get; init; } = [];
    }

    public sealed record CareDeposit(DateTime Date, string Account, decimal Amount);

    public sealed class CareReimbursementRecord
    {
        public Guid TransactionId { get; init; }
        public DateTime? Date { get; init; }
        public string Account { get; set; } = "";
        public Guid TargetAccountId { get; init; }
        public string TargetAccount { get; set; } = "";
        public decimal Received { get; init; }
        public decimal Assigned { get; init; }
        public decimal Unaccounted { get; init; }
        public IReadOnlyList<CareReimbursementActivity> Activities { get; init; } = [];
    }

    public sealed class CareReimbursementActivity
    {
        public Guid RequestId { get; init; }
        public Guid ActivityId { get; init; }
        public DateTime Date { get; init; }
        public decimal Assigned { get; init; }
        public decimal Total { get; init; }
        public string Person { get; init; } = "";
        public string Description { get; init; } = "";
    }

    public sealed class HealthCareScreen
    {
        public static HealthCareScreen Empty { get; } = new();

        public IReadOnlyList<CareYearRow> Years { get; init; } = [];
        public IReadOnlyList<CareActivityRow> Activities { get; init; } = [];
        public IReadOnlyList<CareClaim> Claims { get; init; } = [];
        public IReadOnlyList<CarePayment> Payments { get; init; } = [];
        public IReadOnlyList<CareUncoveredExpense> Uncovered { get; init; } = [];
        public IReadOnlyList<CareQueueRow> Queue { get; init; } = [];
        public IReadOnlyList<CareQueueActivity> QueueActivities { get; init; } = [];
        public IReadOnlyList<CareYearRow> HistoryYears { get; init; } = [];
        public IReadOnlyList<CareQueueActivity> History { get; init; } = [];
        public IReadOnlyList<CareSite> Sites { get; init; } = [];
    }
}
