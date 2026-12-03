using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRefundRequestedAmount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReasonCategory",
                table: "RefundAdjustmentRequests",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RequestedAmount",
                table: "RefundAdjustmentRequests",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_RefundAdjustments_RequestedAmount",
                table: "RefundAdjustmentRequests",
                sql: "[RequestedAmount] IS NULL OR [RequestedAmount] > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_RefundAdjustments_RequestedAmount",
                table: "RefundAdjustmentRequests");

            migrationBuilder.DropColumn(
                name: "ReasonCategory",
                table: "RefundAdjustmentRequests");

            migrationBuilder.DropColumn(
                name: "RequestedAmount",
                table: "RefundAdjustmentRequests");
        }
    }
}
