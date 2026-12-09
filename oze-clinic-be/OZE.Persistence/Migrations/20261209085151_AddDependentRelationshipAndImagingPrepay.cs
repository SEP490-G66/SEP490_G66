using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDependentRelationshipAndImagingPrepay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ImagingRequests_Status",
                table: "ImagingRequests");

            migrationBuilder.AddColumn<string>(
                name: "Relationship",
                table: "Patients",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ImagingRequests_Status",
                table: "ImagingRequests",
                sql: "[RequestStatus] IN ('AwaitingPayment', 'Pending', 'InProgress', 'Completed', 'Cancelled')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ImagingRequests_Status",
                table: "ImagingRequests");

            migrationBuilder.DropColumn(
                name: "Relationship",
                table: "Patients");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ImagingRequests_Status",
                table: "ImagingRequests",
                sql: "[RequestStatus] IN ('Pending', 'InProgress', 'Completed', 'Cancelled')");
        }
    }
}
