using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPatientDependents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ManagedByUserId",
                table: "Patients",
                type: "nvarchar(450)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Patients_ManagedByUserId",
                table: "Patients",
                column: "ManagedByUserId",
                filter: "[ManagedByUserId] IS NOT NULL AND [DeletedAt] IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Patients_ManagedByUser",
                table: "Patients",
                column: "ManagedByUserId",
                principalTable: "Users",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Patients_ManagedByUser",
                table: "Patients");

            migrationBuilder.DropIndex(
                name: "IX_Patients_ManagedByUserId",
                table: "Patients");

            migrationBuilder.DropColumn(
                name: "ManagedByUserId",
                table: "Patients");
        }
    }
}
