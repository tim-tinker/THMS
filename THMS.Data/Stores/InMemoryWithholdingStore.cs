using THMS.Domain.Finance.Income;
using THMS.Domain.Finance.Planning;

namespace THMS.Data.Stores
{
    public class InMemoryWithholdingStore : IWithholdingStore
    {
        private readonly List<FormW4> _forms = [];
        private readonly List<WithholdingAssumptions> _assumptions = [];

        public void Save(FormW4 form)
        {
            ArgumentNullException.ThrowIfNull(form);
            if (form.Id == Guid.Empty)
                form.Id = Guid.NewGuid();
            form.ModifiedOn = DateTime.UtcNow;
            var copy = Copy(form);
            var index = _forms.FindIndex(item => item.Id == copy.Id);
            if (index >= 0)
                _forms[index] = copy;
            else
                _forms.Add(copy);
            FinanceDataRevision.NoteChanged();
        }

        public FormW4? Get(Guid id) =>
            _forms.Where(form => form.Id == id).Select(Copy).FirstOrDefault();

        public IReadOnlyList<FormW4> GetForms() =>
            _forms
                .OrderByDescending(form => form.EffectiveDate)
                .ThenBy(form => form.Employer, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(form => form.ModifiedOn)
                .Select(Copy)
                .ToList();

        public void Delete(Guid id)
        {
            _forms.RemoveAll(form => form.Id == id);
            FinanceDataRevision.NoteChanged();
        }

        public void Save(WithholdingAssumptions assumptions)
        {
            ArgumentNullException.ThrowIfNull(assumptions);
            var existing = _assumptions.FirstOrDefault(item => item.TaxYear == assumptions.TaxYear);
            if (existing is not null)
                assumptions.Id = existing.Id;
            if (assumptions.Id == Guid.Empty)
                assumptions.Id = Guid.NewGuid();
            assumptions.ModifiedOn = DateTime.UtcNow;
            var copy = Copy(assumptions);
            var index = _assumptions.FindIndex(item => item.Id == copy.Id);
            if (index >= 0)
                _assumptions[index] = copy;
            else
                _assumptions.Add(copy);
            FinanceDataRevision.NoteChanged();
        }

        public WithholdingAssumptions? GetAssumptions(int taxYear) =>
            _assumptions.Where(item => item.TaxYear == taxYear).Select(Copy).FirstOrDefault();

        private static FormW4 Copy(FormW4 form) => new()
        {
            Id = form.Id,
            CreatedOn = form.CreatedOn,
            ModifiedOn = form.ModifiedOn,
            PersonId = form.PersonId,
            Employer = form.Employer,
            EffectiveDate = form.EffectiveDate,
            FilingStatus = form.FilingStatus,
            MultipleJobs = form.MultipleJobs,
            Credits = form.Credits,
            OtherIncome = form.OtherIncome,
            Deductions = form.Deductions,
            ExtraWithholding = form.ExtraWithholding,
            Notes = form.Notes
        };

        private static WithholdingAssumptions Copy(WithholdingAssumptions assumptions) => new()
        {
            Id = assumptions.Id,
            CreatedOn = assumptions.CreatedOn,
            ModifiedOn = assumptions.ModifiedOn,
            TaxYear = assumptions.TaxYear,
            FilingStatus = assumptions.FilingStatus,
            OtherIncome = assumptions.OtherIncome,
            Adjustments = assumptions.Adjustments,
            ItemizedDeductions = assumptions.ItemizedDeductions,
            Credits = assumptions.Credits,
            AdditionalStandardDeduction = assumptions.AdditionalStandardDeduction
        };
    }
}
