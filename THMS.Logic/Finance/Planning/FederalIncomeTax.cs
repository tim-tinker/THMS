using THMS.Domain.Finance.Planning;

namespace THMS.Logic.Finance.Planning
{
    public static class FederalIncomeTax
    {
        public static decimal Tax(decimal taxableIncome, IReadOnlyList<FederalTaxBracket> brackets)
        {
            ArgumentNullException.ThrowIfNull(brackets);
            if (taxableIncome <= 0m || brackets.Count == 0)
                return 0m;

            decimal tax = 0m;
            decimal floor = 0m;
            foreach (var bracket in brackets)
            {
                var top = taxableIncome < bracket.UpTo ? taxableIncome : bracket.UpTo;
                if (top > floor)
                    tax += (top - floor) * bracket.Rate;
                if (taxableIncome <= bracket.UpTo)
                    break;
                floor = bracket.UpTo;
            }

            return Money(tax);
        }

        /// <summary>
        /// Step 2 of Form W-4 uses the same rates on brackets half as wide.
        /// </summary>
        public static IReadOnlyList<FederalTaxBracket> HalfWidths(IReadOnlyList<FederalTaxBracket> brackets)
        {
            ArgumentNullException.ThrowIfNull(brackets);
            var halved = new List<FederalTaxBracket>(brackets.Count);
            decimal previous = 0m;
            decimal halfTop = 0m;
            foreach (var bracket in brackets)
            {
                if (bracket.UpTo == decimal.MaxValue)
                {
                    halved.Add(new FederalTaxBracket(decimal.MaxValue, bracket.Rate));
                    break;
                }

                halfTop += (bracket.UpTo - previous) / 2m;
                halved.Add(new FederalTaxBracket(halfTop, bracket.Rate));
                previous = bracket.UpTo;
            }

            return halved;
        }

        public static decimal Money(decimal amount) =>
            decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    }
}
