using Microsoft.EntityFrameworkCore.Migrations;
using OZE.Persistence.Seed;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceHasVariants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SessionTemplate",
                table: "ServiceVariants",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasVariants",
                table: "Services",
                type: "bit",
                nullable: false,
                defaultValue: false);
            // Services with active variants are planned by variant
            migrationBuilder.Sql("UPDATE Services SET HasVariants = 1 WHERE EXISTS (SELECT 1 FROM ServiceVariants v WHERE v.ServiceId = Services.Id AND v.IsActive = 1)");

            // Sample treatment templates, for the services and variants that have none yet; a template saved before in
            // percent (no amounts) is replaced too
            foreach (var code in ServiceSessionTemplateSeed.Codes)
            {
                var json = ServiceSessionTemplateSeed.For(code)!.Replace("'", "''");
                migrationBuilder.Sql($"UPDATE Services SET SessionTemplate = N'{json}' WHERE ServiceCode = '{code}' AND (SessionTemplate IS NULL OR SessionTemplate LIKE '%\"percent\"%') AND HasVariants = 0");
                migrationBuilder.Sql($"UPDATE ServiceVariants SET SessionTemplate = N'{json}' WHERE VariantCode = '{code}' AND SessionTemplate IS NULL");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SessionTemplate",
                table: "ServiceVariants");

            migrationBuilder.DropColumn(
                name: "HasVariants",
                table: "Services");
        }
    }
}
