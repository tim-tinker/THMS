using THMS.Domain.Finance.Income;
using THMS.Domain.Finance.Planning;

namespace THMS.Data.Stores
{
    public interface IWithholdingStore
    {
        void Save(FormW4 form);
        FormW4? Get(Guid id);
        IReadOnlyList<FormW4> GetForms();
        void Delete(Guid id);

        void Save(WithholdingAssumptions assumptions);
        WithholdingAssumptions? GetAssumptions(int taxYear);
    }
}
