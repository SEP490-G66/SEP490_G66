using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveProcedurePrice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TreatmentStageProcedures_UnitPrice",
                table: "TreatmentStageProcedures");

            migrationBuilder.DropColumn(
                name: "Amount",
                table: "TreatmentStageProcedures");

            migrationBuilder.DropColumn(
                name: "UnitPrice",
                table: "TreatmentStageProcedures");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Amount",
                table: "TreatmentStageProcedures",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitPrice",
                table: "TreatmentStageProcedures",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TreatmentStageProcedures_UnitPrice",
                table: "TreatmentStageProcedures",
                sql: "[UnitPrice] >= 0");
        }
    }
}
