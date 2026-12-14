using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QueueStatusesAndMinorSurgery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_QueueEntries_QueueType",
                table: "QueueEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_QueueEntries_Status",
                table: "QueueEntries");

            migrationBuilder.AddColumn<long>(
                name: "MinorSurgeryProcedureId",
                table: "InvoiceItems",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MinorSurgeryProcedures",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AppointmentId = table.Column<long>(type: "bigint", nullable: false),
                    QueueEntryId = table.Column<long>(type: "bigint", nullable: false),
                    StaffProfileId = table.Column<int>(type: "int", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    ProcedureCatalogItemId = table.Column<int>(type: "int", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", nullable: false, defaultValue: 0m),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSDATETIMEOFFSET()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MinorSurgeryProcedures", x => x.Id);
                    table.CheckConstraint("CK_MinorSurgeryProcedures_UnitPrice", "[UnitPrice] >= 0");
                    table.ForeignKey(
                        name: "FK_MinorSurgeryProcedures_Appointments",
                        column: x => x.AppointmentId,
                        principalTable: "Appointments",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MinorSurgeryProcedures_QueueEntries",
                        column: x => x.QueueEntryId,
                        principalTable: "QueueEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MinorSurgeryProcedures_StaffProfiles",
                        column: x => x.StaffProfileId,
                        principalTable: "StaffProfiles",
                        principalColumn: "Id");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_QueueEntries_QueueType",
                table: "QueueEntries",
                sql: "[QueueType] IN ('Examination', 'Imaging', 'Treatment', 'MinorSurgery')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_QueueEntries_Status",
                table: "QueueEntries",
                sql: "[Status] IN ('WAITING', 'CALLED', 'SKIPPED', 'NO_SHOW', 'ATTENDED', 'IN_PROGRESS', 'COMPLETED', 'PAUSED', 'CANCELLED')");

            // Existing rows under the new statuses (an IN_PROGRESS examination stays as it is):
            // - an examination entry WAITING while an imaging entry of the same visit is still open: the patient is at imaging
            migrationBuilder.Sql(@"
UPDATE q SET q.[Status] = 'PAUSED'
FROM [QueueEntries] q
WHERE q.[QueueType] = 'Examination' AND q.[Status] = 'WAITING'
  AND EXISTS (SELECT 1 FROM [QueueEntries] i WHERE i.[AppointmentId] = q.[AppointmentId] AND i.[QueueType] = 'Imaging'
              AND i.[Status] IN ('WAITING', 'CALLED', 'IN_PROGRESS'));");
            // - waiting again after missed calls ("Vắng mặt"): SKIPPED
            migrationBuilder.Sql("UPDATE [QueueEntries] SET [Status] = 'SKIPPED' WHERE [Status] = 'WAITING' AND [SkipCount] > 0;");
            // - examination entries closed because the patient never came in (no-show, or not seen by the end of the day): NO_SHOW
            migrationBuilder.Sql(@"
UPDATE q SET q.[Status] = 'NO_SHOW'
FROM [QueueEntries] q
JOIN [Appointments] a ON a.[Id] = q.[AppointmentId]
WHERE q.[QueueType] = 'Examination' AND q.[Status] = 'CANCELLED' AND a.[Status] = 'NO_SHOW';");

            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [SystemConfigurations] WHERE [ConfigKey] = 'Queue.MaxSkips')
INSERT INTO [SystemConfigurations] ([ConfigKey], [ConfigValue], [DataType], [Description])
VALUES ('Queue.MaxSkips', '3', 'Int', N'Bệnh nhân được gọi mà vắng mặt quá số lần này thì lượt khám thành không đến');");

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceItems_MinorSurgeryProcedureId",
                table: "InvoiceItems",
                column: "MinorSurgeryProcedureId",
                filter: "[MinorSurgeryProcedureId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MinorSurgeryProcedures_AppointmentId",
                table: "MinorSurgeryProcedures",
                column: "AppointmentId");

            migrationBuilder.CreateIndex(
                name: "IX_MinorSurgeryProcedures_QueueEntryId",
                table: "MinorSurgeryProcedures",
                columns: new[] { "QueueEntryId", "SortOrder" });

            migrationBuilder.AddForeignKey(
                name: "FK_InvoiceItems_MinorSurgeryProcedures",
                table: "InvoiceItems",
                column: "MinorSurgeryProcedureId",
                principalTable: "MinorSurgeryProcedures",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InvoiceItems_MinorSurgeryProcedures",
                table: "InvoiceItems");

            migrationBuilder.DropTable(
                name: "MinorSurgeryProcedures");

            migrationBuilder.DropCheckConstraint(
                name: "CK_QueueEntries_QueueType",
                table: "QueueEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_QueueEntries_Status",
                table: "QueueEntries");

            // Back to the old statuses: no-shows were cancelled, skipped and paused patients were waiting, present ones called.
            // Minor surgery entries (a queue type the old schema lacks) are dropped.
            migrationBuilder.Sql("DELETE FROM [QueueEntries] WHERE [QueueType] = 'MinorSurgery';");
            migrationBuilder.Sql(@"
UPDATE [QueueEntries] SET [Status] = CASE [Status]
    WHEN 'NO_SHOW' THEN 'CANCELLED' WHEN 'SKIPPED' THEN 'WAITING' WHEN 'PAUSED' THEN 'WAITING' WHEN 'ATTENDED' THEN 'CALLED' ELSE [Status] END
WHERE [Status] IN ('NO_SHOW', 'SKIPPED', 'PAUSED', 'ATTENDED');");
            migrationBuilder.Sql("DELETE FROM [SystemConfigurations] WHERE [ConfigKey] = 'Queue.MaxSkips';");

            migrationBuilder.DropIndex(
                name: "IX_InvoiceItems_MinorSurgeryProcedureId",
                table: "InvoiceItems");

            migrationBuilder.DropColumn(
                name: "MinorSurgeryProcedureId",
                table: "InvoiceItems");

            migrationBuilder.AddCheckConstraint(
                name: "CK_QueueEntries_QueueType",
                table: "QueueEntries",
                sql: "[QueueType] IN ('Examination', 'Imaging', 'Treatment')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_QueueEntries_Status",
                table: "QueueEntries",
                sql: "[Status] IN ('WAITING', 'CALLED', 'IN_PROGRESS', 'COMPLETED', 'SKIPPED', 'CANCELLED')");
        }
    }
}
