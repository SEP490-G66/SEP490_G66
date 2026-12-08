using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;

namespace OZE.Persistence.Seed
{
    // TEMPORARY demo data for the imaging flow (Development only): patients BNCC01..06 with full details and a confirmed
    // visit today with the doctor khoa.tm@oze.vn, so the whole flow can be tested from check-in:
    // check-in -> examination -> imaging order -> desk payment -> imaging queue. Only adds rows; runs once.
    public static class ImagingFlowDemoSeeder
    {
        private const string CodePrefix = "BNCC";
        private const string DoctorEmail = "khoa.tm@oze.vn";
        private const string ExamServiceCode = "DV001";
        private const string Note = "Dữ liệu mẫu luồng chụp chiếu";

        private record PatientRow(int Key, string Name, string Gender, string Birth, string Phone, string Address, string? Email, string Time);

        private static readonly PatientRow[] Patients =
        {
            new(1, "Nguyễn Văn An", "Male", "1990-03-14", "+84931000001", "12 Lê Lợi, Phường Bến Nghé, Quận 1, TP. Hồ Chí Minh", "an.nguyenvan@gmail.com", "08:00"),
            new(2, "Trần Thị Bích Ngọc", "Female", "1995-07-22", "+84931000002", "45 Nguyễn Trãi, Phường 2, Quận 5, TP. Hồ Chí Minh", "ngoc.ttb@gmail.com", "08:15"),
            new(3, "Lê Hoàng Phúc", "Male", "1984-11-05", "+84931000003", "88 Cách Mạng Tháng Tám, Phường 6, Quận 3, TP. Hồ Chí Minh", null, "08:30"),
            new(4, "Phạm Thị Thu Trang", "Female", "2001-01-30", "+84931000004", "23 Phan Xích Long, Phường 2, Quận Phú Nhuận, TP. Hồ Chí Minh", "trang.ptt@yahoo.com", "08:45"),
            new(5, "Võ Minh Quân", "Male", "1978-09-18", "+84931000005", "150 Lý Thường Kiệt, Phường 7, Quận 10, TP. Hồ Chí Minh", null, "09:00"),
            new(6, "Đặng Ngọc Hân", "Female", "2010-05-09", "+84931000006", "7 Trần Hưng Đạo, Phường Phạm Ngũ Lão, Quận 1, TP. Hồ Chí Minh", "han.dangngoc@gmail.com", "09:15"),
        };

        public static async Task SeedAsync(IServiceProvider serviceProvider)
        {
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("ImagingFlowDemoSeeder");
            var db = serviceProvider.GetRequiredService<AppIdentityDbContext>();

            if (await db.Patients.AnyAsync(p => p.PatientCode.StartsWith(CodePrefix)))
            {
                logger.LogInformation("Imaging flow demo data already seeded, skipped.");
                return;
            }

            var doctor = await db.StaffProfiles.FirstOrDefaultAsync(s => db.Users.Any(u => u.Id == s.UserId && u.Email == DoctorEmail));
            var exam = await db.Services.FirstOrDefaultAsync(s => s.ServiceCode == ExamServiceCode);
            if (doctor == null || exam == null)
            {
                logger.LogWarning("Imaging flow demo data skipped: needs the doctor {Email} and the service {Code}.", DoctorEmail, ExamServiceCode);
                return;
            }

            var offset = TimeSpan.FromHours(ClinicTimeConstants.UtcOffsetHours);
            var today = ClinicClock.TodayDate;
            var createdAt = new DateTimeOffset(today.AddDays(-2).ToDateTime(new TimeOnly(20, 0)), offset);

            foreach (var row in Patients)
            {
                var patient = new Patient
                {
                    PatientCode = $"{CodePrefix}{row.Key:D2}",
                    FullName = row.Name,
                    Gender = row.Gender,
                    DateOfBirth = DateOnly.Parse(row.Birth),
                    PhoneNumber = row.Phone,
                    Address = row.Address,
                    Email = row.Email,
                    Notes = Note,
                    CreatedAt = createdAt
                };
                db.Patients.Add(patient);

                var start = TimeOnly.ParseExact(row.Time, "HH:mm");
                var appointment = new Appointment
                {
                    Patient = patient,
                    Doctor = doctor,
                    AppointmentType = AppointmentConstants.BookedType,
                    AppointmentDate = today,
                    TimeSlotStart = start,
                    TimeSlotEnd = start.AddMinutes(30),
                    Status = AppointmentConstants.ConfirmedStatus,
                    Notes = Note,
                    CreatedAt = createdAt
                };
                appointment.ServiceItems.Add(new AppointmentServiceItem { Service = exam, DurationMinutes = 30, PriceAtBooking = exam.ReferencePrice, CreatedAt = createdAt });
                db.Appointments.Add(appointment);
            }

            await db.SaveChangesAsync();
            logger.LogInformation("Imaging flow demo data seeded for {Today}: {Patients} patients with a confirmed visit.", today, Patients.Length);
        }
    }
}
