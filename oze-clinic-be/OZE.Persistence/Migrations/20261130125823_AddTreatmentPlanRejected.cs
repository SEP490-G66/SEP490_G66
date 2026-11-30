using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTreatmentPlanRejected : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TreatmentPlans_Status",
                table: "TreatmentPlans");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TreatmentPlans_Status",
                table: "TreatmentPlans",
                sql: "[Status] IN ('Draft', 'Proposed', 'Approved', 'InProgress', 'Completed', 'Cancelled', 'Superseded', 'Rejected')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TreatmentPlans_Status",
                table: "TreatmentPlans");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TreatmentPlans_Status",
                table: "TreatmentPlans",
                sql: "[Status] IN ('Draft', 'Proposed', 'Approved', 'InProgress', 'Completed', 'Cancelled', 'Superseded')");
        }
    }
}
