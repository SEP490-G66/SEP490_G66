using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddImagingServices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ImagingAreaMode",
                table: "Services",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImagingAreaOptions",
                table: "Services",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImagingDefaultArea",
                table: "Services",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImagingModality",
                table: "Services",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ServiceId",
                table: "ImagingRequests",
                type: "int",
                nullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ImagingRequests_Services",
                table: "ImagingRequests",
                column: "ServiceId",
                principalTable: "Services",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ImagingRequests_Services",
                table: "ImagingRequests");

            migrationBuilder.DropColumn(
                name: "ImagingAreaMode",
                table: "Services");

            migrationBuilder.DropColumn(
                name: "ImagingAreaOptions",
                table: "Services");

            migrationBuilder.DropColumn(
                name: "ImagingDefaultArea",
                table: "Services");

            migrationBuilder.DropColumn(
                name: "ImagingModality",
                table: "Services");

            migrationBuilder.DropColumn(
                name: "ServiceId",
                table: "ImagingRequests");
        }
    }
}
