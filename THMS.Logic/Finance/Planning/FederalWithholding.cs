using THMS.Domain.Finance.Planning;

namespace THMS.Logic.Finance.Planning
{
    /// <summary>
    /// Publication 15-T Worksheet 1A for a 2020 or later Form W-4.
    /// Payroll annualizes the taxable wages on the check, adds Step 4(a), subtracts Step 4(b),
    /// and subtracts a standard deduction. The published percentage tables are the ordinary
    /// brackets shifted by that deduction, so the tax is the same as taxing wages after the
    /// full standard deduction. Step 2 checked uses half the deduction and brackets half as wide.
    /// Step 3 is subtracted and Step 4(c) is added on each check.
    /// </summary>
    public static class FederalWithholding
    {
        public static decimal TentativeAnnual(decimal annualWages, FederalTaxYear year, W4Election election)
        {
            ArgumentNullException.ThrowIfNull(year);
            ArgumentNullException.ThrowIfNull(election);
            var deduction = election.MultipleJobs
                ? year.WithholdingStandardDeduction(election.FilingStatus) / 2m
                : year.WithholdingStandardDeduction(election.FilingStatus);
            var brackets = election.MultipleJobs
                ? FederalIncomeTax.HalfWidths(year.WithholdingBrackets(election.FilingStatus))
                : year.WithholdingBrackets(election.FilingStatus);
            var taxable = annualWages + election.OtherIncome - election.Deductions - deduction;
            return FederalIncomeTax.Tax(taxable, brackets);
        }

        public static decimal PerPeriod(decimal annualWages, int periods, FederalTaxYear year, W4Election election)
        {
            if (periods <= 0)
                return 0m;

            var afterCredits = Math.Max(0m, TentativeAnnual(annualWages, year, election) - NonNegative(election.Credits));
            return FederalIncomeTax.Money(afterCredits / periods + NonNegative(election.ExtraWithholding));
        }

        private static decimal NonNegative(decimal amount) => amount < 0m ? 0m : amount;
    }
}
