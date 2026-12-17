using THMS.Domain.Finance.Planning;

namespace THMS.Logic.Finance.Planning
{
    public static class PayableStatements
    {
        public static AccountStatement? Newest(IEnumerable<AccountStatement> statements) =>
            statements
                .Where(statement => !StatementAccountMatch.IsNonPayable(statement))
                .OrderByDescending(statement => statement.StatementDate)
                .ThenByDescending(statement => statement.DueDate)
                .FirstOrDefault();

        public static AccountStatement? Latest(IEnumerable<AccountStatement> statements)
        {
            var latest = Newest(statements);
            return latest is { AmountDue: > 0 } ? latest : null;
        }
    }
}
