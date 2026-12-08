using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <summary>
    /// Patient codes become "BN" + a running number of 6 digits from the PatientCodeNumbers sequence. Codes of another form
    /// (BN-yyMMdd-xxxxxx, BNTN01...) are renumbered after the highest existing BN000000 code, oldest patient first.
    /// </summary>
    public partial class PatientCodeSequence : Migration
    {
        private const string CodePattern = "'BN[0-9][0-9][0-9][0-9][0-9][0-9]'";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(name: "PatientCodeNumbers");

            migrationBuilder.Sql($@"
DECLARE @max bigint = ISNULL((SELECT MAX(CAST(SUBSTRING([PatientCode], 3, 6) AS bigint)) FROM [Patients]
    WHERE [PatientCode] LIKE {CodePattern}), 0);
WITH [Renumbered] AS (
    SELECT [PatientCode], ROW_NUMBER() OVER (ORDER BY [CreatedAt], [Id]) AS [Number]
    FROM [Patients] WHERE [PatientCode] NOT LIKE {CodePattern})
UPDATE [Renumbered] SET [PatientCode] = CONCAT('BN', RIGHT(CONCAT('000000', @max + [Number]), 6));");

            migrationBuilder.Sql($@"
DECLARE @next bigint = ISNULL((SELECT MAX(CAST(SUBSTRING([PatientCode], 3, 6) AS bigint)) FROM [Patients]
    WHERE [PatientCode] LIKE {CodePattern}), 0) + 1;
DECLARE @sql nvarchar(200) = N'ALTER SEQUENCE [dbo].[PatientCodeNumbers] RESTART WITH ' + CAST(@next AS nvarchar(20));
EXEC(@sql);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Renumbered codes stay as they are
            migrationBuilder.DropSequence(name: "PatientCodeNumbers");
        }
    }
}
