using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Persistence.DbContexts;

namespace OZE.Persistence.Seed
{
    // Default deposit policy of the service catalog, for every environment.
    // Runs only while nothing has a deposit policy yet, so what the clinic manager sets later is never overwritten.
    // Variants not listed (and services without variants) stay NONE: paid after the service is done.
    public static class ServiceDepositPolicySeeder
    {
        private const string ImplantPurpose = "Chuẩn bị trụ Implant và vật tư";
        private const string BracesPurpose = "Đặt mắc cài / khay niềng";
        private const string CrownPurpose = "Đặt labo làm răng sứ";
        private const string DenturePurpose = "Đặt labo làm hàm";

        // Variant code prefix (or full code), policy, percent, purpose
        private static readonly (string Code, string Policy, decimal Percent, string Purpose)[] Rows =
        {
            ("DV005-", DepositPolicyConstants.Required, 30m, ImplantPurpose),
            ("DV006-", DepositPolicyConstants.Required, 20m, BracesPurpose),
            ("DV012-", DepositPolicyConstants.Allowed, 30m, CrownPurpose),
            ("DV024-08", DepositPolicyConstants.Allowed, 30m, CrownPurpose),
            ("DV024-09", DepositPolicyConstants.Allowed, 30m, DenturePurpose),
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
