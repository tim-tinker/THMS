namespace THMS.Domain.Finance.Planning
{
    /// <summary>
    /// Ordinary federal income-tax parameters for one year.
    /// The tax standard deduction is the amount on the return.
    /// The withholding deduction is the amount Publication 15-T builds into payroll.
    /// For 2025 those differ: the return uses the higher standard deduction, and the
    /// withholding tables were built from the earlier amounts.
    /// </summary>
    public sealed class FederalTaxYear
    {
        private FederalTaxYear(int year)
        {
            Year = year;
        }

        public int Year { get; }
        public decimal JointStandardDeduction { get; private init; }
        public decimal SingleStandardDeduction { get; private init; }
        public decimal HeadStandardDeduction { get; private init; }
        public decimal JointWithholdingDeduction { get; private init; }
        public decimal SingleWithholdingDeduction { get; private init; }
        public decimal HeadWithholdingDeduction { get; private init; }
        public decimal AdditionalAgedOrBlind { get; private init; }
        public decimal AdditionalAgedOrBlindUnmarried { get; private init; }
        public IReadOnlyList<FederalTaxBracket> JointBrackets { get; private init; } = [];
        public IReadOnlyList<FederalTaxBracket> SingleBrackets { get; private init; } = [];
        public IReadOnlyList<FederalTaxBracket> SeparateBrackets { get; private init; } = [];
        public IReadOnlyList<FederalTaxBracket> HeadBrackets { get; private init; } = [];

        public static FederalTaxYear? For(int year) => year switch
        {
            2025 => Year2025(),
            2026 => Year2026(),
            _ => null
        };

        public decimal StandardDeduction(FilingStatus status) => status switch
        {
            FilingStatus.MarriedFilingJointly => JointStandardDeduction,
            FilingStatus.HeadOfHousehold => HeadStandardDeduction,
            _ => SingleStandardDeduction
        };

        public decimal WithholdingStandardDeduction(FilingStatus status) => status switch
        {
            FilingStatus.MarriedFilingJointly => JointWithholdingDeduction,
            FilingStatus.HeadOfHousehold => HeadWithholdingDeduction,
            _ => SingleWithholdingDeduction
        };

        public IReadOnlyList<FederalTaxBracket> Brackets(FilingStatus status) => status switch
        {
            FilingStatus.MarriedFilingJointly => JointBrackets,
            FilingStatus.MarriedFilingSeparately => SeparateBrackets,
            FilingStatus.HeadOfHousehold => HeadBrackets,
            _ => SingleBrackets
        };

        /// <summary>
        /// Publication 15-T uses one Single or Married Filing Separately withholding schedule.
        /// </summary>
        public IReadOnlyList<FederalTaxBracket> WithholdingBrackets(FilingStatus status) => status switch
        {
            FilingStatus.MarriedFilingJointly => JointBrackets,
            FilingStatus.HeadOfHousehold => HeadBrackets,
            _ => SingleBrackets
        };

        /// <summary>Rev. Proc. 2024-40 brackets. The return's standard deduction is the later higher amount.</summary>
        private static FederalTaxYear Year2025() => new(2025)
        {
            JointStandardDeduction = 31_500m,
            SingleStandardDeduction = 15_750m,
            HeadStandardDeduction = 23_625m,
            JointWithholdingDeduction = 30_000m,
            SingleWithholdingDeduction = 15_000m,
            HeadWithholdingDeduction = 22_500m,
            AdditionalAgedOrBlind = 1_600m,
            AdditionalAgedOrBlindUnmarried = 2_000m,
            JointBrackets = Schedule(23_850m, 96_950m, 206_700m, 394_600m, 501_050m, 751_600m),
            HeadBrackets = Schedule(17_000m, 64_850m, 103_350m, 197_300m, 250_500m, 626_350m),
            SingleBrackets = Schedule(11_925m, 48_475m, 103_350m, 197_300m, 250_525m, 626_350m),
            SeparateBrackets = Schedule(11_925m, 48_475m, 103_350m, 197_300m, 250_525m, 375_800m)
        };

        /// <summary>Rev. Proc. 2025-32 and Publication 15-T (2026). Tax and withholding use the same standard deduction.</summary>
        private static FederalTaxYear Year2026() => new(2026)
        {
            JointStandardDeduction = 32_200m,
            SingleStandardDeduction = 16_100m,
            HeadStandardDeduction = 24_150m,
            JointWithholdingDeduction = 32_200m,
            SingleWithholdingDeduction = 16_100m,
            HeadWithholdingDeduction = 24_150m,
            AdditionalAgedOrBlind = 1_650m,
            AdditionalAgedOrBlindUnmarried = 2_050m,
            JointBrackets = Schedule(24_800m, 100_800m, 211_400m, 403_550m, 512_450m, 768_700m),
            HeadBrackets = Schedule(17_700m, 67_450m, 105_700m, 201_750m, 256_200m, 640_600m),
            SingleBrackets = Schedule(12_400m, 50_400m, 105_700m, 201_775m, 256_225m, 640_600m),
            SeparateBrackets = Schedule(12_400m, 50_400m, 105_700m, 201_775m, 256_225m, 384_350m)
        };

        private static IReadOnlyList<FederalTaxBracket> Schedule(
            decimal through10,
            decimal through12,
            decimal through22,
            decimal through24,
            decimal through32,
            decimal through35)
        {
            decimal[] tops = [through10, through12, through22, through24, through32, through35, decimal.MaxValue];
            decimal[] rates = [0.10m, 0.12m, 0.22m, 0.24m, 0.32m, 0.35m, 0.37m];
            var brackets = new FederalTaxBracket[tops.Length];
            for (var i = 0; i < tops.Length; i++)
                brackets[i] = new FederalTaxBracket(tops[i], rates[i]);
            return brackets;
        }
    }
}
