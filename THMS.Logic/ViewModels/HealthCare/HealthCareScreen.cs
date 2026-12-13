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

    public sealed class CareActivityRow
    {
        public Guid Id { get; init; }
        public DateTime Date { get; init; }
        public string Person { get; init; } = "";
        public string Kind { get; init; } = "";
        public string Description { get; init; } = "";
        public string Claims { get; init; } = "";
        public bool ExpectsClaim { get; init; } = true;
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

    public sealed class HealthCareScreen
    {
        public static HealthCareScreen Empty { get; } = new();

        public IReadOnlyList<CareActivityRow> Activities { get; init; } = [];
        public IReadOnlyList<CareClaim> Claims { get; init; } = [];
        public IReadOnlyList<CarePayment> Payments { get; init; } = [];
        public IReadOnlyList<CareUncoveredExpense> Uncovered { get; init; } = [];
        public IReadOnlyList<CareQueueRow> Queue { get; init; } = [];
    }
}
