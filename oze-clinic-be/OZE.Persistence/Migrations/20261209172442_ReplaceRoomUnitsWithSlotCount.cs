using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReplaceRoomUnitsWithSlotCount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SlotCount",
                table: "Rooms",
                type: "int",
                nullable: false,
                defaultValue: 1);

            // Preserve capacity from existing active chairs/machines before dropping RoomUnits
            migrationBuilder.Sql("""
                UPDATE r
                SET SlotCount = CASE
                    WHEN c.ActiveCount IS NULL OR c.ActiveCount < 1 THEN 1
                    WHEN c.ActiveCount > 20 THEN 20
                    ELSE c.ActiveCount
                END
                FROM Rooms r
                LEFT JOIN (
                    SELECT RoomId, COUNT(*) AS ActiveCount
                    FROM RoomUnits
                    WHERE Status = N'Active'
                    GROUP BY RoomId
                ) c ON c.RoomId = r.Id;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_QueueEntries_RoomUnits",
                table: "QueueEntries");

            migrationBuilder.DropTable(
                name: "RoomUnits");

            migrationBuilder.DropIndex(
                name: "IX_QueueEntries_RoomUnitId_Status",
                table: "QueueEntries");

            migrationBuilder.DropColumn(
                name: "RoomUnitId",
                table: "QueueEntries");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Rooms_SlotCount",
                table: "Rooms",
                sql: "[SlotCount] >= 1 AND [SlotCount] <= 20");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Rooms_SlotCount",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "SlotCount",
                table: "Rooms");

            migrationBuilder.AddColumn<int>(
                name: "RoomUnitId",
                table: "QueueEntries",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RoomUnits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RoomId = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSDATETIMEOFFSET()"),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "Active"),
                    UnitKind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoomUnits", x => x.Id);
                    table.CheckConstraint("CK_RoomUnits_Status", "[Status] IN ('Active', 'Inactive')");
                    table.CheckConstraint("CK_RoomUnits_UnitKind", "[UnitKind] IN ('Chair', 'Machine')");
                    table.ForeignKey(
                        name: "FK_RoomUnits_Rooms",
                        column: x => x.RoomId,
                        principalTable: "Rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_RoomUnitId_Status",
                table: "QueueEntries",
                columns: new[] { "RoomUnitId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_RoomUnits_Code",
                table: "RoomUnits",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RoomUnits_RoomId",
                table: "RoomUnits",
                column: "RoomId");

            migrationBuilder.AddForeignKey(
                name: "FK_QueueEntries_RoomUnits",
                table: "QueueEntries",
                column: "RoomUnitId",
                principalTable: "RoomUnits",
                principalColumn: "Id");
        }
    }
}
