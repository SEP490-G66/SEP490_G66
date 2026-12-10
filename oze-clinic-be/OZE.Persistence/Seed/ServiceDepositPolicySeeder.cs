using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Persistence.DbContexts;

namespace OZE.Persistence.Seed
{
    // Default payment timing of the service catalog, for every environment (same rules as the migration
    // ConfigureServicesByPaymentTable). Runs only while nothing has a policy yet, so what the clinic manager sets later is
    // never overwritten. Variants not listed (and services without variants) stay NONE: paid after the service is done.
    public static class ServiceDepositPolicySeeder
    {
        private const decimal DepositPercent = 30m;
        private const string Braces = "Đặt cọc, gắn mắc cài, các mốc điều chỉnh, hoàn tất";
        private const string ChildBraces = "Đặt cọc chuẩn bị khí cụ, thu theo giai đoạn";
        private const string Crown = "Đặt cọc trước chế tác, thanh toán khi gắn răng";
        private const string Veneer = "Đặt cọc trước chế tác mặt dán, thanh toán khi hoàn thành";
        private const string Inlay = "Đặt cọc chế tác miếng phục hình, thanh toán phần còn lại khi gắn";

        // Variant code (exact) or code prefix ending in '-': the first row that matches wins, so exact codes come first
        private static readonly (string Code, string Policy, decimal? Percent, string Purpose)[] Rows =
        {
            ("DV006-03", DepositPolicyConstants.Required, DepositPercent, "Đặt cọc trước khi sản xuất khay, nhận khay, các đợt tiếp theo"),
            ("DV006-06", DepositPolicyConstants.Required, DepositPercent, ChildBraces),
            ("DV006-", DepositPolicyConstants.Required, DepositPercent, Braces),
            ("DV014-", DepositPolicyConstants.Required, DepositPercent, ChildBraces),
            ("DV005-", DepositPolicyConstants.Required, DepositPercent, "Đặt cọc chuẩn bị vật tư, cấy trụ Implant, phục hình răng sứ"),
            ("DV012-01", DepositPolicyConstants.Required, DepositPercent, "Đặt cọc trước chế tác, thanh toán phần còn lại khi gắn răng"),
            ("DV012-07", DepositPolicyConstants.Required, DepositPercent, Veneer),
            ("DV012-", DepositPolicyConstants.Required, DepositPercent, Crown),
            ("DV013-", DepositPolicyConstants.Required, DepositPercent, Veneer),
            ("DV024-08", DepositPolicyConstants.Required, DepositPercent, "Đặt cọc chế tác, thanh toán phần còn lại khi gắn cầu"),
            ("DV024-09", DepositPolicyConstants.Required, DepositPercent, "Đặt cọc làm hàm, thanh toán phần còn lại khi giao hàm"),
            ("DV022-", DepositPolicyConstants.Required, DepositPercent, Inlay),
            ("DV009-03", DepositPolicyConstants.Required, DepositPercent, Inlay),
            ("DV009-", DepositPolicyConstants.Staged, null, "Trước khi thực hiện trám trực tiếp"),
            ("DV024-01", DepositPolicyConstants.Staged, null, "Trước khi nhổ, sau khi chốt giá"),
            ("DV024-02", DepositPolicyConstants.Staged, null, "Trước khi thực hiện trám trực tiếp"),
            ("DV024-03", DepositPolicyConstants.Staged, null, "Sau khi xác định số răng và vật liệu, trước khi thực hiện"),
            ("DV024-04", DepositPolicyConstants.Staged, null, "Trước khi lấy cao răng"),
            ("DV002-", DepositPolicyConstants.Staged, null, "Trước khi lấy cao răng"),
            ("DV024-05", DepositPolicyConstants.Staged, null, "Theo từng buổi hoặc mốc điều trị"),
            ("DV003-", DepositPolicyConstants.Staged, null, "Theo từng buổi hoặc mốc điều trị"),
            ("DV024-06", DepositPolicyConstants.Staged, null, "Trước khi thực hiện liệu trình"),
            ("DV010-", DepositPolicyConstants.Staged, null, "Trước khi thực hiện liệu trình"),
            ("DV024-07", DepositPolicyConstants.Staged, null, "Trước khi thực hiện"),
            ("DV024-12", DepositPolicyConstants.Staged, null, "Thanh toán theo buổi hoặc giai đoạn điều trị"),
        };

        public static async Task SeedAsync(IServiceProvider serviceProvider)
        {
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("ServiceDepositPolicySeeder");
            var db = serviceProvider.GetRequiredService<AppIdentityDbContext>();

            var anySet = await db.Services.AnyAsync(s => s.DepositPolicy != DepositPolicyConstants.None)
                || await db.ServiceVariants.AnyAsync(v => v.DepositPolicy != DepositPolicyConstants.None);
            if (anySet)
            {
                logger.LogInformation("Deposit policies already set, skipped.");
                return;
            }

            var now = ClinicClock.UtcNow;
            var variants = await db.ServiceVariants.ToListAsync();
            var updated = 0;
            foreach (var variant in variants)
            {
                var row = Rows.FirstOrDefault(r => r.Code.EndsWith('-')
                    ? variant.VariantCode.StartsWith(r.Code, StringComparison.OrdinalIgnoreCase)
                    : string.Equals(variant.VariantCode, r.Code, StringComparison.OrdinalIgnoreCase));
                if (row.Code == null)
                {
                    continue;
                }

                variant.DepositPolicy = row.Policy;
                variant.DepositPercent = row.Percent;
                variant.DepositPurpose = row.Purpose;
                variant.UpdatedAt = now;
                updated++;
            }

            await db.SaveChangesAsync();
            logger.LogInformation("Deposit policies seeded for {Count} variants.", updated);
        }
    }
}
