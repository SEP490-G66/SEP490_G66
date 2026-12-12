using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PayAfterWorkAndServiceTypeUnit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TreatmentPlans_DepositRate",
                table: "TreatmentPlans");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TreatmentPlans_PaymentOption",
                table: "TreatmentPlans");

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

            migrationBuilder.DropCheckConstraint(
                name: "CK_Payments_Purpose",
                table: "Payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ImagingRequests_Status",
                table: "ImagingRequests");

            migrationBuilder.DropColumn(
                name: "DepositAmount",
                table: "TreatmentPlans");

            migrationBuilder.DropColumn(
                name: "DepositRate",
                table: "TreatmentPlans");

            migrationBuilder.DropColumn(
                name: "PaymentOption",
                table: "TreatmentPlans");

            migrationBuilder.DropColumn(
                name: "PaymentOptionChosenAt",
                table: "TreatmentPlans");

            migrationBuilder.DropColumn(
                name: "PaymentOptionChosenByUserId",
                table: "TreatmentPlans");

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

            migrationBuilder.DropColumn(
                name: "Purpose",
                table: "Payments");

            migrationBuilder.AddColumn<int>(
                name: "Quantity",
                table: "TreatmentPlanStages",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "ServiceVariantId",
                table: "TreatmentPlanStages",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Unit",
                table: "ServiceVariants",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TreatmentPlanStages_Quantity",
                table: "TreatmentPlanStages",
                sql: "[Quantity] BETWEEN 1 AND 99");

            // Imaging orders no longer wait for money at the desk; the deposit rate setting is gone
            migrationBuilder.Sql("UPDATE [ImagingRequests] SET [RequestStatus] = 'Pending' WHERE [RequestStatus] = 'AwaitingPayment';");
            migrationBuilder.Sql("DELETE FROM [SystemConfigurations] WHERE [ConfigKey] = 'Payment.DepositRate';");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ImagingRequests_Status",
                table: "ImagingRequests",
                sql: "[RequestStatus] IN ('Pending', 'InProgress', 'Completed', 'Cancelled')");

            migrationBuilder.AddForeignKey(
                name: "FK_TreatmentPlanStages_ServiceVariants",
                table: "TreatmentPlanStages",
                column: "ServiceVariantId",
                principalTable: "ServiceVariants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TreatmentPlanStages_ServiceVariants",
                table: "TreatmentPlanStages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TreatmentPlanStages_Quantity",
                table: "TreatmentPlanStages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ImagingRequests_Status",
                table: "ImagingRequests");

            migrationBuilder.DropColumn(
                name: "Quantity",
                table: "TreatmentPlanStages");

            migrationBuilder.DropColumn(
                name: "ServiceVariantId",
                table: "TreatmentPlanStages");

            migrationBuilder.DropColumn(
                name: "Unit",
                table: "ServiceVariants");

            migrationBuilder.AddColumn<decimal>(
                name: "DepositAmount",
                table: "TreatmentPlans",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DepositRate",
                table: "TreatmentPlans",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentOption",
                table: "TreatmentPlans",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PaymentOptionChosenAt",
                table: "TreatmentPlans",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentOptionChosenByUserId",
                table: "TreatmentPlans",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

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

            migrationBuilder.AddColumn<string>(
                name: "Purpose",
                table: "Payments",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Regular");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TreatmentPlans_DepositRate",
                table: "TreatmentPlans",
                sql: "[DepositRate] IS NULL OR ([DepositRate] >= 0 AND [DepositRate] <= 100)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TreatmentPlans_PaymentOption",
                table: "TreatmentPlans",
                sql: "[PaymentOption] IS NULL OR [PaymentOption] IN ('FULL', 'PERIODS', 'DEPOSIT')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServiceVariants_DepositPercent",
                table: "ServiceVariants",
                sql: "[DepositPercent] IS NULL OR ([DepositPercent] > 0 AND [DepositPercent] <= 100)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServiceVariants_DepositPolicy",
                table: "ServiceVariants",
                sql: "[DepositPolicy] IN ('NONE', 'ALLOWED', 'REQUIRED', 'STAGED')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Services_DepositPercent",
                table: "Services",
                sql: "[DepositPercent] IS NULL OR ([DepositPercent] > 0 AND [DepositPercent] <= 100)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Services_DepositPolicy",
                table: "Services",
                sql: "[DepositPolicy] IN ('NONE', 'ALLOWED', 'REQUIRED', 'STAGED')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_Purpose",
                table: "Payments",
                sql: "[Purpose] IN ('Deposit', 'Regular')");

            // Imaging orders no longer wait for money at the desk; the deposit rate setting is gone
            migrationBuilder.Sql("UPDATE [ImagingRequests] SET [RequestStatus] = 'Pending' WHERE [RequestStatus] = 'AwaitingPayment';");
            migrationBuilder.Sql("DELETE FROM [SystemConfigurations] WHERE [ConfigKey] = 'Payment.DepositRate';");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ImagingRequests_Status",
                table: "ImagingRequests",
                sql: "[RequestStatus] IN ('AwaitingPayment', 'Pending', 'InProgress', 'Completed', 'Cancelled')");
        }
    }
}
