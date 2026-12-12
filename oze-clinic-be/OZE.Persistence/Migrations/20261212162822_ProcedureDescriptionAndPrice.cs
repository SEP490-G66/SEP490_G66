using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProcedureDescriptionAndPrice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "TreatmentStageProcedures",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitPrice",
                table: "TreatmentStageProcedures",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TreatmentStageProcedures_UnitPrice",
                table: "TreatmentStageProcedures",
                sql: "[UnitPrice] >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TreatmentStageProcedures_UnitPrice",
                table: "TreatmentStageProcedures");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "TreatmentStageProcedures");

            migrationBuilder.DropColumn(
                name: "UnitPrice",
                table: "TreatmentStageProcedures");
        }
    }
}
