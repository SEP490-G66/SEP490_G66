using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;
using OZE.Persistence.Repositories;

namespace OZE.Persistence.Seed
{
    // Replaces every patient of the database with 30 made-up ones: 10 new (full profile, a confirmed first visit in the
    // coming days) and 20 returning with 1-4 finished visits in the last 6 months: diagnoses, the procedures done (the
    // visit's service lines), prescriptions, treatment plans, invoices with payments (two still owe money) and X-ray orders
    // with the doctor's reading (no picture files). Five returning patients get a portal account (DemoPatients:Password).
    //
    // First it DELETES all patients, everything linked to them (visits, exams, films, plans, prescriptions, invoices,
    // payments, refunds, documents) and the accounts that are only patients; staff, schedules, rooms, services, settings,
    // cash sessions, bank transactions and the audit log stay. Wipe and load run in one transaction: on any error nothing
    // changes. Picture files already in the imaging storage are not touched.
    //
    // Runs in any environment, only when DemoPatients:Enabled is true, and only once: the SystemConfigurations row
    // Seed.DemoPatients is written at the end, and a second start sees it and stops.
    // Uses the doctors, receptionists, technicians and services already in the database; nothing is invented there.
    public static class DemoPatientSeeder
    {
        public const string EnabledConfigKey = "DemoPatients:Enabled";
        public const string PasswordConfigKey = "DemoPatients:Password";
        public const string MarkerConfigKey = "Seed.DemoPatients";

        public static async Task SeedAsync(IServiceProvider serviceProvider)
        {
            var configuration = serviceProvider.GetService<IConfiguration>();
            if (!bool.TryParse(configuration?[EnabledConfigKey], out var enabled) || !enabled)
            {
                return;
            }

            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DemoPatientSeeder");
            var db = serviceProvider.GetRequiredService<AppIdentityDbContext>();
            if (await db.SystemConfigurations.AnyAsync(x => x.ConfigKey == MarkerConfigKey))
            {
                logger.LogInformation("Demo patients already seeded ({Key} exists), skipped.", MarkerConfigKey);
                return;
            }

            var doctors = await StaffOfRoleAsync(db, RoleConstants.DoctorRole);
            if (doctors.Count == 0)
            {
                logger.LogWarning("Demo patients skipped: there is no active doctor.");
                return;
            }
            var receptionist = (await StaffOfRoleAsync(db, RoleConstants.ReceptionistRole)).FirstOrDefault();
            var technician = (await StaffOfRoleAsync(db, RoleConstants.DentalImagingTechnicianRole)).FirstOrDefault();

            var examCode = (await db.SystemConfigurations
                .Where(x => x.ConfigKey == "Booking.GeneralExamServiceCode")
                .Select(x => x.ConfigValue)
                .FirstOrDefaultAsync())?.Trim();
            var services = await db.Services.Include(s => s.Variants).Where(s => s.IsActive && !s.IsArchived).ToListAsync();
            var exam = services.FirstOrDefault(s => string.Equals(s.ServiceCode, examCode, StringComparison.OrdinalIgnoreCase));
            if (exam == null)
            {
                logger.LogWarning("Demo patients skipped: the exam service of Booking.GeneralExamServiceCode ({Code}) is not active.", examCode);
                return;
            }

            var catalogJson = await db.SystemConfigurations
                .Where(x => x.ConfigKey == ConfigKeyConstants.ProcedureCatalog)
                .Select(x => x.ConfigValue)
                .FirstOrDefaultAsync();
            var catalog = string.IsNullOrWhiteSpace(catalogJson)
                ? new List<ProcedureCatalogItem>()
                : JsonSerializer.Deserialize<List<ProcedureCatalogItem>>(catalogJson, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? new();

            await using var transaction = await db.Database.BeginTransactionAsync();
            var wiped = await WipePatientsAsync(db);
            logger.LogWarning("Demo patients: deleted {Patients} patients and {Accounts} patient accounts with all their data.", wiped.Patients, wiped.Accounts);

            var today = DateOnly.FromDateTime(ClinicClock.Today);
            var busySlots = (await db.Appointments
                    .Where(a => a.AppointmentDate >= today && a.DoctorId != null && a.TimeSlotStart != null
                        && (a.Status == AppointmentConstants.PendingStatus || a.Status == AppointmentConstants.ConfirmedStatus))
                    .Select(a => new { a.DoctorId, a.AppointmentDate, a.TimeSlotStart })
                    .ToListAsync())
                .Select(a => (a.DoctorId!.Value, a.AppointmentDate, a.TimeSlotStart!.Value))
                .ToHashSet();
            var invoiceNumbers = (await db.Invoices.Select(i => i.InvoiceNumber).ToListAsync()).ToHashSet();

            var builder = new Builder(db, today, doctors, receptionist, technician, exam, services, catalog, busySlots, invoiceNumbers, logger);

            // Accounts first: UserManager saves on its own, before the rest of the graph is added
            var password = configuration?[PasswordConfigKey];
            var userManager = serviceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await builder.CreatePatientsAsync(userManager, password);
            await builder.BuildAsync();
            await db.SaveChangesAsync();

            // A planned session booked ahead points at its plan stage once both have ids
            builder.LinkPlanSessions();
            db.SystemConfigurations.Add(new SystemConfiguration
            {
                ConfigKey = MarkerConfigKey,
                ConfigValue = ClinicClock.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                DataType = "String",
                Description = "Đã nạp bệnh nhân ảo (DemoPatientSeeder). Xóa dòng này để nạp lại.",
                UpdatedAt = ClinicClock.UtcNow
            });
            await db.SaveChangesAsync();
            await transaction.CommitAsync();

            logger.LogInformation(
                "Demo patients seeded: {Patients} patients ({Accounts} with an account), {Visits} finished visits, {Upcoming} coming visits, {Films} X-ray orders.",
                builder.PatientCount, builder.AccountCount, builder.VisitCount, builder.UpcomingCount, builder.FilmCount);
        }

        private static Task<List<StaffProfile>> StaffOfRoleAsync(AppIdentityDbContext db, string role) =>
            db.StaffProfiles
                .Where(s => s.IsActive && db.UserRoles.Any(ur => ur.UserId == s.UserId && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == role)))
                .OrderBy(s => s.Id)
                .ToListAsync();

        private static async Task<(int Patients, int Accounts)> WipePatientsAsync(AppIdentityDbContext db)
        {
            var patients = await db.Patients.CountAsync();
            var accounts = await db.Database
                .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM (" + PatientUsersSql + ") AS x")
                .ToListAsync();
            await db.Database.ExecuteSqlRawAsync(WipeSql);
            return (patients, accounts.Single());
        }

        // Accounts that are only patients: role Patient, no staff profile, no other role
        private const string PatientUsersSql = @"
SELECT u.Id FROM [Users] u
WHERE EXISTS (SELECT 1 FROM [AspNetUserRoles] ur JOIN [AspNetRoles] r ON r.Id = ur.RoleId WHERE ur.UserId = u.Id AND r.[Name] = N'Patient')
  AND NOT EXISTS (SELECT 1 FROM [StaffProfiles] s WHERE s.UserId = u.Id)
  AND NOT EXISTS (SELECT 1 FROM [AspNetUserRoles] ur JOIN [AspNetRoles] r ON r.Id = ur.RoleId WHERE ur.UserId = u.Id AND r.[Name] <> N'Patient')";

