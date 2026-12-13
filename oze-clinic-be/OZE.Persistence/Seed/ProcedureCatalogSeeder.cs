using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;

namespace OZE.Persistence.Seed
{
    // The clinic's procedure price list (Catalog.Procedures), for every environment. Built from the treatment services the
    // clinic offers (SampleDataSeeder): a service with variants gives one procedure per active variant, one without gives
    // itself. The exam (DV001) and the imaging services are left out: they are charged on their own, not as procedures.
    // Written only while the list is still empty, so what the clinic manager changes later is never overwritten.
    public static class ProcedureCatalogSeeder
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        public static readonly (string Name, decimal Price)[] Rows =
        {
            // Nhổ răng khôn (DV004), Trồng răng Implant (DV005): no active variant
            ("Nhổ răng khôn", 1500000m),
            ("Trồng răng Implant", 18000000m),
            // Niềng răng thẩm mỹ (DV006)
            ("Niềng răng mắc cài kim loại", 18000000m),
            ("Niềng răng mắc cài sứ", 30000000m),
            ("Niềng răng khay trong", 45000000m),
            ("Niềng răng trẻ em", 12000000m),
            // Bọc răng sứ (DV012)
            ("Răng sứ Katana", 2500000m),
            ("Răng sứ Cercon HT", 4000000m),
            ("Răng sứ Emax", 5500000m),
            ("Răng sứ Nacera", 4500000m),
            ("Răng sứ Emax Press", 6500000m),
            ("Răng sứ Lava Esthetic", 8000000m),
            ("Dán sứ Veneer", 5500000m),
            // Nha khoa tổng quát (DV024)
            ("Nhổ răng thường", 500000m),
            ("Trám răng", 400000m),
            ("Hàn răng", 300000m),
            ("Lấy cao răng", 300000m),
            ("Điều trị tủy răng", 1500000m),
            ("Tẩy trắng răng", 2500000m),
            ("Đính đá vào răng", 350000m),
            ("Cầu răng sứ", 7500000m),
            ("Hàm răng tháo lắp", 3000000m),
            ("Cắt lợi", 1800000m),
            ("Điều trị viêm lợi (viêm nướu)", 500000m),
            ("Điều trị viêm nha chu", 1500000m),
        };

        public static async Task SeedAsync(IServiceProvider serviceProvider)
        {
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("ProcedureCatalogSeeder");
            var db = serviceProvider.GetRequiredService<AppIdentityDbContext>();

            var row = await db.SystemConfigurations.FirstOrDefaultAsync(x => x.ConfigKey == ConfigKeyConstants.ProcedureCatalog);
            var current = string.IsNullOrWhiteSpace(row?.ConfigValue)
                ? new List<ProcedureCatalogItem>()
                : JsonSerializer.Deserialize<List<ProcedureCatalogItem>>(row!.ConfigValue, Json) ?? new List<ProcedureCatalogItem>();
            if (current.Count > 0) return;

            if (row == null)
            {
                row = new SystemConfiguration
                {
                    ConfigKey = ConfigKeyConstants.ProcedureCatalog,
                    DataType = "Json",
                    Description = "Danh mục thủ thuật (quản lý ở trang Thủ thuật)"
                };
                db.SystemConfigurations.Add(row);
            }
            var items = Rows.Select((r, i) => new ProcedureCatalogItem { Id = i + 1, Name = r.Name, Price = r.Price, IsActive = true }).ToList();
            row.ConfigValue = JsonSerializer.Serialize(items, Json);
            row.UpdatedAt = ClinicClock.UtcNow;
            await db.SaveChangesAsync();
            logger.LogInformation("Procedure price list seeded with {Count} procedures.", items.Count);
        }
    }
}
