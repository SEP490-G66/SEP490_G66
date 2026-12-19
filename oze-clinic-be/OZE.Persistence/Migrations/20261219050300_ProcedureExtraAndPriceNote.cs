using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProcedureExtraAndPriceNote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Procedures recorded before were all charged: they stay extras (priced); new ones say which they are
            migrationBuilder.AddColumn<bool>(
                name: "IsExtra",
                table: "TreatmentStageProcedures",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "PriceNote",
                table: "TreatmentStageProcedures",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsExtra",
                table: "TreatmentStageProcedures");

            migrationBuilder.DropColumn(
                name: "PriceNote",
                table: "TreatmentStageProcedures");
        }
    }
}
