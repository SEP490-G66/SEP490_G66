using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddChangeRequestDoctorReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DoctorDecision",
                table: "AppointmentChangeRequests",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DoctorHandledAt",
                table: "AppointmentChangeRequests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DoctorNote",
                table: "AppointmentChangeRequests",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReviewDoctorId",
                table: "AppointmentChangeRequests",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "StopTreatment",
                table: "AppointmentChangeRequests",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentChangeRequests_ReviewDoctor_Status",
                table: "AppointmentChangeRequests",
                columns: new[] { "ReviewDoctorId", "Status" });

            migrationBuilder.AddForeignKey(
                name: "FK_AppointmentChangeRequests_StaffProfiles_ReviewDoctor",
                table: "AppointmentChangeRequests",
                column: "ReviewDoctorId",
                principalTable: "StaffProfiles",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AppointmentChangeRequests_StaffProfiles_ReviewDoctor",
                table: "AppointmentChangeRequests");

            migrationBuilder.DropIndex(
                name: "IX_AppointmentChangeRequests_ReviewDoctor_Status",
                table: "AppointmentChangeRequests");

            migrationBuilder.DropColumn(
                name: "DoctorDecision",
                table: "AppointmentChangeRequests");

            migrationBuilder.DropColumn(
                name: "DoctorHandledAt",
                table: "AppointmentChangeRequests");

            migrationBuilder.DropColumn(
                name: "DoctorNote",
                table: "AppointmentChangeRequests");

            migrationBuilder.DropColumn(
                name: "ReviewDoctorId",
                table: "AppointmentChangeRequests");

            migrationBuilder.DropColumn(
                name: "StopTreatment",
                table: "AppointmentChangeRequests");
        }
    }
}
