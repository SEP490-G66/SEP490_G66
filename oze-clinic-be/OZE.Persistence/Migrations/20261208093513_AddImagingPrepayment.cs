using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    // Invoice lines can point at the imaging order they charge. The imaging table itself (service, status) is changed by
    // the imaging migrations (AddImagingServices and later), not here.
    public partial class AddImagingPrepayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ImagingRequestId",
                table: "InvoiceItems",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceItems_ImagingRequestId",
                table: "InvoiceItems",
                column: "ImagingRequestId",
                filter: "[ImagingRequestId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_InvoiceItems_ImagingRequests",
                table: "InvoiceItems",
                column: "ImagingRequestId",
                principalTable: "ImagingRequests",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InvoiceItems_ImagingRequests",
                table: "InvoiceItems");

            migrationBuilder.DropIndex(
                name: "IX_InvoiceItems_ImagingRequestId",
                table: "InvoiceItems");

            migrationBuilder.DropColumn(
                name: "ImagingRequestId",
                table: "InvoiceItems");
        }
    }
}
