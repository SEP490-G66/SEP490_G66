using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ImagingReceiveAndDicom : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ContentHash",
                table: "ImagingResults",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DicomFilePath",
                table: "ImagingResults",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SopInstanceUid",
                table: "ImagingResults",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "ImagingResults",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReceivedAt",
                table: "ImagingRequests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReceivedByTechnicianId",
                table: "ImagingRequests",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RequiredImageCount",
                table: "ImagingRequests",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateIndex(
                name: "IX_ImagingResults_Hash",
                table: "ImagingResults",
                column: "ContentHash",
                filter: "[ContentHash] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ImagingResults_Sop",
                table: "ImagingResults",
                column: "SopInstanceUid",
                filter: "[SopInstanceUid] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_ImagingRequests_ReceivedBy",
                table: "ImagingRequests",
                column: "ReceivedByTechnicianId",
                principalTable: "StaffProfiles",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ImagingRequests_ReceivedBy",
                table: "ImagingRequests");

            migrationBuilder.DropIndex(
                name: "IX_ImagingResults_Hash",
                table: "ImagingResults");

            migrationBuilder.DropIndex(
                name: "IX_ImagingResults_Sop",
                table: "ImagingResults");

            migrationBuilder.DropColumn(
                name: "ContentHash",
                table: "ImagingResults");

            migrationBuilder.DropColumn(
                name: "DicomFilePath",
                table: "ImagingResults");

            migrationBuilder.DropColumn(
                name: "SopInstanceUid",
                table: "ImagingResults");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "ImagingResults");

            migrationBuilder.DropColumn(
                name: "ReceivedAt",
                table: "ImagingRequests");

            migrationBuilder.DropColumn(
                name: "ReceivedByTechnicianId",
                table: "ImagingRequests");

            migrationBuilder.DropColumn(
                name: "RequiredImageCount",
                table: "ImagingRequests");
        }
    }
}
