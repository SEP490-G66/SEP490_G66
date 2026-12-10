using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OZE.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConfigureServicesByPaymentTable : Migration
    {
        // When each service is paid, from the clinic's payment table (thời điểm thanh toán), with the kinds already offered:
        // trả sau (NONE), đặt cọc 30% before the first session (REQUIRED), each session paid before it is done (STAGED).
        // A rule on a service code covers the service and all its variants; a rule on a variant code then overrides it.
        private const string Rules = @"
DECLARE @Rules TABLE (Code nvarchar(50), IsService bit, Policy nvarchar(20), [Percent] decimal(5,2) NULL, Purpose nvarchar(500));
INSERT INTO @Rules VALUES
    -- Niềng răng
    (N'DV006', 1, N'REQUIRED', 30, N'Đặt cọc, gắn mắc cài, các mốc điều chỉnh, hoàn tất'),
    (N'DV006-03', 0, N'REQUIRED', 30, N'Đặt cọc trước khi sản xuất khay, nhận khay, các đợt tiếp theo'),
    (N'DV006-06', 0, N'REQUIRED', 30, N'Đặt cọc chuẩn bị khí cụ, thu theo giai đoạn'),
    (N'DV014', 1, N'REQUIRED', 30, N'Đặt cọc chuẩn bị khí cụ, thu theo giai đoạn'),
    -- Implant
    (N'DV005', 1, N'REQUIRED', 30, N'Đặt cọc chuẩn bị vật tư, cấy trụ Implant, phục hình răng sứ'),
    -- Bọc răng sứ, dán sứ
    (N'DV012', 1, N'REQUIRED', 30, N'Đặt cọc trước chế tác, thanh toán khi gắn răng'),
    (N'DV012-01', 0, N'REQUIRED', 30, N'Đặt cọc trước chế tác, thanh toán phần còn lại khi gắn răng'),
    (N'DV012-07', 0, N'REQUIRED', 30, N'Đặt cọc trước chế tác mặt dán, thanh toán khi hoàn thành'),
    (N'DV013', 1, N'REQUIRED', 30, N'Đặt cọc trước chế tác mặt dán, thanh toán khi hoàn thành'),
    -- Cầu răng, hàm tháo lắp, inlay / onlay / overlay
    (N'DV024-08', 0, N'REQUIRED', 30, N'Đặt cọc chế tác, thanh toán phần còn lại khi gắn cầu'),
    (N'DV017', 1, N'REQUIRED', 30, N'Đặt cọc chế tác, thanh toán phần còn lại khi gắn cầu'),
    (N'DV024-09', 0, N'REQUIRED', 30, N'Đặt cọc làm hàm, thanh toán phần còn lại khi giao hàm'),
    (N'DV018', 1, N'REQUIRED', 30, N'Đặt cọc làm hàm, thanh toán phần còn lại khi giao hàm'),
    (N'DV022', 1, N'REQUIRED', 30, N'Đặt cọc chế tác miếng phục hình, thanh toán phần còn lại khi gắn'),
    (N'DV009-03', 0, N'REQUIRED', 30, N'Đặt cọc chế tác miếng phục hình, thanh toán phần còn lại khi gắn'),
    -- Paid before it is done
    (N'DV024-01', 0, N'STAGED', NULL, N'Trước khi nhổ, sau khi chốt giá'),
    (N'DV015', 1, N'STAGED', NULL, N'Trước khi nhổ, sau khi chốt giá'),
    (N'DV024-02', 0, N'STAGED', NULL, N'Trước khi thực hiện trám trực tiếp'),
    (N'DV009', 1, N'STAGED', NULL, N'Trước khi thực hiện trám trực tiếp'),
    (N'DV024-03', 0, N'STAGED', NULL, N'Sau khi xác định số răng và vật liệu, trước khi thực hiện'),
    (N'DV024-04', 0, N'STAGED', NULL, N'Trước khi lấy cao răng'),
    (N'DV002', 1, N'STAGED', NULL, N'Trước khi lấy cao răng'),
    (N'DV024-05', 0, N'STAGED', NULL, N'Theo từng buổi hoặc mốc điều trị'),
    (N'DV003', 1, N'STAGED', NULL, N'Theo từng buổi hoặc mốc điều trị'),
    (N'DV024-06', 0, N'STAGED', NULL, N'Trước khi thực hiện liệu trình'),
    (N'DV010', 1, N'STAGED', NULL, N'Trước khi thực hiện liệu trình'),
    (N'DV024-07', 0, N'STAGED', NULL, N'Trước khi thực hiện'),
    (N'DV016', 1, N'STAGED', NULL, N'Trước khi thực hiện'),
    (N'DV024-12', 0, N'STAGED', NULL, N'Thanh toán theo buổi hoặc giai đoạn điều trị'),
    (N'DV021', 1, N'STAGED', NULL, N'Thanh toán theo buổi hoặc giai đoạn điều trị');
    -- Everything else is paid after: exam, imaging, wisdom tooth, gum surgery, gingivitis, artificial root canal

UPDATE v SET DepositPolicy = r.Policy, DepositPercent = r.[Percent], DepositPurpose = r.Purpose
FROM ServiceVariants v
JOIN Services s ON s.Id = v.ServiceId
JOIN @Rules r ON r.IsService = 1 AND s.ServiceCode = r.Code;

UPDATE s SET DepositPolicy = r.Policy, DepositPercent = r.[Percent], DepositPurpose = r.Purpose
FROM Services s
JOIN @Rules r ON r.IsService = 1 AND s.ServiceCode = r.Code;

UPDATE v SET DepositPolicy = r.Policy, DepositPercent = r.[Percent], DepositPurpose = r.Purpose
FROM ServiceVariants v
JOIN @Rules r ON r.IsService = 0 AND v.VariantCode = r.Code;";

        // The rules of ConfigurePaymentTimingByService
        private const string PreviousRules = @"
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
JOIN @Rules r ON r.IsPrefix = 1 AND s.ServiceCode = r.Code;";

        private const string ResetAll = @"
UPDATE Services SET DepositPolicy = N'NONE', DepositPercent = NULL, DepositPurpose = NULL;
UPDATE ServiceVariants SET DepositPolicy = N'NONE', DepositPercent = NULL, DepositPurpose = NULL;";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ResetAll + Rules);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ResetAll + PreviousRules);
        }
    }
}
