using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProcedureServiceAndVariant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ServiceId",
                table: "TreatmentStageProcedures",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ServiceVariantId",
                table: "TreatmentStageProcedures",
                type: "int",
                nullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_TreatmentStageProcedures_ServiceVariants",
                table: "TreatmentStageProcedures",
                column: "ServiceVariantId",
                principalTable: "ServiceVariants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TreatmentStageProcedures_Services",
                table: "TreatmentStageProcedures",
                column: "ServiceId",
                principalTable: "Services",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TreatmentStageProcedures_ServiceVariants",
                table: "TreatmentStageProcedures");

            migrationBuilder.DropForeignKey(
                name: "FK_TreatmentStageProcedures_Services",
                table: "TreatmentStageProcedures");

            migrationBuilder.DropColumn(
                name: "ServiceId",
                table: "TreatmentStageProcedures");

            migrationBuilder.DropColumn(
                name: "ServiceVariantId",
                table: "TreatmentStageProcedures");
        }
    }
}
