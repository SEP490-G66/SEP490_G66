using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RestrictRoomStatusToActiveInactive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Rooms_Status",
                table: "Rooms");

            migrationBuilder.Sql("UPDATE [Rooms] SET [Status] = N'Inactive' WHERE [Status] = N'Maintenance'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Rooms_Status",
                table: "Rooms",
                sql: "[Status] IN ('Active', 'Inactive')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Rooms_Status",
                table: "Rooms");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Rooms_Status",
                table: "Rooms",
                sql: "[Status] IN ('Active', 'Maintenance', 'Inactive')");
        }
    }
}
