using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAppointmentIdempotencyAndSlotIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                table: "Appointments",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_Appointments_Doctor_Date_SlotStart",
                table: "Appointments",
                columns: new[] { "DoctorId", "AppointmentDate", "TimeSlotStart" },
                unique: true,
                filter: "[Status] IN ('PENDING', 'CONFIRMED') AND [DoctorId] IS NOT NULL AND [TimeSlotStart] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Appointments_IdempotencyKey",
                table: "Appointments",
                column: "IdempotencyKey",
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Appointments_Doctor_Date_SlotStart",
                table: "Appointments");

            migrationBuilder.DropIndex(
                name: "UX_Appointments_IdempotencyKey",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                table: "Appointments");
        }
    }
}
