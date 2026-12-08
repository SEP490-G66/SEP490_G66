using Microsoft.EntityFrameworkCore;
using OZE.Application.Helpers;
using OZE.Persistence.DbContexts;

namespace OZE.Persistence.Repositories
{
    // Reads the next patient code from the PatientCodeNumbers sequence and keeps the sequence ahead of codes written directly
    // (sample data).
    public static class PatientCodeSequence
    {
        // Highest number among codes "BN" + 6 digits, plus one; restarts the sequence there.
        public const string SyncSql = @"
DECLARE @next bigint = ISNULL((SELECT MAX(CAST(SUBSTRING([PatientCode], 3, 6) AS bigint)) FROM [Patients]
    WHERE LEN([PatientCode]) = 8 AND [PatientCode] LIKE 'BN[0-9][0-9][0-9][0-9][0-9][0-9]'), 0) + 1;
DECLARE @sql nvarchar(200) = N'ALTER SEQUENCE [dbo].[" + PatientCodeHelper.SequenceName + @"] RESTART WITH ' + CAST(@next AS nvarchar(20));
EXEC(@sql);";

        public static async Task<string> NextAsync(AppIdentityDbContext context, CancellationToken cancellationToken = default)
        {
            // ToListAsync runs the SQL as it is: NEXT VALUE FOR is not allowed inside the subquery Single() would add
            var numbers = await context.Database
                .SqlQueryRaw<long>($"SELECT NEXT VALUE FOR [dbo].[{PatientCodeHelper.SequenceName}] AS [Value]")
                .ToListAsync(cancellationToken);
            return PatientCodeHelper.Format(numbers.Single());
        }

        public static Task SyncAsync(AppIdentityDbContext context) => context.Database.ExecuteSqlRawAsync(SyncSql);
    }
}
