using THMS.Logic.HealthCare;

namespace THMS.UI.WinForms.Controls
{
    internal static class CareAmountLimit
    {
        public static bool Apply(
            NumericUpDown amount,
            decimal? transactionAmount,
            decimal appliedByOthers,
            decimal current,
            out string note)
        {
            amount.Minimum = -1_000_000m;
            amount.Maximum = 1_000_000m;
            amount.Enabled = true;
            if (transactionAmount is not decimal charge)
            {
                amount.Value = Math.Clamp(current, amount.Minimum, amount.Maximum);
                note = "The charge is not in the register, so the leftover cannot be calculated.";
                return amount.Value != 0;
            }

            if (!CarePaymentAllocation.TryRange(charge, appliedByOthers, out var minimum, out var maximum, out var remaining))
            {
                amount.Value = 0;
                amount.Enabled = false;
                note = "Nothing left to apply. Other activities already use this charge.";
                return false;
            }

            var starting = CarePaymentAllocation.Cents(current);
            var outside = starting < minimum || starting > maximum || starting == 0;
            if (outside)
                starting = charge < 0 ? minimum : maximum;
            amount.Value = Math.Clamp(starting, amount.Minimum, amount.Maximum);
            amount.Minimum = minimum;
            amount.Maximum = maximum;
            note = outside
                ? $"Left to apply {remaining:c2}. The amount is limited to that."
                : $"Left to apply {remaining:c2}.";
            return true;
        }
    }
}
