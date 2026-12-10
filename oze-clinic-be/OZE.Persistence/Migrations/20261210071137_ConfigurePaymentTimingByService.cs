using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConfigurePaymentTimingByService : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ServiceVariants_DepositPolicy",
                table: "ServiceVariants");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Services_DepositPolicy",
                table: "Services");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServiceVariants_DepositPolicy",
                table: "ServiceVariants",
                sql: "[DepositPolicy] IN ('NONE', 'ALLOWED', 'REQUIRED', 'STAGED')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Services_DepositPolicy",
                table: "Services",
                sql: "[DepositPolicy] IN ('NONE', 'ALLOWED', 'REQUIRED', 'STAGED')");

            // When each service is paid (bảng kiểu thu của phòng khám): paid after by default; a 30% deposit before the
            // first session for lab work, braces and wisdom tooth surgery; Implant paid stage by stage
            migrationBuilder.Sql(@"
UPDATE Services SET DepositPolicy = N'NONE', DepositPercent = NULL, DepositPurpose = NULL;
UPDATE ServiceVariants SET DepositPolicy = N'NONE', DepositPercent = NULL, DepositPurpose = NULL;

DECLARE @Rules TABLE (Code nvarchar(50), IsPrefix bit, Policy nvarchar(20), [Percent] decimal(5,2) NULL, Purpose nvarchar(500));
INSERT INTO @Rules VALUES
    (N'DV004', 1, N'REQUIRED', 30, N'Cọc trước khi phẫu thuật, phần còn lại trả sau'),
    (N'DV012', 1, N'REQUIRED', 30, N'Cọc trước khi mài răng, vì phải chế tác ở lab'),
    (N'DV022', 1, N'REQUIRED', 30, N'Cọc trước khi mài răng, vì phải chế tác ở lab'),
    (N'DV009-03', 0, N'REQUIRED', 30, N'Cọc trước khi mài răng, vì phải chế tác ở lab'),
    (N'DV024-08', 0, N'REQUIRED', 30, N'Cọc trước khi lấy dấu'),
    (N'DV024-09', 0, N'REQUIRED', 30, N'Cọc trước khi lấy dấu'),
    (N'DV006', 1, N'REQUIRED', 30, N'Cọc trước khi làm phôi, gắn khí cụ'),
    (N'DV014', 1, N'REQUIRED', 30, N'Cọc trước khi làm phôi, gắn khí cụ'),
    (N'DV005', 1, N'STAGED', NULL, N'Trả trước từng giai đoạn của kế hoạch');

UPDATE v SET DepositPolicy = r.Policy, DepositPercent = r.[Percent], DepositPurpose = r.Purpose
FROM ServiceVariants v
JOIN Services s ON s.Id = v.ServiceId
JOIN @Rules r ON (r.IsPrefix = 1 AND s.ServiceCode = r.Code) OR (r.IsPrefix = 0 AND v.VariantCode = r.Code);

UPDATE s SET DepositPolicy = r.Policy, DepositPercent = r.[Percent], DepositPurpose = r.Purpose
FROM Services s
JOIN @Rules r ON r.IsPrefix = 1 AND s.ServiceCode = r.Code;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE Services SET DepositPolicy = N'NONE', DepositPercent = NULL WHERE DepositPolicy = N'STAGED';
UPDATE ServiceVariants SET DepositPolicy = N'NONE', DepositPercent = NULL WHERE DepositPolicy = N'STAGED';");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ServiceVariants_DepositPolicy",
                table: "ServiceVariants");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Services_DepositPolicy",
                table: "Services");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServiceVariants_DepositPolicy",
                table: "ServiceVariants",
                sql: "[DepositPolicy] IN ('NONE', 'ALLOWED', 'REQUIRED')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Services_DepositPolicy",
                table: "Services",
                sql: "[DepositPolicy] IN ('NONE', 'ALLOWED', 'REQUIRED')");
        }
    }
}
