using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveInstallmentsAndPaymentReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Payments_InstallmentPeriods",
                table: "Payments");

            migrationBuilder.DropTable(
                name: "PaymentReminders");

            migrationBuilder.DropTable(
                name: "InstallmentPeriods");

            migrationBuilder.DropTable(
                name: "InstallmentPlans");

            migrationBuilder.DropIndex(
                name: "IX_Payments_InstallmentPeriodId",
                table: "Payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Payments_InstallmentPeriod",
                table: "Payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Payments_Purpose",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "InstallmentPeriodId",
                table: "Payments");

            // Money already taken for an installment stays on the invoice as an ordinary payment
            migrationBuilder.Sql("UPDATE Payments SET Purpose = 'Regular' WHERE Purpose = 'Installment';");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_Purpose",
                table: "Payments",
                sql: "[Purpose] IN ('Deposit', 'Regular')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Payments_Purpose",
                table: "Payments");

            migrationBuilder.AddColumn<long>(
                name: "InstallmentPeriodId",
                table: "Payments",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "InstallmentPlans",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InvoiceId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSDATETIMEOFFSET()"),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstallmentPlans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InstallmentPlans_CreatedBy",
                        column: x => x.CreatedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_InstallmentPlans_Invoices",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "InstallmentPeriods",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InstallmentPlanId = table.Column<long>(type: "bigint", nullable: false),
                    PaymentId = table.Column<long>(type: "bigint", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PaidAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "Pending")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstallmentPeriods", x => x.Id);
                    table.CheckConstraint("CK_InstallmentPeriods_Amount", "[Amount] > 0");
                    table.CheckConstraint("CK_InstallmentPeriods_Paid", "[Status] <> 'Paid' OR ([PaymentId] IS NOT NULL AND [PaidAt] IS NOT NULL)");
                    table.CheckConstraint("CK_InstallmentPeriods_Sequence", "[Sequence] > 0");
                    table.CheckConstraint("CK_InstallmentPeriods_Status", "[Status] IN ('Pending', 'Paid', 'Overdue')");
                    table.CheckConstraint("CK_InstallmentPeriods_Unpaid", "[Status] = 'Paid' OR [PaymentId] IS NULL");
                    table.ForeignKey(
                        name: "FK_InstallmentPeriods_Payments",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_InstallmentPeriods_Plans",
                        column: x => x.InstallmentPlanId,
                        principalTable: "InstallmentPlans",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PaymentReminders",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InstallmentPeriodId = table.Column<long>(type: "bigint", nullable: true),
                    InvoiceId = table.Column<long>(type: "bigint", nullable: false),
                    Channels = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    IsAutomatic = table.Column<bool>(type: "bit", nullable: false),
                    Message = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SentByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentReminders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentReminders_InstallmentPeriods",
                        column: x => x.InstallmentPeriodId,
                        principalTable: "InstallmentPeriods",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PaymentReminders_Invoices",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Payments_InstallmentPeriodId",
                table: "Payments",
                column: "InstallmentPeriodId",
                unique: true,
                filter: "[InstallmentPeriodId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_InstallmentPeriod",
                table: "Payments",
                sql: "[Purpose] <> 'Installment' OR [InstallmentPeriodId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_Purpose",
                table: "Payments",
                sql: "[Purpose] IN ('Deposit', 'Regular', 'Installment')");

            migrationBuilder.CreateIndex(
                name: "IX_InstallmentPeriods_DueDate_Status",
                table: "InstallmentPeriods",
                columns: new[] { "DueDate", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_InstallmentPeriods_PaymentId",
                table: "InstallmentPeriods",
                column: "PaymentId",
                unique: true,
                filter: "[PaymentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InstallmentPeriods_PlanId_Sequence",
                table: "InstallmentPeriods",
                columns: new[] { "InstallmentPlanId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InstallmentPlans_InvoiceId",
                table: "InstallmentPlans",
                column: "InvoiceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentReminders_Invoice_Sent",
                table: "PaymentReminders",
                columns: new[] { "InvoiceId", "SentAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_Payments_InstallmentPeriods",
                table: "Payments",
                column: "InstallmentPeriodId",
                principalTable: "InstallmentPeriods",
                principalColumn: "Id");
        }
    }
}
