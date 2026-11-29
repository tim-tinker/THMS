using THMS.Data.Stores;
using THMS.Domain.Finance.Income;
using THMS.Domain.Finance.Planning;

namespace THMS.Logic.Orchestrators
{
    public class WithholdingOrchestrator
    {
        private readonly IWithholdingStore _withholding;

        public WithholdingOrchestrator()
            : this(new DataStoreFactory().GetWithholdingStore())
        {
        }

        public WithholdingOrchestrator(IWithholdingStore withholding)
        {
            _withholding = withholding;
        }

        public IReadOnlyList<FormW4> GetForms() => _withholding.GetForms();

        public FormW4? Get(Guid id) => _withholding.Get(id);

        public void Save(FormW4 form)
        {
            ArgumentNullException.ThrowIfNull(form);
            form.Employer = form.Employer.Trim();
            form.Notes = form.Notes.Trim();
            form.EffectiveDate = form.EffectiveDate.Date;
            if (form.PersonId == Guid.Empty)
                throw new InvalidOperationException("Person is required.");
            if (form.Employer.Length == 0)
                throw new InvalidOperationException("Employer is required.");
            if (form.EffectiveDate.Year < 1950 || form.EffectiveDate.Year > 2100)
                throw new InvalidOperationException("Effective date must be from 1950 through 2100.");
            if (!Enum.IsDefined(form.FilingStatus))
                throw new InvalidOperationException("Filing status is required.");
            RequireNonNegative(form.Credits, "Step 3");
            RequireNonNegative(form.OtherIncome, "Step 4(a)");
            RequireNonNegative(form.Deductions, "Step 4(b)");
            RequireNonNegative(form.ExtraWithholding, "Step 4(c)");
            _withholding.Save(form);
        }

        public void Delete(Guid id) => _withholding.Delete(id);

        public WithholdingAssumptions? GetAssumptions(int taxYear) => _withholding.GetAssumptions(taxYear);

        public void Save(WithholdingAssumptions assumptions)
        {
            ArgumentNullException.ThrowIfNull(assumptions);
            if (assumptions.TaxYear < 1950 || assumptions.TaxYear > 2100)
                throw new InvalidOperationException("Tax year must be from 1950 through 2100.");
            if (!Enum.IsDefined(assumptions.FilingStatus))
                throw new InvalidOperationException("Filing status is required.");
            RequireNonNegative(assumptions.OtherIncome, "Other income");
            RequireNonNegative(assumptions.Adjustments, "Adjustments");
            RequireNonNegative(assumptions.ItemizedDeductions, "Itemized deductions");
            RequireNonNegative(assumptions.Credits, "Tax credits");
            RequireNonNegative(assumptions.AdditionalStandardDeduction, "Additional standard deduction");
            _withholding.Save(assumptions);
        }

        private static void RequireNonNegative(decimal amount, string name)
        {
            if (amount < 0m)
                throw new InvalidOperationException($"{name} cannot be negative.");
        }
    }
}
