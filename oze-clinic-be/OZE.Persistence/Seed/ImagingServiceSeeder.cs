using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;

namespace OZE.Persistence.Seed
{
    // Imaging services the doctor can order, for every environment.
    // The service code matches the sample image Id of the X-ray simulator, so a capture returns the picture of that service.
    // A missing service is added; on one already there only the imaging settings still empty are filled in, so what the
    // clinic manager changes later is never overwritten.
    public static class ImagingServiceSeeder
    {
        private const string Teeth = ImagingServiceConstants.AreaTeeth;
        private const string Sides = ImagingServiceConstants.AreaSides;
        private const string Fixed = ImagingServiceConstants.AreaFixed;

        private static readonly (string Code, string Name, string Modality, decimal Price, string AreaMode, string? DefaultArea, string? Options)[] Rows =
        {
            ("PANORAMIC", "Panorama", ImagingCaptureConstants.ModalityPanoramic, 200000m, Fixed, "Hai hàm", null),
            ("CEPHALOMETRIC", "Cephalometric", ImagingCaptureConstants.ModalityCephalometric, 200000m, Fixed, "Sọ nghiêng", null),
            ("ENDODONTIC", "Chụp ống tủy", ImagingCaptureConstants.ModalityPeriapical, 450000m, Teeth, null, null),
            ("ORTHODONTIC_3D", "Chỉnh nha 3D", ImagingCaptureConstants.ModalityCbct, 1000000m, Fixed, "Vùng sọ mặt", null),
            ("SKULL_AP", "Mặt thẳng (AP)", ImagingCaptureConstants.ModalityCephalometric, 500000m, Fixed, "Sọ mặt thẳng", null),
            ("TMJ", "Khớp thái dương hàm", ImagingCaptureConstants.ModalityPanoramic, 380000m, Sides, null, "Bên trái;Bên phải"),
            ("IMPLANT_PLANNING", "Khảo sát Implant", ImagingCaptureConstants.ModalityCbct, 850000m, Teeth, null, null),
            ("CBCT_MAXILLA", "CBCT hàm trên", ImagingCaptureConstants.ModalityCbct, 450000m, Teeth, "Hàm trên", ImagingServiceConstants.JawUpper),
            ("CBCT_MANDIBLE", "CBCT hàm dưới", ImagingCaptureConstants.ModalityCbct, 450000m, Teeth, "Hàm dưới", ImagingServiceConstants.JawLower),
            ("CBCT_BOTH_JAWS", "CBCT hai hàm", ImagingCaptureConstants.ModalityCbct, 750000m, Teeth, "Hai hàm", null),
            ("SINUS_CT", "CT xoang hàm mặt", ImagingCaptureConstants.ModalityCbct, 450000m, Sides, null, "Xoang trái;Xoang phải;Toàn vùng xoang hàm mặt"),
        };

        public static async Task SeedAsync(IServiceProvider serviceProvider)
        {
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("ImagingServiceSeeder");
            var db = serviceProvider.GetRequiredService<AppIdentityDbContext>();

            var codes = Rows.Select(r => r.Code).ToList();
            var existing = await db.Services
                .Where(s => codes.Contains(s.ServiceCode))
                .ToListAsync();

            var now = ClinicClock.UtcNow;
            var added = 0;
            var filled = 0;
            foreach (var row in Rows)
            {
                var service = existing.FirstOrDefault(s => string.Equals(s.ServiceCode, row.Code, StringComparison.OrdinalIgnoreCase));
                if (service == null)
                {
                    db.Services.Add(new Service
                    {
                        ServiceCode = row.Code,
                        ServiceName = row.Name,
                        ReferencePrice = row.Price,
                        RequiredRoomType = RoomTypeConstants.XRay,
                        ImagingModality = row.Modality,
                        ImagingAreaMode = row.AreaMode,
                        ImagingDefaultArea = row.DefaultArea,
                        ImagingAreaOptions = row.Options,
                        DepositPolicy = DepositPolicyConstants.None,
                        IsActive = true,
                        CreatedAt = now
                    });
                    added++;
                    continue;
                }

                // Only the settings of a service added before they existed; a service the manager set up is left alone
                if (service.ImagingModality == null && service.ImagingAreaMode == null)
                {
                    service.ImagingModality = row.Modality;
                    service.ImagingAreaMode = row.AreaMode;
                    service.ImagingDefaultArea = row.DefaultArea;
                    service.ImagingAreaOptions = row.Options;
                    service.UpdatedAt = now;
                    filled++;
                }
                else if (service.ImagingAreaMode == null)
                {
                    service.ImagingAreaMode = row.AreaMode;
                    service.ImagingDefaultArea ??= row.DefaultArea;
                    service.ImagingAreaOptions ??= row.Options;
                    service.UpdatedAt = now;
                    filled++;
                }
            }

            if (added == 0 && filled == 0)
            {
                logger.LogInformation("Imaging services already seeded, skipped.");
                return;
            }

            await db.SaveChangesAsync();
            logger.LogInformation("Imaging services seeded: {Added} added, {Filled} completed.", added, filled);
        }
    }
}
