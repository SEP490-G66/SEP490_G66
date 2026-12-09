using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MergeDentalChartIntoToothFindings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Copy the old chart rows into the tooth findings before the table goes. Severity is dropped.
            // Surface ("MO") becomes the findings' list in M, O, D, B, L order ("M,O"); notes are cut to the findings' limit.
            migrationBuilder.Sql(@"
INSERT INTO ExaminationToothFindings (ExaminationId, PatientId, ToothNumber, Condition, Surfaces, Notes, IsReplaced, CreatedAt)
SELECT d.ExaminationId, d.PatientId, d.ToothNumber, d.Condition,
       STUFF(CONCAT(
           CASE WHEN d.Surface LIKE '%M%' THEN ',M' END,
           CASE WHEN d.Surface LIKE '%O%' THEN ',O' END,
           CASE WHEN d.Surface LIKE '%D%' THEN ',D' END,
           CASE WHEN d.Surface LIKE '%B%' THEN ',B' END,
           CASE WHEN d.Surface LIKE '%L%' THEN ',L' END), 1, 1, ''),
       LEFT(d.Notes, 500), 0, d.CreatedAt
FROM DentalChartEntries d
ORDER BY d.Id;");

            migrationBuilder.DropTable(
                name: "DentalChartEntries");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DentalChartEntries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ExaminationId = table.Column<long>(type: "bigint", nullable: false),
                    PatientId = table.Column<int>(type: "int", nullable: false),
                    Condition = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSDATETIMEOFFSET()"),
                    Notes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Severity = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Surface = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    ToothNumber = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DentalChartEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DentalChartEntries_Examinations",
                        column: x => x.ExaminationId,
                        principalTable: "Examinations",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_DentalChartEntries_Patients",
                        column: x => x.PatientId,
                        principalTable: "Patients",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_DentalChartEntries_ExaminationId",
                table: "DentalChartEntries",
                column: "ExaminationId");

            migrationBuilder.CreateIndex(
                name: "IX_DentalChartEntries_PatientId_Tooth",
                table: "DentalChartEntries",
                columns: new[] { "PatientId", "ToothNumber", "CreatedAt" },
                descending: new[] { false, false, true });
        }
    }
}
