using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddImagingPrepayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ImagingRequests_Status",
                table: "ImagingRequests");

            migrationBuilder.AddColumn<long>(
                name: "ImagingRequestId",
                table: "InvoiceItems",
                type: "bigint",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ImagingType",
                table: "ImagingRequests",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50);

            migrationBuilder.AddColumn<bool>(
                name: "IsRetake",
                table: "ImagingRequests",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "Price",
                table: "ImagingRequests",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "ServiceId",
                table: "ImagingRequests",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceItems_ImagingRequestId",
                table: "InvoiceItems",
                column: "ImagingRequestId",
                filter: "[ImagingRequestId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ImagingRequests_Status",
                table: "ImagingRequests",
                sql: "[RequestStatus] IN ('AwaitingPayment', 'Pending', 'InProgress', 'Completed', 'Cancelled')");

            migrationBuilder.AddForeignKey(
                name: "FK_ImagingRequests_Services",
                table: "ImagingRequests",
                column: "ServiceId",
                principalTable: "Services",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_InvoiceItems_ImagingRequests",
                table: "InvoiceItems",
                column: "ImagingRequestId",
                principalTable: "ImagingRequests",
                principalColumn: "Id");

            // Orders made before the imaging price list point at the service of their old type, so a retake of them
            // repeats that service. They keep their name and were never charged here (Price 0).
            migrationBuilder.Sql(@"
UPDATE r SET r.ServiceId = s.Id
FROM ImagingRequests r
JOIN Services s ON s.ServiceCode = CASE r.ImagingType
    WHEN 'Panoramic' THEN 'DV007'
    WHEN 'Periapical X-ray' THEN 'DV011'
    WHEN 'Cephalometric' THEN 'DV030'
    WHEN 'CBCT' THEN 'DV037'
    END
WHERE r.ServiceId IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ImagingRequests_Services",
                table: "ImagingRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_InvoiceItems_ImagingRequests",
                table: "InvoiceItems");

            migrationBuilder.DropIndex(
                name: "IX_InvoiceItems_ImagingRequestId",
                table: "InvoiceItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ImagingRequests_Status",
                table: "ImagingRequests");

            migrationBuilder.DropColumn(
                name: "ImagingRequestId",
                table: "InvoiceItems");

            migrationBuilder.DropColumn(
                name: "IsRetake",
                table: "ImagingRequests");

            migrationBuilder.DropColumn(
                name: "Price",
                table: "ImagingRequests");

            migrationBuilder.DropColumn(
                name: "ServiceId",
                table: "ImagingRequests");

            migrationBuilder.AlterColumn<string>(
                name: "ImagingType",
                table: "ImagingRequests",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ImagingRequests_Status",
                table: "ImagingRequests",
                sql: "[RequestStatus] IN ('Pending', 'InProgress', 'Completed', 'Cancelled')");
        }
    }
}
