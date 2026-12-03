using THMS.Data.Stores;
using THMS.Domain.Finance.Planning;

namespace THMS.Logic.Finance.Planning
{
    public static class PreviousStatementCharges
    {
        public static List<UtilityChargeLine> CopyForNewStatement(
            IAccountStatementDataStore statements,
            Guid accountId,
            Guid? exceptStatementId = null)
        {
            ArgumentNullException.ThrowIfNull(statements);

            var previous = statements.GetForAccount(accountId)
                .OfType<UtilityStatement>()
                .Where(statement => statement.Id != exceptStatementId && statement.Charges.Count > 0)
                .OrderByDescending(statement => statement.StatementDate.Date)
                .ThenByDescending(statement => statement.DueDate.Date)
                .FirstOrDefault();
            if (previous is null)
                return [];

            return previous.Charges
                .Select(charge => new UtilityChargeLine
                {
                    Description = charge.Description,
                    Amount = charge.Amount
                })
                .ToList();
        }
    }
}
