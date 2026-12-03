using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceDepositPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DepositPercent",
                table: "ServiceVariants",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DepositPolicy",
                table: "ServiceVariants",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NONE");

            migrationBuilder.AddColumn<string>(
                name: "DepositPurpose",
                table: "ServiceVariants",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DepositPercent",
                table: "Services",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DepositPolicy",
                table: "Services",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NONE");

            migrationBuilder.AddColumn<string>(
                name: "DepositPurpose",
                table: "Services",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServiceVariants_DepositPercent",
                table: "ServiceVariants",
                sql: "[DepositPercent] IS NULL OR ([DepositPercent] > 0 AND [DepositPercent] <= 100)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServiceVariants_DepositPolicy",
                table: "ServiceVariants",
                sql: "[DepositPolicy] IN ('NONE', 'ALLOWED', 'REQUIRED')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Services_DepositPercent",
                table: "Services",
                sql: "[DepositPercent] IS NULL OR ([DepositPercent] > 0 AND [DepositPercent] <= 100)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Services_DepositPolicy",
                table: "Services",
                sql: "[DepositPolicy] IN ('NONE', 'ALLOWED', 'REQUIRED')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ServiceVariants_DepositPercent",
                table: "ServiceVariants");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ServiceVariants_DepositPolicy",
                table: "ServiceVariants");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Services_DepositPercent",
                table: "Services");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Services_DepositPolicy",
                table: "Services");

            migrationBuilder.DropColumn(
                name: "DepositPercent",
                table: "ServiceVariants");

            migrationBuilder.DropColumn(
                name: "DepositPolicy",
                table: "ServiceVariants");

            migrationBuilder.DropColumn(
                name: "DepositPurpose",
                table: "ServiceVariants");

            migrationBuilder.DropColumn(
                name: "DepositPercent",
                table: "Services");

            migrationBuilder.DropColumn(
                name: "DepositPolicy",
                table: "Services");

            migrationBuilder.DropColumn(
                name: "DepositPurpose",
                table: "Services");
        }
    }
}
