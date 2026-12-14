using THMS.Domain.HealthCare;

namespace THMS.Logic.HealthCare
{
    public sealed class CareOverAppliedPayment
    {
        public Guid TransactionId { get; init; }
        public decimal TransactionAmount { get; init; }
        public decimal Applied { get; init; }
        public IReadOnlyList<string> Activities { get; init; } = [];
    }

    public static class CarePaymentAllocation
    {
        public static decimal Cents(decimal value) =>
            decimal.Round(value, 2, MidpointRounding.AwayFromZero);

        public static decimal Remaining(decimal transactionAmount, decimal appliedByOthers) =>
            Cents(Cents(transactionAmount) - Cents(appliedByOthers));

        public static decimal Spendable(decimal transactionAmount, decimal appliedByOthers)
        {
            var remaining = Remaining(transactionAmount, appliedByOthers);
            transactionAmount = Cents(transactionAmount);
            if (transactionAmount < 0)
                return remaining < 0 ? remaining : 0;
            if (transactionAmount > 0)
                return remaining > 0 ? remaining : 0;
            return 0;
        }

        public static bool TryRange(
            decimal transactionAmount,
            decimal appliedByOthers,
            out decimal minimum,
            out decimal maximum,
            out decimal remaining)
        {
            transactionAmount = Cents(transactionAmount);
            remaining = Remaining(transactionAmount, appliedByOthers);
            if (transactionAmount < 0 && remaining <= -0.01m)
            {
                minimum = remaining;
                maximum = -0.01m;
                return true;
            }

            if (transactionAmount > 0 && remaining >= 0.01m)
            {
                minimum = 0.01m;
                maximum = remaining;
                return true;
            }

            minimum = 0;
            maximum = 0;
            return false;
        }

        public static bool Fits(decimal amount, decimal transactionAmount, decimal appliedByOthers)
        {
            amount = Cents(amount);
            if (amount == 0 || !TryRange(transactionAmount, appliedByOthers, out var minimum, out var maximum, out _))
                return false;
            return amount >= minimum && amount <= maximum;
        }

        public static bool Exceeds(decimal applied, decimal transactionAmount)
        {
            applied = Cents(applied);
            transactionAmount = Cents(transactionAmount);
            if (transactionAmount < 0)
                return applied < transactionAmount;
            if (transactionAmount > 0)
                return applied > transactionAmount;
            return applied != 0;
        }
    }
}