        // Children before parents; the reference loops (visit <-> plan stage, parent visit, retake, follow-up visit) are cut
        // first. Ids and patient codes start again from 1 / BN000001.
        private const string WipeSql = @"
DECLARE @PatientUsers TABLE (Id nvarchar(450) PRIMARY KEY);
INSERT INTO @PatientUsers (Id) " + PatientUsersSql + @";

UPDATE [Appointments] SET [TreatmentPlanStageId] = NULL, [ParentAppointmentId] = NULL
WHERE [TreatmentPlanStageId] IS NOT NULL OR [ParentAppointmentId] IS NOT NULL;
UPDATE [TreatmentPlanStages] SET [AppointmentId] = NULL WHERE [AppointmentId] IS NOT NULL;
UPDATE [ImagingRequests] SET [RetakeOfRequestId] = NULL WHERE [RetakeOfRequestId] IS NOT NULL;
UPDATE [Examinations] SET [FollowUpAppointmentId] = NULL WHERE [FollowUpAppointmentId] IS NOT NULL;

DELETE FROM [RefundAdjustmentRequests];
DELETE FROM [Payments];
DELETE FROM [InvoiceItems];
DELETE FROM [Invoices];
DELETE FROM [ImagingCaptures];
DELETE FROM [ImagingResults];
DELETE FROM [ImagingRequests];
DELETE FROM [PatientDocuments];
DELETE FROM [DocumentRequests];
DELETE FROM [PrescriptionItems];
DELETE FROM [Prescriptions];
DELETE FROM [ClinicalDiagnoses];
DELETE FROM [ClinicalRecordAddenda];
DELETE FROM [ExaminationToothFindings];
DELETE FROM [FollowUpContacts];
DELETE FROM [AppointmentChangeRequests];
DELETE FROM [TreatmentStageProcedures];
DELETE FROM [TreatmentPlanStages];
DELETE FROM [TreatmentPlans];
DELETE FROM [Examinations];
DELETE FROM [MinorSurgeryProcedures];
DELETE FROM [QueueEntries];
DELETE FROM [AppointmentServices];
DELETE FROM [Appointments];
DELETE FROM [PatientMedicalProfiles];
DELETE FROM [Patients];

DELETE FROM [UserRefreshTokens] WHERE [UserId] IN (SELECT Id FROM @PatientUsers);
DELETE FROM [Notifications]     WHERE [UserId] IN (SELECT Id FROM @PatientUsers);
DELETE FROM [AspNetUserTokens]  WHERE [UserId] IN (SELECT Id FROM @PatientUsers);
DELETE FROM [AspNetUserLogins]  WHERE [UserId] IN (SELECT Id FROM @PatientUsers);
DELETE FROM [AspNetUserClaims]  WHERE [UserId] IN (SELECT Id FROM @PatientUsers);
DELETE FROM [AspNetUserRoles]   WHERE [UserId] IN (SELECT Id FROM @PatientUsers);
DELETE FROM [Users]             WHERE [Id]     IN (SELECT Id FROM @PatientUsers);

DECLARE @reseed nvarchar(max) = N'';
SELECT @reseed += N'DBCC CHECKIDENT (''' + QUOTENAME(t.name) + N''', RESEED, 0) WITH NO_INFOMSGS;' + CHAR(10)
FROM sys.identity_columns ic JOIN sys.tables t ON t.object_id = ic.object_id
WHERE ic.last_value IS NOT NULL
  AND t.name IN (N'Patients', N'PatientMedicalProfiles', N'PatientDocuments', N'DocumentRequests', N'Appointments',
                 N'AppointmentServices', N'AppointmentChangeRequests', N'QueueEntries', N'MinorSurgeryProcedures',
                 N'Examinations', N'ExaminationToothFindings', N'ClinicalDiagnoses', N'ClinicalRecordAddenda',
                 N'FollowUpContacts', N'ImagingRequests', N'ImagingResults', N'ImagingCaptures', N'TreatmentPlans',
                 N'TreatmentPlanStages', N'TreatmentStageProcedures', N'Prescriptions', N'PrescriptionItems',
                 N'Invoices', N'InvoiceItems', N'Payments', N'RefundAdjustmentRequests');
EXEC sp_executesql @reseed;
ALTER SEQUENCE [dbo].[PatientCodeNumbers] RESTART WITH 1;";

        // ---------- The patients ----------

        private sealed record Person(
            string Name, string Gender, string Dob, string Phone, string? Email, string Address, string Blood, string? Insurance,
            string ContactName, string ContactPhone, string? Notes, string[] Background);

        // Background items: "H:" dental history, "C:" condition, "A:" allergy, "M:" medication (title|description)
        private static readonly Person[] Returning =
        {
            new("Nguyễn Văn An", "Male", "1985-03-12", "0912000101", "an.nguyen@example.com", "12 Ngõ 34 Trần Duy Hưng, Trung Hòa, Cầu Giấy, Hà Nội", "O+", "DN4010120000101",
                "Trần Thị Hoa (vợ)", "0912000201", null, new[] { "H:Chảy máu chân răng", "C:Tăng huyết áp", "M:Amlodipin 5mg|Uống mỗi sáng" }),
            new("Trần Thị Bích Ngọc", "Female", "1992-07-25", "0983000102", "ngoc.tran@example.com", "45 Nguyễn Chí Thanh, Láng Thượng, Đống Đa, Hà Nội", "A+", "DN4010120000102",
                "Trần Văn Bình (bố)", "0983000202", "Sợ đau, cần giải thích kỹ trước khi làm thủ thuật.", new[] { "H:Ê buốt răng", "A:Penicillin" }),
            new("Lê Hoàng Minh", "Male", "1998-11-02", "0868000103", "minh.le@example.com", "8 Phạm Văn Đồng, Mai Dịch, Cầu Giấy, Hà Nội", "B+", null,
                "Lê Thị Lan (mẹ)", "0868000203", null, new[] { "H:Từng nhổ răng" }),
            new("Phạm Thu Hà", "Female", "1979-01-18", "0904000104", "ha.pham@example.com", "102 Lạc Long Quân, Bưởi, Tây Hồ, Hà Nội", "AB+", "HT3010120000104",
                "Nguyễn Đức Long (chồng)", "0904000204", null, new[] { "H:Chảy máu chân răng", "C:Tiểu đường", "M:Metformin 500mg|2 lần/ngày sau ăn" }),
            new("Hoàng Đức Thắng", "Male", "1990-05-09", "0977000105", "thang.hoang@example.com", "27 Hoàng Quốc Việt, Nghĩa Đô, Cầu Giấy, Hà Nội", "O-", "DN4010120000105",
                "Hoàng Thị Mai (chị)", "0977000205", null, new[] { "H:Nghiến răng khi ngủ" }),
            new("Vũ Thị Lan Anh", "Female", "2001-09-14", "0359000106", "lananh.vu@example.com", "56 Xuân Thủy, Dịch Vọng Hậu, Cầu Giấy, Hà Nội", "A-", null,
                "Vũ Văn Hải (bố)", "0359000206", null, new[] { "H:Ê buốt răng", "H:Từng niềng răng" }),
            new("Đặng Quốc Bảo", "Male", "1983-12-30", "0918000107", "bao.dang@example.com", "15 Tây Sơn, Quang Trung, Đống Đa, Hà Nội", "B-", "DN4010120000107",
                "Đặng Thị Thu (vợ)", "0918000207", null, new[] { "H:Từng điều trị tủy", "A:Aspirin / NSAIDs" }),
            new("Bùi Thị Hương", "Female", "1968-04-03", "0945000108", null, "201 Minh Khai, Minh Khai, Hai Bà Trưng, Hà Nội", "O+", "HT3010120000108",
                "Bùi Văn Nam (con trai)", "0945000208", "Đi khám cùng con trai.", new[] { "C:Tăng huyết áp", "C:Loãng xương", "M:Losartan 50mg|Uống mỗi sáng" }),
            new("Ngô Thanh Tùng", "Male", "1995-08-21", "0386000109", "tung.ngo@example.com", "9 Lê Văn Lương, Nhân Chính, Thanh Xuân, Hà Nội", "A+", null,
                "Ngô Thị Yến (mẹ)", "0386000209", null, new[] { "H:Ê buốt răng" }),
            new("Đỗ Minh Châu", "Female", "1988-02-11", "0936000110", "chau.do@example.com", "33 Kim Mã, Kim Mã, Ba Đình, Hà Nội", "B+", "DN4010120000110",
                "Đỗ Văn Khoa (chồng)", "0936000210", null, new[] { "H:Từng nhổ răng", "A:Thuốc tê (Lidocaine)|Từng bị chóng mặt sau gây tê" }),
            new("Phan Văn Hùng", "Male", "1975-06-27", "0903000111", null, "78 Giải Phóng, Đồng Tâm, Hai Bà Trưng, Hà Nội", "O+", "HT3010120000111",
                "Phan Thị Ngân (vợ)", "0903000211", "Hút thuốc lá khoảng 10 điếu/ngày.", new[] { "H:Chảy máu chân răng", "C:Bệnh tim mạch", "M:Aspirin 81mg|Uống mỗi tối" }),
            new("Trịnh Thùy Linh", "Female", "1999-10-05", "0372000112", "linh.trinh@example.com", "5 Trần Thái Tông, Dịch Vọng, Cầu Giấy, Hà Nội", "AB-", null,
                "Trịnh Văn Tâm (bố)", "0372000212", null, Array.Empty<string>()),
            new("Lý Gia Huy", "Male", "1993-03-19", "0961000113", "huy.ly@example.com", "64 Nguyễn Trãi, Thượng Đình, Thanh Xuân, Hà Nội", "B+", "DN4010120000113",
                "Lý Thị Hạnh (chị)", "0961000213", null, new[] { "H:Từng phẫu thuật răng miệng" }),
            new("Mai Phương Thảo", "Female", "1986-12-08", "0889000114", "thao.mai@example.com", "17 Láng Hạ, Thành Công, Ba Đình, Hà Nội", "A+", "DN4010120000114",
                "Mai Văn Phúc (bố)", "0889000214", null, new[] { "H:Ê buốt răng", "C:Hen suyễn / bệnh phổi", "M:Ventolin xịt|Khi lên cơn khó thở" }),
            new("Cao Văn Sơn", "Male", "1972-09-23", "0913000115", null, "90 Nguyễn Văn Cừ, Bồ Đề, Long Biên, Hà Nội", "O+", "HT3010120000115",
                "Cao Thị Hằng (vợ)", "0913000215", null, new[] { "H:Từng điều trị tủy", "C:Tiểu đường" }),
            new("Đinh Ngọc Mai", "Female", "1997-05-30", "0397000116", "mai.dinh@example.com", "22 Trần Đăng Ninh, Dịch Vọng, Cầu Giấy, Hà Nội", "B-", null,
                "Đinh Văn Lực (bố)", "0397000216", null, new[] { "H:Ê buốt răng" }),
            new("Hà Quang Vinh", "Male", "1989-07-07", "0985000117", "vinh.ha@example.com", "11 Hồ Tùng Mậu, Mai Dịch, Cầu Giấy, Hà Nội", "A-", "DN4010120000117",
                "Hà Thị Nhung (vợ)", "0985000217", null, new[] { "H:Nghiến răng khi ngủ", "H:Đau khớp thái dương hàm" }),
            new("Tạ Thị Kim Oanh", "Female", "1981-11-16", "0948000118", "oanh.ta@example.com", "140 Bạch Mai, Cầu Dền, Hai Bà Trưng, Hà Nội", "O+", "HT3010120000118",
                "Tạ Văn Định (chồng)", "0948000218", null, new[] { "H:Chảy máu chân răng", "C:Bệnh tuyến giáp", "M:Levothyroxin 50mcg|Uống lúc đói buổi sáng" }),
            new("Lương Minh Khang", "Male", "2003-01-29", "0326000119", "khang.luong@example.com", "3 Hoàng Hoa Thám, Thụy Khuê, Tây Hồ, Hà Nội", "B+", null,
                "Lương Thị Duyên (mẹ)", "0326000219", null, new[] { "A:Amoxicillin" }),
            new("Kiều Thanh Tâm", "Female", "1991-04-12", "0931000120", "tam.kieu@example.com", "49 Đội Cấn, Đội Cấn, Ba Đình, Hà Nội", "A+", "DN4010120000120",
                "Kiều Văn Thái (anh)", "0931000220", null, new[] { "H:Từng nhổ răng", "C:Đang cho con bú" }),
        };

        private static readonly Person[] Newcomers =
        {
            new("Nguyễn Thị Thu Trang", "Female", "1994-06-15", "0914000301", "trang.nguyen@example.com", "21 Nguyễn Khang, Yên Hòa, Cầu Giấy, Hà Nội", "O+", null,
                "Nguyễn Văn Tiến (chồng)", "0914000401", null, new[] { "H:Ê buốt răng" }),
            new("Trần Văn Đức", "Male", "1987-10-02", "0982000302", "duc.tran@example.com", "6 Chùa Bộc, Quang Trung, Đống Đa, Hà Nội", "A+", "DN4010120000302",
                "Trần Thị Hồng (vợ)", "0982000402", null, Array.Empty<string>()),
            new("Lê Thị Mỹ Duyên", "Female", "2000-02-28", "0357000303", "duyen.le@example.com", "88 Trường Chinh, Phương Mai, Đống Đa, Hà Nội", "B+", null,
                "Lê Văn Toàn (bố)", "0357000403", null, new[] { "A:Latex (găng cao su)" }),
            new("Phạm Quang Huy", "Male", "1978-08-08", "0902000304", null, "14 Hàng Bài, Hàng Bài, Hoàn Kiếm, Hà Nội", "AB+", "HT3010120000304",
                "Phạm Thị Vân (vợ)", "0902000404", null, new[] { "C:Tăng huyết áp", "M:Amlodipin 5mg|Uống mỗi sáng" }),
            new("Võ Ngọc Hân", "Female", "1996-12-20", "0976000305", "han.vo@example.com", "37 Hai Bà Trưng, Tràng Tiền, Hoàn Kiếm, Hà Nội", "O-", null,
                "Võ Văn Thành (bố)", "0976000405", null, new[] { "H:Từng niềng răng" }),
            new("Đoàn Minh Tuấn", "Male", "1984-04-04", "0869000306", "tuan.doan@example.com", "52 Ngọc Khánh, Giảng Võ, Ba Đình, Hà Nội", "B-", "DN4010120000306",
                "Đoàn Thị Phương (vợ)", "0869000406", null, new[] { "H:Nghiến răng khi ngủ" }),
            new("Hồ Thị Thanh Xuân", "Female", "1970-09-10", "0947000307", null, "120 Thái Hà, Trung Liệt, Đống Đa, Hà Nội", "A+", "HT3010120000307",
                "Hồ Văn Kiên (con trai)", "0947000407", null, new[] { "C:Tiểu đường", "C:Loãng xương" }),
            new("Châu Gia Bảo", "Male", "2005-05-05", "0388000308", "bao.chau@example.com", "9 Phan Đình Phùng, Quán Thánh, Ba Đình, Hà Nội", "O+", null,
                "Châu Thị Liên (mẹ)", "0388000408", "Sinh viên, muốn tư vấn niềng răng.", Array.Empty<string>()),
            new("Lâm Thị Bảo Ngân", "Female", "1989-03-03", "0935000309", "ngan.lam@example.com", "75 Khâm Thiên, Phương Liên, Đống Đa, Hà Nội", "B+", "DN4010120000309",
                "Lâm Văn Hòa (chồng)", "0935000409", null, new[] { "C:Đang mang thai|Thai 20 tuần" }),
            new("Quách Văn Long", "Male", "1966-11-11", "0915000310", null, "18 Ngô Gia Tự, Đức Giang, Long Biên, Hà Nội", "O+", "HT3010120000310",
                "Quách Thị Hà (vợ)", "0915000410", null, new[] { "H:Từng nhổ răng", "C:Bệnh tim mạch", "A:Iod" }),
        };

        // Complaint, note shown on the coming visit of each new patient
        private static readonly string[] NewcomerReasons =
        {
            "Ê buốt răng hàm khi uống nước lạnh",
            "Khám tổng quát, lấy cao răng",
            "Răng khôn hàm dưới mọc, đau âm ỉ",
            "Răng hàm lung lay, chảy máu chân răng",
            "Tư vấn tẩy trắng răng",
            "Đau khớp hàm khi nhai, nghiến răng ban đêm",
            "Mất răng hàm dưới, tư vấn trồng răng",
            "Tư vấn niềng răng",
            "Khám răng định kỳ khi mang thai",
            "Hàm giả cũ bị lỏng, tư vấn làm lại",
        };

        // ---------- Builder ----------

        private enum Kind { Scaling, Filling, Wisdom, RootCanal, Periodontitis, Crown, Whitening, Recheck }

        // One visit of a returning patient: kind, day (negative = past), tooth; RootCanal uses Day2 for its second session
        // (a positive Day2 = the session is still ahead, booked and confirmed). Owe = part of the bill still unpaid.
        private sealed record Plan(Kind Kind, int Day, string? Tooth = null, int? Day2 = null, decimal Owe = 0m);

        private static readonly Plan[][] Histories =
        {
            new[] { new Plan(Kind.Scaling, -170), new Plan(Kind.Filling, -95, "36"), new Plan(Kind.Recheck, -20) },
            new[] { new Plan(Kind.RootCanal, -120, "46", -106) },
            new[] { new Plan(Kind.Wisdom, -60, "38"), new Plan(Kind.Recheck, -53) },
            new[] { new Plan(Kind.Periodontitis, -150), new Plan(Kind.Scaling, -30) },
            new[] { new Plan(Kind.Crown, -45, "11") },
            new[] { new Plan(Kind.Filling, -80, "26"), new Plan(Kind.Filling, -12, "16") },
            new[] { new Plan(Kind.RootCanal, -18, "36", 9) },
            new[] { new Plan(Kind.Scaling, -175) },
            new[] { new Plan(Kind.Whitening, -65) },
            new[] { new Plan(Kind.Wisdom, -140, "48"), new Plan(Kind.Scaling, -40) },
            new[] { new Plan(Kind.Periodontitis, -90), new Plan(Kind.Recheck, -60), new Plan(Kind.Scaling, -6) },
            new[] { new Plan(Kind.Filling, -25, "46") },
            new[] { new Plan(Kind.Crown, -110, "21"), new Plan(Kind.Recheck, -100) },
            new[] { new Plan(Kind.Scaling, -130), new Plan(Kind.Wisdom, -70, "38"), new Plan(Kind.Recheck, -63), new Plan(Kind.Filling, -15, "47") },
            new[] { new Plan(Kind.RootCanal, -160, "26", -146) },
            new[] { new Plan(Kind.Whitening, -100), new Plan(Kind.Scaling, -10) },
            new[] { new Plan(Kind.Filling, -50, "37") },
            new[] { new Plan(Kind.Periodontitis, -30, Owe: 500000m) },
            new[] { new Plan(Kind.Scaling, -85), new Plan(Kind.Crown, -22, "12") },
            new[] { new Plan(Kind.Wisdom, -8, "48", Owe: 700000m) },
        };

        // Returning patients (by index) who get a portal account
        private static readonly int[] WithAccount = { 0, 1, 2, 4, 6 };

        private static readonly string[] VisitTimes = { "08:00", "08:30", "09:00", "09:30", "10:00", "10:30", "13:30", "14:00", "14:30", "15:00", "15:30", "16:00" };

        private sealed class Builder
        {
            private static readonly TimeSpan Offset = TimeSpan.FromHours(ClinicTimeConstants.UtcOffsetHours);

            private readonly AppIdentityDbContext _db;
            private readonly DateOnly _today;
            private readonly List<StaffProfile> _doctors;
            private readonly StaffProfile? _receptionist;
            private readonly StaffProfile? _technician;
            private readonly Service _exam;
            private readonly List<Service> _services;
            private readonly List<ProcedureCatalogItem> _catalog;
            private readonly HashSet<(int, DateOnly, TimeOnly)> _busySlots;
            private readonly HashSet<string> _invoiceNumbers;
            private readonly ILogger _logger;

            private readonly List<(Patient Patient, Person Person, string? UserId)> _returning = new();
            private readonly List<(Patient Patient, Person Person)> _newcomers = new();
            private readonly List<(Appointment Visit, TreatmentPlanStage Stage)> _planSessions = new();
            private int _invoiceCounter = 900000;
            private int _receiptCounter;
            private int _timeIndex;

            public Builder(AppIdentityDbContext db, DateOnly today, List<StaffProfile> doctors, StaffProfile? receptionist, StaffProfile? technician,
                Service exam, List<Service> services, List<ProcedureCatalogItem> catalog, HashSet<(int, DateOnly, TimeOnly)> busySlots,
                HashSet<string> invoiceNumbers, ILogger logger)
            {
                _db = db;
                _today = today;
                _doctors = doctors;
                _receptionist = receptionist;
                _technician = technician;
                _exam = exam;
                _services = services;
                _catalog = catalog;
                _busySlots = busySlots;
                _invoiceNumbers = invoiceNumbers;
                _logger = logger;
            }

            public int PatientCount => _returning.Count + _newcomers.Count;
            public int AccountCount => _returning.Count(r => r.UserId != null);
            public int VisitCount { get; private set; }
            public int UpcomingCount { get; private set; }
            public int FilmCount { get; private set; }

            private string? DeskUserId => _receptionist?.UserId;

            public async Task CreatePatientsAsync(UserManager<ApplicationUser> userManager, string? password)
            {
                if (string.IsNullOrWhiteSpace(password))
                {
                    _logger.LogWarning("{Key} is empty: the demo patients get no portal account.", PasswordConfigKey);
                }

                for (var i = 0; i < Returning.Length; i++)
                {
                    var person = Returning[i];
                    string? userId = null;
                    if (!string.IsNullOrWhiteSpace(password) && WithAccount.Contains(i))
                    {
                        userId = await CreateAccountAsync(userManager, person, password, -200 + i);
                    }
                    var patient = await NewPatientAsync(person, -200 + i * 3, userId);
                    _returning.Add((patient, person, userId));
                }

                for (var i = 0; i < Newcomers.Length; i++)
                {
                    var person = Newcomers[i];
                    _newcomers.Add((await NewPatientAsync(person, -6 + i % 5, null), person));
                }
            }

            private async Task<string?> CreateAccountAsync(UserManager<ApplicationUser> userManager, Person person, string password, int day)
            {
                var phone = ToE164(person.Phone);
                if (await userManager.FindByNameAsync(phone) != null)
                {
                    _logger.LogWarning("Demo account for {Name} skipped: the phone number is already used.", person.Name);
                    return null;
                }

                // Same shape as an account that finished the sign-up OTP (AuthService)
                var user = new ApplicationUser
                {
                    Id = Guid.NewGuid().ToString(),
                    UserName = phone,
                    PhoneNumber = phone,
                    PhoneNumberConfirmed = true,
                    Email = person.Email,
                    EmailConfirmed = person.Email != null,
                    LockoutEnabled = true,
                    LockoutEnd = null,
                    CreatedAt = At(day, "20:00"),
                    SecurityStamp = Guid.NewGuid().ToString()
                };
                user.PasswordHash = userManager.PasswordHasher.HashPassword(user, password);
                var created = await userManager.CreateAsync(user);
                if (!created.Succeeded)
                {
                    throw new InvalidOperationException("Demo account not created: " + string.Join(", ", created.Errors.Select(e => e.Description)));
                }
                var role = await userManager.AddToRoleAsync(user, RoleConstants.PatientRole);
                if (!role.Succeeded)
                {
                    throw new InvalidOperationException("Demo account role not added: " + string.Join(", ", role.Errors.Select(e => e.Description)));
                }
                return user.Id;
            }

            private async Task<Patient> NewPatientAsync(Person person, int createdDay, string? userId)
            {
                var createdAt = At(createdDay, "09:00");
                var patient = new Patient
                {
                    UserId = userId,
                    PatientCode = await PatientCodeSequence.NextAsync(_db),
                    FullName = person.Name,
                    PhoneNumber = ToE164(person.Phone),
                    Email = person.Email,
                    DateOfBirth = DateOnly.ParseExact(person.Dob, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Gender = person.Gender,
                    Address = person.Address,
                    InsuranceNumber = person.Insurance,
                    EmergencyContactName = person.ContactName,
                    EmergencyContactPhone = person.ContactPhone,
                    BloodType = person.Blood,
                    Notes = person.Notes,
                    IsProvisional = false,
                    CreatedAt = createdAt
                };

                foreach (var item in person.Background)
                {
                    var type = item[..2] switch
                    {
                        "H:" => "History",
                        "C:" => "Condition",
                        "A:" => "Allergy",
                        _ => "Medication"
                    };
                    var parts = item[2..].Split('|');
                    patient.MedicalProfiles.Add(new PatientMedicalProfile
                    {
                        RecordType = type,
                        Title = parts[0],
                        // The doctor side tells dental history apart from conditions by this exact description
                        Description = type == "History" ? "Tiền sử nha khoa" : parts.Length > 1 ? parts[1] : null,
                        Severity = type == "Allergy" ? "Moderate" : null,
                        Status = "Active",
                        CreatedByUserId = DeskUserId,
                        CreatedAt = createdAt
                    });
                }

                _db.Patients.Add(patient);
                return patient;
            }

            public async Task BuildAsync()
            {
                for (var i = 0; i < _returning.Count; i++)
                {
                    var (patient, _, userId) = _returning[i];
                    var doctor = _doctors[i % _doctors.Count];
                    Appointment? previous = null;
                    foreach (var plan in Histories[i])
                    {
                        previous = await VisitAsync(patient, doctor, plan, previous, userId);
                    }
                }

                for (var i = 0; i < _newcomers.Count; i++)
                {
                    var (patient, _) = _newcomers[i];
                    var reason = NewcomerReasons[i % NewcomerReasons.Length];
                    Upcoming(patient, _doctors[(i + 1) % _doctors.Count], 1 + i % 10, new[] { Of(_exam) }, "Khám lần đầu: " + reason);
                }
            }

            public void LinkPlanSessions()
            {
                foreach (var (visit, stage) in _planSessions)
                {
                    visit.TreatmentPlanStageId = stage.Id;
                }
            }

            // ---------- Visits ----------

            private async Task<Appointment> VisitAsync(Patient patient, StaffProfile doctor, Plan plan, Appointment? previous, string? userId)
            {
                var tooth = plan.Tooth;
                switch (plan.Kind)
                {
                    case Kind.Scaling:
                    {
                        var visit = Finished(patient, doctor, plan.Day, new[] { Of(_exam), Proc("Lấy cao răng") },
                            "Khám định kỳ, chảy máu chân răng khi chải răng",
                            "Cao răng nhiều ở mặt trong răng cửa dưới, lợi đỏ, chảy máu khi thăm khám. Đã lấy cao răng và đánh bóng. Chải răng 2 lần/ngày bằng bàn chải lông mềm, dùng chỉ nha khoa mỗi tối.",
                            ("K03.6", "Cao răng", null), ("K05.1", "Viêm lợi mạn tính", null));
                        FollowUp(visit, _today.AddDays(plan.Day).AddMonths(6), "Khám định kỳ, lấy cao răng", recall: true);
                        Bill(visit, plan.Owe);
                        return visit;
                    }
                    case Kind.Filling:
                    {
                        var visit = Finished(patient, doctor, plan.Day, new[] { Of(_exam), Proc("Trám răng", "Hàn răng") },
                            $"Ê buốt răng {tooth} khi ăn đồ ngọt, uống nước lạnh",
                            $"Răng {tooth} sâu mặt nhai, lỗ sâu chưa vào tủy (phim quanh chóp). Đã nạo ngà sâu và trám composite. Tránh ăn nhai mạnh bên trám trong 24 giờ.",
                            ("K02.1", "Sâu ngà răng", tooth));
                        Film(visit, doctor, plan.Day, Periapical(), $"Răng {tooth}", "Đánh giá độ sâu lỗ sâu",
                            $"Lỗ sâu mặt nhai răng {tooth} lan tới ngà, chưa thấy tổn thương vùng chóp.");
                        Bill(visit, plan.Owe);
                        return visit;
                    }
                    case Kind.Wisdom:
                    {
                        var visit = Finished(patient, doctor, plan.Day, new[] { Of(_exam), Proc("Nhổ răng khôn") },
                            $"Răng khôn {tooth} mọc lệch, sưng đau khi nhai",
                            $"Răng {tooth} mọc lệch gần 45 độ, lợi trùm viêm. Đã nhổ răng dưới gây tê, khâu 2 mũi. Cắn gạc 30 phút, chườm lạnh ngày đầu, ăn đồ mềm nguội 2-3 ngày, không hút thuốc trong 3 ngày.",
                            ("K01.1", "Răng mọc ngầm, mọc lệch", tooth));
                        Film(visit, doctor, plan.Day, Panorama(), "Hai hàm", "Đánh giá vị trí răng khôn và ống thần kinh",
                            $"Răng {tooth} mọc lệch gần, chân răng cách ống thần kinh răng dưới khoảng 2 mm.");
                        Prescribe(visit, ("Amoxicillin 500mg", "1 viên", "3 lần/ngày sau ăn", "5 ngày", 15, "Uống đủ liều, không tự ngưng"),
                            ("Paracetamol 500mg", "1 viên", "Khi đau, cách nhau ít nhất 6 giờ", "3 ngày", 8, null));
                        FollowUp(visit, _today.AddDays(plan.Day + 7), "Cắt chỉ sau nhổ răng khôn");
                        Bill(visit, plan.Owe);
                        return visit;
                    }
                    case Kind.Periodontitis:
                    {
                        var visit = Finished(patient, doctor, plan.Day, new[] { Of(_exam), Proc("Điều trị viêm nha chu", "Lấy cao răng") },
                            "Lợi sưng, chảy máu, răng hàm lung lay nhẹ",
                            "Túi nha chu sâu 4-5 mm vùng răng hàm hai bên, tiêu xương ngang nhẹ trên phim. Đã làm sạch cao răng dưới lợi và bơm rửa túi lợi. Súc miệng Chlorhexidine 2 tuần, tái khám sau 1 tháng.",
                            ("K05.3", "Viêm nha chu mạn tính", null), ("K03.6", "Cao răng", null));
                        Film(visit, doctor, plan.Day, Panorama(), "Hai hàm", "Đánh giá mức tiêu xương ổ răng",
                            "Tiêu xương ngang mức độ nhẹ vùng răng hàm hai hàm, chưa thấy tổn thương chóp.");
                        Prescribe(visit, ("Nước súc miệng Chlorhexidine 0,12%", "15 ml", "2 lần/ngày sau đánh răng", "14 ngày", 1, "Súc 30 giây rồi nhổ, không nuốt"));
                        FollowUp(visit, _today.AddDays(plan.Day + 30), "Tái khám viêm nha chu");
                        Bill(visit, plan.Owe);
                        return visit;
                    }
                    case Kind.Crown:
                    {
                        var visit = Finished(patient, doctor, plan.Day, new[] { Of(_exam), Proc("Răng sứ Katana", "Răng sứ", "Bọc răng sứ") },
                            $"Răng {tooth} mẻ góc do va chạm, muốn phục hình thẩm mỹ",
                            $"Răng {tooth} vỡ góc cắt, tủy còn sống, không đau. Đã mài và gắn mão sứ. Không cắn đồ quá cứng bằng răng cửa.",
                            ("S02.5", "Gãy răng", tooth));
                        Film(visit, doctor, plan.Day, Periapical(), $"Răng {tooth}", "Kiểm tra chân răng trước khi bọc sứ",
                            $"Chân răng {tooth} nguyên vẹn, không thấy đường gãy dưới lợi.");
                        Bill(visit, plan.Owe);
                        return visit;
                    }
                    case Kind.Whitening:
                    {
                        var visit = Finished(patient, doctor, plan.Day, new[] { Of(_exam), Proc("Tẩy trắng răng", "Tẩy trắng") },
                            "Răng ố vàng, muốn làm trắng răng",
                            "Răng nhiễm màu ngoại sinh do cà phê, men răng tốt. Đã lấy cao răng và tẩy trắng tại phòng khám. Tránh đồ ăn uống có màu trong 48 giờ.",
                            ("K03.7", "Thay đổi màu mô cứng của răng", null));
                        Bill(visit, plan.Owe);
                        return visit;
                    }
                    case Kind.Recheck:
                    {
                        var visit = Finished(patient, doctor, plan.Day, new[] { Of(_exam) },
                            "Tái khám sau điều trị",
                            "Vùng điều trị lành tốt, không đau, không sưng. Tiếp tục vệ sinh răng miệng như hướng dẫn.",
                            ("Z09", "Khám theo dõi sau điều trị", null));
                        visit.ParentAppointment = previous;
                        if (previous?.Examination is { } before && before.FollowUpDate != null && before.FollowUpAppointment == null)
                        {
                            before.FollowUpAppointment = visit;
                        }
                        Bill(visit, plan.Owe);
                        return visit;
                    }
                    default:
                        return await RootCanalAsync(patient, doctor, plan, userId);
                }
            }

            // Two sessions of one plan: 1. lấy tủy (with the film), 2. trám bít ống tủy + bọc mão sứ. A positive Day2 leaves
            // session 2 ahead, booked and confirmed.
            private async Task<Appointment> RootCanalAsync(Patient patient, StaffProfile doctor, Plan plan, string? userId)
            {
                var tooth = plan.Tooth;
                var rootCanal = Proc("Điều trị tủy răng", "Điều trị tủy");
                var crown = Proc("Răng sứ Katana", "Răng sứ", "Bọc răng sứ");

                var first = Finished(patient, doctor, plan.Day, new[] { Of(_exam), rootCanal },
                    $"Đau nhức răng {tooth} về đêm, đau lan lên thái dương",
                    $"Răng {tooth} sâu lớn thông tủy, gõ đau. Đã mở tủy, lấy tủy và đặt thuốc. Tránh nhai bên răng {tooth} đến buổi sau.",
                    ("K04.0", "Viêm tủy răng không hồi phục", tooth));
                Film(first, doctor, plan.Day, Periapical(), $"Răng {tooth}", "Đánh giá ống tủy và vùng chóp",
                    $"Răng {tooth} có 3 ống tủy, dây chằng quanh chóp giãn nhẹ.");
                Prescribe(first, ("Ibuprofen 400mg", "1 viên", "Khi đau, cách nhau ít nhất 6 giờ", "3 ngày", 6, "Uống sau ăn"));

                var secondDay = plan.Day2 ?? plan.Day + 14;
                var done = secondDay < 0;
                var treatment = new TreatmentPlan
                {
                    Examination = first.Examination!,
                    Patient = patient,
                    CreatedByDoctor = doctor,
                    PlanName = $"Điều trị tủy và bọc sứ răng {tooth}",
                    Description = $"Lấy tủy, trám bít ống tủy rồi bọc mão sứ để bảo vệ răng {tooth}.",
                    TotalStages = 2,
                    EstimatedTotalCost = rootCanal.Price + crown.Price,
                    Status = done ? TreatmentPlanConstants.Completed : TreatmentPlanConstants.InProgress,
                    ApprovedAt = At(plan.Day, "09:40"),
                    CreatedAt = At(plan.Day, "09:30")
                };
                var stage1 = Stage(treatment, 1, "Lấy tủy, đặt thuốc", rootCanal, plan.Day, first, doctor,
                    ($"Lấy tủy răng {tooth}", "răng", 1, rootCanal.Price), ("Đặt thuốc ống tủy", "lần", 1, 0m));
                _db.TreatmentPlans.Add(treatment);
                FollowUp(first, _today.AddDays(secondDay), $"Buổi 2: trám bít ống tủy và bọc sứ răng {tooth}");
                Bill(first, 0m, treatment, new Dictionary<Line, TreatmentPlanStage> { [rootCanal] = stage1 });

                if (done)
                {
                    var second = Finished(patient, doctor, secondDay, new[] { crown },
                        $"Điều trị tủy răng {tooth} - buổi 2",
                        $"Răng {tooth} hết đau. Đã trám bít ống tủy và gắn mão sứ. Không nhai đồ quá cứng bên răng {tooth}.",
                        ("K04.0", "Viêm tủy răng không hồi phục - đã điều trị tủy", tooth));
                    second.ParentAppointment = first;
                    first.Examination!.FollowUpAppointment = second;
                    var stage2 = Stage(treatment, 2, "Trám bít ống tủy, bọc mão sứ", crown, secondDay, second, doctor,
                        ($"Trám bít ống tủy răng {tooth}", "răng", 1, 0m), ($"Mão sứ răng {tooth}", "răng", 1, crown.Price));
                    Bill(second, plan.Owe, treatment, new Dictionary<Line, TreatmentPlanStage> { [crown] = stage2 });
                    return second;
                }

                var stage = Stage(treatment, 2, "Trám bít ống tủy, bọc mão sứ", crown, secondDay, null, null);
                stage.AssignedDoctor = doctor;
                var session = Upcoming(patient, doctor, secondDay, new[] { crown }, $"Buổi 2 kế hoạch: trám bít ống tủy và bọc sứ răng {tooth}",
                    byUserId: userId);
                session.ParentAppointment = first;
                first.Examination!.FollowUpAppointment = session;
                stage.Appointment = session;
                _planSessions.Add((session, stage));
                return first;
            }

            private Appointment Finished(Patient patient, StaffProfile doctor, int day, Line[] lines, string complaint, string notes,
                params (string Code, string Name, string? Tooth)[] diagnoses)
            {
                day = SkipSunday(day, -1);
                var time = NextTime();
                var start = At(day, time);
                var visit = NewAppointment(patient, doctor, day, time, lines, AppointmentConstants.CompletedStatus, complaint, DeskUserId);
                visit.CheckInAt = start.AddMinutes(-10);
                visit.UpdatedAt = start.AddMinutes(50);

                // Visits older than a month are locked, as the doctor does once the record is final
                var locked = day < -30;
                var exam = new Examination
                {
                    Patient = patient,
                    Doctor = doctor,
                    ChiefComplaint = complaint,
                    ClinicalNotes = notes,
                    ExaminationStatus = locked ? ExaminationConstants.Locked : ExaminationConstants.Completed,
                    LockedAt = locked ? start.AddDays(1) : null,
                    LockedByUserId = locked ? doctor.UserId : null,
                    CreatedAt = start,
                    UpdatedAt = start.AddMinutes(45)
                };
                foreach (var (diagnosis, index) in diagnoses.Select((d, i) => (d, i)))
                {
                    exam.Diagnoses.Add(new ClinicalDiagnosis
                    {
                        DiagnosisCode = diagnosis.Code,
                        DiagnosisName = diagnosis.Name,
                        Description = diagnosis.Tooth != null ? $"Răng {diagnosis.Tooth}" : null,
                        Teeth = diagnosis.Tooth,
                        IsPrimary = index == 0,
                        DiagnosedByDoctor = doctor,
                        CreatedAt = start.AddMinutes(15)
                    });
                }
                visit.Examination = exam;

                // The waiting line of the day, finished
                visit.QueueEntries.Add(new QueueEntry
                {
                    QueueType = QueueConstants.ExaminationType,
                    QueueNumber = 1 + VisitCount % 20,
                    Status = QueueConstants.Completed,
                    AssignedStaff = doctor,
                    StartedAt = start,
                    ElapsedSeconds = 40 * 60,
                    CompletedAt = start.AddMinutes(40),
                    CreatedAt = start.AddMinutes(-10)
                });
                VisitCount++;
                return visit;
            }

            private Appointment Upcoming(Patient patient, StaffProfile doctor, int day, Line[] lines, string notes, string? byUserId = null)
            {
                day = SkipSunday(day, 1);
                var date = _today.AddDays(day);
                var time = VisitTimes.FirstOrDefault(t => !_busySlots.Contains((doctor.Id, date, Parse(t)))) ?? VisitTimes[0];
                _busySlots.Add((doctor.Id, date, Parse(time)));
                UpcomingCount++;
                return NewAppointment(patient, doctor, day, time, lines, AppointmentConstants.ConfirmedStatus, notes, byUserId ?? DeskUserId);
            }

            private Appointment NewAppointment(Patient patient, StaffProfile doctor, int day, string time, Line[] lines, string status, string notes, string? createdBy)
            {
                var start = Parse(time);
                var createdAt = At(Math.Min(day, 0) - 3, "20:00");
                var items = lines.Select(line => new AppointmentServiceItem
                {
                    Service = line.Service,
                    Variant = line.Variant,
                    DurationMinutes = line.Variant?.EstimatedMinutes ?? line.Service.EstimatedMinutes ?? 30,
                    PriceAtBooking = line.Price,
                    CreatedAt = createdAt
                }).ToList();
                var minutes = Math.Max(30, items.Sum(i => i.DurationMinutes));
                var appointment = new Appointment
                {
                    Patient = patient,
                    Doctor = doctor,
                    AppointmentType = AppointmentConstants.BookedType,
                    AppointmentDate = _today.AddDays(day),
                    TimeSlotStart = start,
                    TimeSlotEnd = start.AddMinutes(minutes),
                    Status = status,
                    Notes = notes,
                    CreatedByUserId = createdBy,
                    CreatedAt = createdAt,
                    ServiceItems = items
                };
                _db.Appointments.Add(appointment);
                return appointment;
            }

            private TreatmentPlanStage Stage(TreatmentPlan plan, int number, string name, Line line, int day, Appointment? visit, StaffProfile? doctor,
                params (string Name, string Unit, int Quantity, decimal Price)[] procedures)
            {
                var done = visit != null;
                var stage = new TreatmentPlanStage
                {
                    StageNumber = number,
                    StageName = name,
                    Service = line.Service,
                    ServiceVariant = line.Variant,
                    EstimatedCost = line.Price,
                    ActualCost = done ? line.Price : null,
                    StageStatus = done ? TreatmentPlanConstants.StageStatus.Completed : TreatmentPlanConstants.StageStatus.Scheduled,
                    ScheduledDate = visit?.AppointmentDate ?? _today.AddDays(SkipSunday(day, 1)),
                    ActualDate = visit?.AppointmentDate,
                    PerformedByDoctor = done ? doctor : null,
                    AssignedDoctor = doctor,
                    Appointment = visit,
                    Result = done ? "Hoàn thành, răng không đau sau thủ thuật." : null,
                    CompletedAt = done ? visit!.UpdatedAt : null,
                    CreatedAt = plan.CreatedAt
                };
                foreach (var (procedure, index) in procedures.Select((p, i) => (p, i)))
                {
                    stage.Procedures.Add(new TreatmentStageProcedure
                    {
                        SortOrder = index + 1,
                        Name = procedure.Name,
                        Unit = procedure.Unit,
                        Quantity = procedure.Quantity,
                        UnitPrice = procedure.Price,
                        ProcedureCatalogItemId = _catalog.FirstOrDefault(c => c.IsActive && Contains(procedure.Name, c.Name))?.Id,
                        ServiceId = line.Service.Id,
                        ServiceVariantId = line.Variant?.Id,
                        IsExtra = false
                    });
                }
                plan.Stages.Add(stage);
                return stage;
            }

            // The film was taken and read: the order is completed and billed, the doctor's reading is kept on the order and in
            // the visit notes. No picture file is stored.
            private void Film(Appointment visit, StaffProfile doctor, int day, Service? service, string area, string indication, string reading)
            {
                if (service == null)
                {
                    return;
                }

                var at = At(SkipSunday(day, -1), "11:00");
                var exam = visit.Examination!;
                exam.ImagingRequests.Add(new ImagingRequest
                {
                    RequestedByDoctor = doctor,
                    ImagingType = service.ServiceName.Length <= ImagingRequestConstants.ImagingTypeMaxLength
                        ? service.ServiceName
                        : service.ServiceName[..ImagingRequestConstants.ImagingTypeMaxLength],
                    Service = service,
                    TargetArea = area,
                    ClinicalIndication = indication,
                    RequiredImageCount = 1,
                    RequestStatus = ImagingRequestConstants.Completed,
                    ReceivedByTechnician = _technician,
                    ReceivedAt = at.AddMinutes(5),
                    Notes = "Kết quả: " + reading,
                    CreatedAt = at,
                    UpdatedAt = at.AddMinutes(25)
                });
                exam.ClinicalNotes = $"{exam.ClinicalNotes} Phim {service.ServiceName} ({area}): {reading}";
                visit.ServiceItems.Add(new AppointmentServiceItem
                {
                    Service = service,
                    DurationMinutes = service.EstimatedMinutes ?? 15,
                    PriceAtBooking = service.ReferencePrice,
                    CreatedAt = at
                });
                FilmCount++;
            }

            private static void Prescribe(Appointment visit, params (string Name, string Dosage, string Frequency, string Duration, int Quantity, string? Instructions)[] items)
            {
                var exam = visit.Examination!;
                var prescription = new Prescription
                {
                    Patient = exam.Patient,
                    PrescribedByDoctor = exam.Doctor,
                    Status = PrescriptionConstants.Finalized,
                    CreatedAt = exam.CreatedAt.AddMinutes(35)
                };
                foreach (var (item, index) in items.Select((x, i) => (x, i)))
                {
                    prescription.Items.Add(new PrescriptionItem
                    {
                        MedicationName = item.Name,
                        Dosage = item.Dosage,
                        Frequency = item.Frequency,
                        Duration = item.Duration,
                        Quantity = item.Quantity,
                        Instructions = item.Instructions,
                        SortOrder = index + 1
                    });
                }
                exam.Prescriptions.Add(prescription);
            }

            private static void FollowUp(Appointment visit, DateOnly date, string notes, bool recall = false)
            {
                var exam = visit.Examination!;
                exam.FollowUpDate = date;
                exam.FollowUpNotes = notes;
                exam.FollowUpIsRecall = recall;
            }

            // One invoice per visit, from its service lines (exam fee, procedures, films), paid at the desk the same day.
            // owe > 0 leaves that much unpaid.
            private void Bill(Appointment visit, decimal owe, TreatmentPlan? plan = null, Dictionary<Line, TreatmentPlanStage>? stages = null)
            {
                var createdAt = (visit.UpdatedAt ?? At(0, "12:00")).AddMinutes(5);
                var invoice = new Invoice
                {
                    InvoiceNumber = NextInvoiceNumber(visit.AppointmentDate),
                    Appointment = visit,
                    Patient = visit.Patient,
                    TreatmentPlan = plan,
                    PaymentStatus = InvoiceConstants.Unpaid,
                    CreatedAt = createdAt,
                    CreatedByUserId = DeskUserId
                };

                var films = visit.Examination?.ImagingRequests.ToList() ?? new List<ImagingRequest>();
                var sort = 0;
                foreach (var item in visit.ServiceItems)
                {
                    var film = films.FirstOrDefault(f => f.Service == item.Service);
                    if (film != null)
                    {
                        films.Remove(film);
                    }
                    var line = stages?.Keys.FirstOrDefault(l => l.Service == item.Service && l.Variant == item.Variant);
                    invoice.Items.Add(new InvoiceItem
                    {
                        Service = item.Service,
                        ServiceName = item.Variant != null ? $"{item.Service.ServiceName} · {item.Variant.VariantName}" : item.Service.ServiceName,
                        Description = film != null ? $"{film.ImagingType} - {film.TargetArea}" : null,
                        UnitPrice = item.PriceAtBooking,
                        Quantity = 1,
                        Amount = item.PriceAtBooking,
                        ImagingRequest = film,
                        TreatmentPlanStage = line != null ? stages![line] : null,
                        SortOrder = sort++
                    });
                }
                invoice.TotalAmount = invoice.Items.Sum(i => i.Amount);
                invoice.FinalAmount = invoice.TotalAmount;

                var paid = Math.Max(0m, invoice.FinalAmount - owe);
                if (paid > 0)
                {
                    var methods = new[] { PaymentConstants.Cash, PaymentConstants.BankTransfer, PaymentConstants.QrTransfer };
                    var method = methods[_receiptCounter % methods.Length];
                    var paidAt = createdAt.AddMinutes(5);
                    _receiptCounter++;
                    invoice.Payments.Add(new Payment
                    {
                        Amount = paid,
                        PaymentMethod = method,
                        PaymentStatus = PaymentConstants.Confirmed,
                        ReceiptCode = $"{CashierConstants.ReceiptCodePrefix}-{visit.AppointmentDate:yyMMdd}-{9000 + _receiptCounter:D4}",
                        TransactionReference = method == PaymentConstants.Cash ? null : $"FT{visit.AppointmentDate:yyMMdd}{_receiptCounter:D5}",
                        CreatedByUserId = DeskUserId,
                        CreatedAt = paidAt,
                        PaidAt = paidAt,
                        ConfirmedByUserId = DeskUserId
                    });
                }

                InvoiceMoneyHelper.Recalculate(invoice);
                _db.Invoices.Add(invoice);
            }

            private string NextInvoiceNumber(DateOnly date)
            {
                string number;
                do
                {
                    number = $"{InvoiceConstants.NumberPrefix}-{date:yyMMdd}-{++_invoiceCounter:D6}";
                } while (!_invoiceNumbers.Add(number));
                return number;
            }

            // ---------- Services ----------

            private sealed record Line(Service Service, ServiceVariant? Variant, decimal Price);

            private static Line Of(Service service) => new(service, null, service.ReferencePrice);

            // The first treatment variant or service whose name contains one of the words, in that order of preference;
            // the exam itself when the clinic has none of them
            private Line Proc(params string[] names)
            {
                var treatments = _services.Where(s => s != _exam && s.RequiredRoomType != RoomTypeConstants.XRay).ToList();
                foreach (var name in names)
                {
                    var variant = treatments.SelectMany(s => s.Variants).FirstOrDefault(v => v.IsActive && Contains(v.VariantName, name));
                    if (variant != null)
                    {
                        return new Line(variant.Service, variant, variant.ReferencePrice);
                    }
                    var service = treatments.FirstOrDefault(s => Contains(s.ServiceName, name));
                    if (service != null)
                    {
                        return Of(service);
                    }
                }
                _logger.LogWarning("Demo patients: no active service matches {Names}; the visit only has the exam.", string.Join(", ", names));
                return Of(_exam);
            }

            private Service? Panorama() => Imaging("PANORAMIC", "Panorama");

            private Service? Periapical() => Imaging("ENDODONTIC", "quanh chóp", "ống tủy");

            private Service? Imaging(string code, params string[] names)
            {
                var films = _services.Where(s => s.RequiredRoomType == RoomTypeConstants.XRay).ToList();
                return films.FirstOrDefault(s => string.Equals(s.ServiceCode, code, StringComparison.OrdinalIgnoreCase))
                    ?? names.Select(n => films.FirstOrDefault(s => Contains(s.ServiceName, n))).FirstOrDefault(s => s != null);
            }

            private static bool Contains(string text, string part) =>
                CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, part, CompareOptions.IgnoreCase) >= 0;

            // ---------- Helpers ----------

            private string NextTime() => VisitTimes[_timeIndex++ % VisitTimes.Length];

            private int SkipSunday(int day, int step)
            {
                while (_today.AddDays(day).DayOfWeek == DayOfWeek.Sunday)
                {
                    day += step;
                }
                return day;
            }

            private DateTimeOffset At(int day, string time) => new(_today.AddDays(day).ToDateTime(Parse(time)), Offset);

            private static TimeOnly Parse(string time) => TimeOnly.ParseExact(time, "HH:mm", CultureInfo.InvariantCulture);

            // "0912345678" -> "+84912345678", the form PhoneNumberHelper stores
            private static string ToE164(string phone) => "+84" + phone[1..];
        }
    }
}
