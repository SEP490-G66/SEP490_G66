using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;
using OZE.Persistence.Repositories;

namespace OZE.Persistence.Seed
{
    // Test data for every flow of the clinic, around today (the clinic clock, so Clinic.FakeClock moves it too):
    //   - staff: keeps 5 doctors, 2 receptionists, 3 imaging technicians and 1 clinic manager (the test accounts of
    //     TestStaffPhones first, then the active ones with the smallest ids; missing ones are created with
    //     DemoPatients:Password) and DELETES every other staff account.
    //   - rooms: exactly exam room 1 (2 seats), exam room 2 (1 seat), the X-ray room (1 seat) and the minor surgery room
    //     (1 seat); every other room is deleted.
    //   - shifts from 14 days ago to 30 days ahead (morning and afternoon from Clinic.* hours, no Sunday except today and
    //     tomorrow), never more people in a room than its seats: doctors 0 and 1 in exam room 1, doctor 2 mornings and
    //     doctor 3 afternoons in exam room 2, doctor 4 in the minor surgery room, one technician a day in the X-ray room
    //     (in turn, today the first), both receptionists every half day. Leave requests pending / approved / rejected.
    //   - 30 patients: 20 in the middle of a treatment plan (history, films with pictures, sessions paid per session, debts),
    //     10 new; 10 portal accounts; 3 dependents managed by another patient's account.
    //   - today: visits being examined, at imaging, back from imaging, waiting (with priorities), finished and waiting for
    //     payment, coming later; tomorrow and the next days: sessions and bookings to confirm, move or cancel, change
    //     requests; refunds pending / approved; cash sessions to reconcile (yesterday) and to hand over (today).
    //
    // First it DELETES all patients and everything linked to them, all shifts, leave requests, cash sessions, expenses,
    // reconciliations and notifications. Wipe and load run in one transaction: on any error nothing changes (picture files
    // already written stay in the imaging storage).
    //
    // Runs in any environment, only when DemoPatients:Enabled is true, once per DemoPatients:RunId: the run id is kept in
    // the SystemConfigurations row Seed.DemoPatients; a start with the same id skips, a new id wipes and loads again.
    public static class DemoPatientSeeder
    {
        public const string EnabledConfigKey = "DemoPatients:Enabled";
        public const string PasswordConfigKey = "DemoPatients:Password";
        public const string RunIdConfigKey = "DemoPatients:RunId";
        public const string MarkerConfigKey = "Seed.DemoPatients";

        private const int DoctorCount = 5;
        private const int ReceptionistCount = 2;
        private const int TechnicianCount = 3;
        private const int ManagerCount = 1;

        // The accounts the clinic is tested with (stored phone numbers): always kept, and first of their role, so they are
        // doctor 0, receptionist 0, technician 0 and the manager
        private static readonly string[] TestStaffPhones = { "+84912111222", "+84916555666", "+84915444555", "+84918777888" };

        private record RoomSpec(string Name, string[] OldNames, string Type, int Seats, string Floor, string Description);

        private static readonly RoomSpec[] RoomSpecs =
        {
            new("Phòng khám 1", new[] { "Phòng khám" }, RoomTypeConstants.GeneralTreatment, 2, "Tầng 1", "Khám, tư vấn, điều trị tổng quát"),
            new("Phòng khám 2", Array.Empty<string>(), RoomTypeConstants.GeneralTreatment, 1, "Tầng 2", "Khám & điều trị tổng quát"),
            new("Phòng chụp chiếu", Array.Empty<string>(), RoomTypeConstants.XRay, 1, "Tầng 1", "Panorama, Cephalometric"),
            new("Phòng tiểu phẫu", Array.Empty<string>(), RoomTypeConstants.MinorSurgery, 1, "Tầng 2", "Nhổ răng khôn, cắt lợi, Implant"),
        };

        public static async Task SeedAsync(IServiceProvider serviceProvider)
        {
            var configuration = serviceProvider.GetService<IConfiguration>();
            if (!bool.TryParse(configuration?[EnabledConfigKey], out var enabled) || !enabled)
            {
                return;
            }

            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DemoPatientSeeder");
            var db = serviceProvider.GetRequiredService<AppIdentityDbContext>();
            // Earlier seeders share this context: forget what they loaded, the wipe below deletes those rows and restarts
            // the ids, so a row still tracked would clash with a new one
            db.ChangeTracker.Clear();
            var runId = string.IsNullOrWhiteSpace(configuration?[RunIdConfigKey]) ? "1" : configuration![RunIdConfigKey]!.Trim();
            var marker = await db.SystemConfigurations.FirstOrDefaultAsync(x => x.ConfigKey == MarkerConfigKey);
            if (marker != null && marker.ConfigValue == runId)
            {
                logger.LogInformation("Demo data already loaded for run {RunId} ({Key}), skipped.", runId, MarkerConfigKey);
                return;
            }

            var examCode = (await ConfigAsync(db, ConfigKeyConstants.GeneralExamServiceCode))?.Trim();
            var services = await db.Services.Include(s => s.Variants).Where(s => s.IsActive && !s.IsArchived).ToListAsync();
            var exam = services.FirstOrDefault(s => string.Equals(s.ServiceCode, examCode, StringComparison.OrdinalIgnoreCase));
            if (exam == null)
            {
                logger.LogWarning("Demo data skipped: the exam service of {Key} ({Code}) is not active.", ConfigKeyConstants.GeneralExamServiceCode, examCode);
                return;
            }

            var catalogJson = await ConfigAsync(db, ConfigKeyConstants.ProcedureCatalog);
            var catalog = string.IsNullOrWhiteSpace(catalogJson)
                ? new List<ProcedureCatalogItem>()
                : JsonSerializer.Deserialize<List<ProcedureCatalogItem>>(catalogJson, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? new();
            var hours = new ClinicHours(
                await TimeConfigAsync(db, ConfigKeyConstants.ClinicWorkStartTime, "08:00"),
                await TimeConfigAsync(db, ConfigKeyConstants.ClinicBreakStartTime, "12:00"),
                await TimeConfigAsync(db, ConfigKeyConstants.ClinicBreakEndTime, "13:30"),
                await TimeConfigAsync(db, ConfigKeyConstants.ClinicWorkEndTime, "19:00"));
            var password = configuration?[PasswordConfigKey];
            var userManager = serviceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            await using var transaction = await db.Database.BeginTransactionAsync();

            // Staff to keep (created when missing), the others of these roles go
            var doctors = await KeepStaffAsync(db, userManager, RoleConstants.DoctorRole, DoctorCount, password, logger);
            var receptionists = await KeepStaffAsync(db, userManager, RoleConstants.ReceptionistRole, ReceptionistCount, password, logger);
            var technicians = await KeepStaffAsync(db, userManager, RoleConstants.DentalImagingTechnicianRole, TechnicianCount, password, logger);
            var managers = await KeepStaffAsync(db, userManager, RoleConstants.ClinicManagerRole, ManagerCount, password, logger);
            if (doctors.Count == 0 || receptionists.Count == 0)
            {
                logger.LogWarning("Demo data skipped: no doctor or receptionist to keep (set {Key} so they can be created).", PasswordConfigKey);
                return;
            }
            var kept = doctors.Concat(receptionists).Concat(technicians).Concat(managers).Select(s => s.Id).ToList();

            var wiped = await WipeAsync(db, kept);
            logger.LogWarning("Demo data: deleted {Patients} patients, {Accounts} patient accounts and {Staff} staff accounts with all their data.",
                wiped.Patients, wiped.Accounts, wiped.Staff);
            var rooms = await EnsureRoomsAsync(db);

            var fileStore = serviceProvider.GetService<IImagingFileStore>();
            var builder = new Builder(db, ClinicClock.UtcNow, DateOnly.FromDateTime(ClinicClock.Today), hours, rooms, doctors, receptionists, technicians,
                managers.FirstOrDefault()?.UserId, exam, services, catalog, fileStore, logger);

            // Accounts first: UserManager saves on its own, before the rest of the graph is added
            await builder.CreatePatientsAsync(userManager, password);
            builder.BuildStaffDays();
            await builder.BuildPatientsAsync();
            await builder.BuildHistoryAsync();
            await db.SaveChangesAsync();

            // Steps that need the ids: session visits point at their stage, picture files go under IR-{id}
            builder.LinkSessions();
            await builder.StorePicturesAsync();
            builder.BuildCash();

            if (marker == null)
            {
                marker = new SystemConfiguration { ConfigKey = MarkerConfigKey, DataType = "String" };
                db.SystemConfigurations.Add(marker);
            }
            marker.ConfigValue = runId;
            marker.Description = $"Dữ liệu test DemoPatientSeeder, nạp lúc {ClinicClock.UtcNow.ToString("O", CultureInfo.InvariantCulture)}. Đổi {RunIdConfigKey} để nạp lại.";
            marker.UpdatedAt = ClinicClock.UtcNow;
            await db.SaveChangesAsync();
            await transaction.CommitAsync();

            logger.LogInformation(
                "Demo data loaded (run {RunId}): {Doctors} doctors, {Receptionists} receptionists, {Technicians} technicians, {Shifts} shifts; {Patients} patients ({Accounts} with an account, {Dependents} dependents), {Visits} visits, {Pictures} X-ray pictures; history: {Former} former patients, {History} past visits.",
                runId, doctors.Count, receptionists.Count, technicians.Count, builder.ShiftCount, builder.PatientCount, builder.AccountCount,
                builder.DependentCount, builder.VisitCount, builder.PictureCount, HistoryPatientCount, builder.HistoryVisitCount);
        }

        private sealed record ClinicHours(TimeOnly MorningStart, TimeOnly MorningEnd, TimeOnly AfternoonStart, TimeOnly AfternoonEnd);

        private static Task<string?> ConfigAsync(AppIdentityDbContext db, string key) =>
            db.SystemConfigurations.Where(x => x.ConfigKey == key).Select(x => x.ConfigValue).FirstOrDefaultAsync();

        private static async Task<TimeOnly> TimeConfigAsync(AppIdentityDbContext db, string key, string fallback)
        {
            var value = (await ConfigAsync(db, key))?.Trim();
            return TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
                ? time
                : TimeOnly.ParseExact(fallback, "HH:mm", CultureInfo.InvariantCulture);
        }

        private static Task<List<StaffProfile>> StaffOfRoleAsync(AppIdentityDbContext db, string role) =>
            db.StaffProfiles
                .Where(s => db.UserRoles.Any(ur => ur.UserId == s.UserId && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == role)))
                .OrderByDescending(s => s.IsActive)
                .ThenByDescending(s => db.Users.Any(u => u.Id == s.UserId && TestStaffPhones.Contains(u.PhoneNumber)))
                .ThenBy(s => s.Id)
                .ToListAsync();

        // The first `count` active staff of the role, unlocked; missing ones are created (with the demo password)
        private static async Task<List<StaffProfile>> KeepStaffAsync(AppIdentityDbContext db, UserManager<ApplicationUser> userManager, string role,
            int count, string? password, ILogger logger)
        {
            var kept = (await StaffOfRoleAsync(db, role)).Where(s => s.IsActive).Take(count).ToList();
            foreach (var staff in kept)
            {
                var user = await db.Users.FirstAsync(u => u.Id == staff.UserId);
                user.LockoutEnd = null;
                user.AccessFailedCount = 0;
            }

            var templates = NewStaff[role];
            for (var i = kept.Count; i < count; i++)
            {
                if (string.IsNullOrWhiteSpace(password))
                {
                    logger.LogWarning("Only {Count} {Role} kept: {Key} is empty, so the missing ones are not created.", kept.Count, role, PasswordConfigKey);
                    break;
                }
                var (name, email, specialization) = templates[i];
                if (await userManager.FindByEmailAsync(email) is not null)
                {
                    logger.LogWarning("{Role} {Email} not created: the email is used by another account.", role, email);
                    continue;
                }
                var user = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    LockoutEnabled = true,
                    CreatedAt = ClinicClock.UtcNow,
                    StaffProfile = new StaffProfile
                    {
                        FullName = name,
                        Specialization = specialization,
                        HireDate = DateOnly.FromDateTime(ClinicClock.Today).AddYears(-1),
                        IsActive = true,
                        CreatedAt = ClinicClock.UtcNow
                    }
                };
                var created = await userManager.CreateAsync(user, password);
                if (!created.Succeeded)
                {
                    throw new InvalidOperationException($"{role} {email} not created: " + string.Join(", ", created.Errors.Select(e => e.Description)));
                }
                await userManager.AddToRoleAsync(user, role);
                kept.Add(user.StaffProfile);
                logger.LogInformation("Demo staff created: {Role} {Email}.", role, email);
            }
            await db.SaveChangesAsync();
            return kept;
        }

        // Used only when the clinic has fewer staff of a role than needed
        private static readonly Dictionary<string, (string Name, string Email, string? Specialization)[]> NewStaff = new()
        {
            [RoleConstants.DoctorRole] = new (string, string, string?)[]
            {
                ("BS. Nguyễn Hoàng Long", "bs.long.demo@oze.vn", "Nha khoa tổng quát"),
                ("BS. Trần Thu Trang", "bs.trang.demo@oze.vn", "Chỉnh nha"),
                ("BS. Lê Quang Đạt", "bs.dat.demo@oze.vn", "Nội nha"),
                ("BS. Phạm Minh Thư", "bs.thu.demo@oze.vn", "Phục hình răng"),
                ("BS. Võ Thành Nhân", "bs.nhan.demo@oze.vn", "Phẫu thuật hàm mặt, Implant"),
            },
            [RoleConstants.ReceptionistRole] = new (string, string, string?)[]
            {
                ("Nguyễn Thị Hồng", "letan.hong.demo@oze.vn", null),
                ("Đỗ Thu Hà", "letan.ha.demo@oze.vn", null),
            },
            [RoleConstants.DentalImagingTechnicianRole] = new (string, string, string?)[]
            {
                ("KTV. Lương Văn Phúc", "ktv.phuc.demo@oze.vn", null),
                ("KTV. Bùi Ngọc Ánh", "ktv.anh.demo@oze.vn", null),
                ("KTV. Trương Minh Đạt", "ktv.dat.demo@oze.vn", null),
            },
            [RoleConstants.ClinicManagerRole] = new (string, string, string?)[]
            {
                ("Trần Thị Lan", "quanly.demo@oze.vn", null),
            },
        };

        // The four rooms of RoomSpecs, matched by name (an older name counts), seats and details set again; every other room
        // goes (the wipe already removed the shifts and queue lines that pointed at rooms)
        private static async Task<List<Room>> EnsureRoomsAsync(AppIdentityDbContext db)
        {
            var all = await db.Rooms.OrderBy(r => r.Id).ToListAsync();
            var rooms = new List<Room>();
            foreach (var spec in RoomSpecs)
            {
                var room = all.FirstOrDefault(r => !rooms.Contains(r) && r.RoomName == spec.Name)
                    ?? all.FirstOrDefault(r => !rooms.Contains(r) && r.RoomType == spec.Type && spec.OldNames.Contains(r.RoomName));
                if (room == null)
                {
                    room = new Room { CreatedAt = ClinicClock.UtcNow };
                    db.Rooms.Add(room);
                }
                room.RoomName = spec.Name;
                room.RoomType = spec.Type;
                room.SlotCount = spec.Seats;
                room.Floor = spec.Floor;
                room.Description = spec.Description;
                room.Status = RoomConstants.ActiveStatus;
                room.UpdatedAt = ClinicClock.UtcNow;
                rooms.Add(room);
            }
            db.Rooms.RemoveRange(all.Where(r => !rooms.Contains(r)));
            await db.SaveChangesAsync();
            return rooms;
        }

        private static async Task<(int Patients, int Accounts, int Staff)> WipeAsync(AppIdentityDbContext db, List<int> keptStaff)
        {
            var keep = string.Join(",", keptStaff.Select(id => id.ToString(CultureInfo.InvariantCulture)));
            var staffSql = string.Format(CultureInfo.InvariantCulture, RemovedStaffSql, keep);
            var patients = await db.Patients.CountAsync();
            var accounts = (await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM (" + PatientUsersSql + ") AS x").ToListAsync()).Single();
            var staff = (await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM (" + staffSql + ") AS x").ToListAsync()).Single();
            await db.Database.ExecuteSqlRawAsync(WipeSql.Replace("{REMOVED_STAFF}", staffSql));
            return (patients, accounts, staff);
        }

        // Accounts that are only patients: role Patient, no staff profile, no other role
        private const string PatientUsersSql = @"
SELECT u.Id FROM [Users] u
WHERE EXISTS (SELECT 1 FROM [AspNetUserRoles] ur JOIN [AspNetRoles] r ON r.Id = ur.RoleId WHERE ur.UserId = u.Id AND r.[Name] = N'Patient')
  AND NOT EXISTS (SELECT 1 FROM [StaffProfiles] s WHERE s.UserId = u.Id)
  AND NOT EXISTS (SELECT 1 FROM [AspNetUserRoles] ur JOIN [AspNetRoles] r ON r.Id = ur.RoleId WHERE ur.UserId = u.Id AND r.[Name] <> N'Patient')";

        // Doctors, receptionists and technicians not kept ({0} = kept staff profile ids)
        private const string RemovedStaffSql = @"
SELECT s.UserId AS Id FROM [StaffProfiles] s
WHERE s.Id NOT IN ({0})
  AND EXISTS (SELECT 1 FROM [AspNetUserRoles] ur JOIN [AspNetRoles] r ON r.Id = ur.RoleId
              WHERE ur.UserId = s.UserId AND r.[Name] IN (N'Doctor', N'Receptionist', N'DentalImagingTechnician', N'ClinicManager'))";

        // Children before parents; the reference loops (visit <-> plan stage, parent visit, retake, follow-up visit) are cut
        // first. Ids and patient codes start again from 1 / BN000001.
        private const string WipeSql = @"
DECLARE @PatientUsers TABLE (Id nvarchar(450) PRIMARY KEY);
INSERT INTO @PatientUsers (Id) " + PatientUsersSql + @";
DECLARE @StaffUsers TABLE (Id nvarchar(450) PRIMARY KEY);
INSERT INTO @StaffUsers (Id) {REMOVED_STAFF};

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

DELETE FROM [CashExpenses];
DELETE FROM [CashSessions];
DELETE FROM [DailyReconciliations];
DELETE FROM [LeaveRequests];
DELETE FROM [StaffSchedules];
DELETE FROM [Notifications];

UPDATE [SystemConfigurations] SET [UpdatedByUserId] = NULL
WHERE [UpdatedByUserId] IN (SELECT Id FROM @PatientUsers UNION SELECT Id FROM @StaffUsers);
DELETE FROM [StaffProfiles] WHERE [UserId] IN (SELECT Id FROM @StaffUsers);

DELETE FROM [UserRefreshTokens] WHERE [UserId] IN (SELECT Id FROM @PatientUsers UNION SELECT Id FROM @StaffUsers);
DELETE FROM [AspNetUserTokens]  WHERE [UserId] IN (SELECT Id FROM @PatientUsers UNION SELECT Id FROM @StaffUsers);
DELETE FROM [AspNetUserLogins]  WHERE [UserId] IN (SELECT Id FROM @PatientUsers UNION SELECT Id FROM @StaffUsers);
DELETE FROM [AspNetUserClaims]  WHERE [UserId] IN (SELECT Id FROM @PatientUsers UNION SELECT Id FROM @StaffUsers);
DELETE FROM [AspNetUserRoles]   WHERE [UserId] IN (SELECT Id FROM @PatientUsers UNION SELECT Id FROM @StaffUsers);
DELETE FROM [Users]             WHERE [Id]     IN (SELECT Id FROM @PatientUsers UNION SELECT Id FROM @StaffUsers);

DECLARE @reseed nvarchar(max) = N'';
SELECT @reseed += N'DBCC CHECKIDENT (''' + QUOTENAME(t.name) + N''', RESEED, 0) WITH NO_INFOMSGS;' + CHAR(10)
FROM sys.identity_columns ic JOIN sys.tables t ON t.object_id = ic.object_id
WHERE ic.last_value IS NOT NULL
  AND t.name IN (N'Patients', N'PatientMedicalProfiles', N'PatientDocuments', N'DocumentRequests', N'Appointments',
                 N'AppointmentServices', N'AppointmentChangeRequests', N'QueueEntries', N'MinorSurgeryProcedures',
                 N'Examinations', N'ExaminationToothFindings', N'ClinicalDiagnoses', N'ClinicalRecordAddenda',
                 N'FollowUpContacts', N'ImagingRequests', N'ImagingResults', N'ImagingCaptures', N'TreatmentPlans',
                 N'TreatmentPlanStages', N'TreatmentStageProcedures', N'Prescriptions', N'PrescriptionItems',
                 N'Invoices', N'InvoiceItems', N'Payments', N'RefundAdjustmentRequests', N'CashExpenses', N'CashSessions',
                 N'DailyReconciliations', N'LeaveRequests', N'StaffSchedules', N'Notifications');
EXEC sp_executesql @reseed;
ALTER SEQUENCE [dbo].[PatientCodeNumbers] RESTART WITH 1;";

        // The 30 made-up patients: 20 in the middle of a treatment plan, 10 new. Phones are stored as +84..., emails are
        // @example.com (never delivered). A dependent has no phone or account of its own: Holder is the roster index of the
        // account holder who manages it.
        private sealed record Person(
            string Name, string Gender, string Dob, string? Phone, string? Email, string Address, string Blood, string? Insurance,
            string ContactName, string ContactPhone, string? Notes, string[] Background, int? Holder = null, string? Relationship = null);

        // Background items: "H:" dental history, "C:" condition, "A:" allergy, "M:" medication (title|description)
        private static readonly Person[] InTreatment =
        {
            /* 0 */ new("Nguyễn Văn An", "Male", "1985-03-12", "0912345678", "an.nguyen@example.com", "12 Ngõ 34 Trần Duy Hưng, Trung Hòa, Cầu Giấy, Hà Nội", "O+", "DN4010120000101",
                "Trần Thị Hoa (vợ)", "0912000201", null, new[] { "H:Chảy máu chân răng", "C:Tăng huyết áp", "M:Amlodipin 5mg|Uống mỗi sáng" }),
            /* 1 */ new("Trần Thị Bích Ngọc", "Female", "1992-07-25", "0983000102", "ngoc.tran@example.com", "45 Nguyễn Chí Thanh, Láng Thượng, Đống Đa, Hà Nội", "A+", "DN4010120000102",
                "Trần Văn Bình (bố)", "0983000202", "Sợ đau, cần giải thích kỹ trước khi làm thủ thuật.", new[] { "H:Ê buốt răng", "A:Penicillin" }),
            /* 2 */ new("Lê Hoàng Minh", "Male", "1998-11-02", "0868000103", "minh.le@example.com", "8 Phạm Văn Đồng, Mai Dịch, Cầu Giấy, Hà Nội", "B+", null,
                "Lê Thị Lan (mẹ)", "0868000203", null, new[] { "H:Từng nhổ răng" }),
            /* 3 */ new("Phạm Thu Hà", "Female", "1979-01-18", "0904000104", "ha.pham@example.com", "102 Lạc Long Quân, Bưởi, Tây Hồ, Hà Nội", "AB+", "HT3010120000104",
                "Nguyễn Đức Long (chồng)", "0904000204", null, new[] { "H:Chảy máu chân răng", "C:Tiểu đường", "M:Metformin 500mg|2 lần/ngày sau ăn" }),
            /* 4 */ new("Hoàng Đức Thắng", "Male", "1990-05-09", "0977000105", "thang.hoang@example.com", "27 Hoàng Quốc Việt, Nghĩa Đô, Cầu Giấy, Hà Nội", "O-", "DN4010120000105",
                "Hoàng Thị Mai (chị)", "0977000205", null, new[] { "H:Nghiến răng khi ngủ" }),
            /* 5 */ new("Vũ Thị Lan Anh", "Female", "2001-09-14", "0359000106", "lananh.vu@example.com", "56 Xuân Thủy, Dịch Vọng Hậu, Cầu Giấy, Hà Nội", "A-", null,
                "Vũ Văn Hải (bố)", "0359000206", null, new[] { "H:Ê buốt răng", "H:Từng niềng răng" }),
            /* 6 */ new("Đặng Quốc Bảo", "Male", "1983-12-30", "0918000107", "bao.dang@example.com", "15 Tây Sơn, Quang Trung, Đống Đa, Hà Nội", "B-", "DN4010120000107",
                "Đặng Thị Thu (vợ)", "0918000207", null, new[] { "H:Từng điều trị tủy", "A:Aspirin / NSAIDs" }),
            /* 7 */ new("Bùi Thị Hương", "Female", "1968-04-03", "0945000108", null, "201 Minh Khai, Minh Khai, Hai Bà Trưng, Hà Nội", "O+", "HT3010120000108",
                "Bùi Văn Nam (con trai)", "0945000208", "Đi khám cùng con trai.", new[] { "C:Tăng huyết áp", "C:Loãng xương", "M:Losartan 50mg|Uống mỗi sáng" }),
            /* 8 */ new("Ngô Thanh Tùng", "Male", "1995-08-21", "0386000109", "tung.ngo@example.com", "9 Lê Văn Lương, Nhân Chính, Thanh Xuân, Hà Nội", "A+", null,
                "Ngô Thị Yến (mẹ)", "0386000209", null, new[] { "H:Ê buốt răng" }),
            /* 9 */ new("Đỗ Minh Châu", "Female", "1988-02-11", "0936000110", "chau.do@example.com", "33 Kim Mã, Kim Mã, Ba Đình, Hà Nội", "B+", "DN4010120000110",
                "Đỗ Văn Khoa (chồng)", "0936000210", null, new[] { "H:Từng nhổ răng", "A:Thuốc tê (Lidocaine)|Từng bị chóng mặt sau gây tê" }),
            /* 10 */ new("Phan Văn Hùng", "Male", "1975-06-27", "0903000111", null, "78 Giải Phóng, Đồng Tâm, Hai Bà Trưng, Hà Nội", "O+", "HT3010120000111",
                "Phan Thị Ngân (vợ)", "0903000211", "Hút thuốc lá khoảng 10 điếu/ngày.", new[] { "H:Chảy máu chân răng", "C:Bệnh tim mạch", "M:Aspirin 81mg|Uống mỗi tối" }),
            /* 11 */ new("Nguyễn Minh Khôi", "Male", "2016-08-10", null, null, "12 Ngõ 34 Trần Duy Hưng, Trung Hòa, Cầu Giấy, Hà Nội", "O+", "HS4010120000112",
                "Nguyễn Văn An (bố)", "0912345678", "Học sinh lớp 4, bố đưa đi khám.", new[] { "H:Răng mọc lệch, chen chúc" }, Holder: 0, Relationship: "CHILD"),
            /* 12 */ new("Lý Gia Huy", "Male", "1993-03-19", "0961000113", "huy.ly@example.com", "64 Nguyễn Trãi, Thượng Đình, Thanh Xuân, Hà Nội", "B+", "DN4010120000113",
                "Lý Thị Hạnh (chị)", "0961000213", null, new[] { "H:Từng phẫu thuật răng miệng" }),
            /* 13 */ new("Mai Phương Thảo", "Female", "1986-12-08", "0889000114", "thao.mai@example.com", "17 Láng Hạ, Thành Công, Ba Đình, Hà Nội", "A+", "DN4010120000114",
                "Mai Văn Phúc (bố)", "0889000214", null, new[] { "H:Ê buốt răng", "C:Hen suyễn / bệnh phổi", "M:Ventolin xịt|Khi lên cơn khó thở" }),
            /* 14 */ new("Cao Văn Sơn", "Male", "1972-09-23", "0913000115", null, "90 Nguyễn Văn Cừ, Bồ Đề, Long Biên, Hà Nội", "O+", "HT3010120000115",
                "Cao Thị Hằng (vợ)", "0913000215", null, new[] { "H:Từng điều trị tủy", "C:Tiểu đường" }),
            /* 15 */ new("Đinh Ngọc Mai", "Female", "1997-05-30", "0397000116", "mai.dinh@example.com", "22 Trần Đăng Ninh, Dịch Vọng, Cầu Giấy, Hà Nội", "B-", null,
                "Đinh Văn Lực (bố)", "0397000216", null, new[] { "H:Ê buốt răng" }),
            /* 16 */ new("Hà Quang Vinh", "Male", "1989-07-07", "0985000117", "vinh.ha@example.com", "11 Hồ Tùng Mậu, Mai Dịch, Cầu Giấy, Hà Nội", "A-", "DN4010120000117",
                "Hà Thị Nhung (vợ)", "0985000217", null, new[] { "H:Nghiến răng khi ngủ", "H:Đau khớp thái dương hàm" }),
            /* 17 */ new("Tạ Thị Kim Oanh", "Female", "1981-11-16", "0948000118", "oanh.ta@example.com", "140 Bạch Mai, Cầu Dền, Hai Bà Trưng, Hà Nội", "O+", "HT3010120000118",
                "Tạ Văn Định (chồng)", "0948000218", null, new[] { "H:Chảy máu chân răng", "C:Bệnh tuyến giáp", "M:Levothyroxin 50mcg|Uống lúc đói buổi sáng" }),
            /* 18 */ new("Trần Văn Bình", "Male", "1958-02-14", null, null, "45 Nguyễn Chí Thanh, Láng Thượng, Đống Đa, Hà Nội", "A+", "HT3010120000119",
                "Trần Thị Bích Ngọc (con gái)", "0983000102", "Nghe kém, nói chậm và rõ. Con gái đặt lịch giúp.", new[] { "H:Mất nhiều răng hàm", "C:Tăng huyết áp", "C:Tiểu đường", "M:Gliclazid 30mg|Uống trước ăn sáng" }, Holder: 1, Relationship: "FATHER"),
            /* 19 */ new("Kiều Thanh Tâm", "Female", "1991-04-12", "0931000120", "tam.kieu@example.com", "49 Đội Cấn, Đội Cấn, Ba Đình, Hà Nội", "A+", "DN4010120000120",
                "Kiều Văn Thái (anh)", "0931000220", null, new[] { "H:Từng nhổ răng", "C:Đang cho con bú" }),
        };

        // Indexes continue after InTreatment (20..29)
        private static readonly Person[] Newcomers =
        {
            /* 20 */ new("Nguyễn Thị Thu Trang", "Female", "1994-06-15", "0914000301", "trang.nguyen@example.com", "21 Nguyễn Khang, Yên Hòa, Cầu Giấy, Hà Nội", "O+", null,
                "Nguyễn Văn Tiến (chồng)", "0914000401", null, new[] { "H:Ê buốt răng" }),
            /* 21 */ new("Trần Văn Đức", "Male", "1987-10-02", "0982000302", "duc.tran@example.com", "6 Chùa Bộc, Quang Trung, Đống Đa, Hà Nội", "A+", "DN4010120000302",
                "Trần Thị Hồng (vợ)", "0982000402", null, Array.Empty<string>()),
            /* 22 */ new("Lê Thị Mỹ Duyên", "Female", "2000-02-28", "0357000303", "duyen.le@example.com", "88 Trường Chinh, Phương Mai, Đống Đa, Hà Nội", "B+", null,
                "Lê Văn Toàn (bố)", "0357000403", null, new[] { "A:Latex (găng cao su)" }),
            /* 23 */ new("Phạm Quang Huy", "Male", "1978-08-08", "0902000304", null, "14 Hàng Bài, Hàng Bài, Hoàn Kiếm, Hà Nội", "AB+", "HT3010120000304",
                "Phạm Thị Vân (vợ)", "0902000404", null, new[] { "C:Tăng huyết áp", "M:Amlodipin 5mg|Uống mỗi sáng" }),
            /* 24 */ new("Võ Ngọc Hân", "Female", "1996-12-20", "0976000305", "han.vo@example.com", "37 Hai Bà Trưng, Tràng Tiền, Hoàn Kiếm, Hà Nội", "O-", null,
                "Võ Văn Thành (bố)", "0976000405", null, new[] { "H:Từng niềng răng" }),
            /* 25 */ new("Đoàn Minh Tuấn", "Male", "1984-04-04", "0869000306", "tuan.doan@example.com", "52 Ngọc Khánh, Giảng Võ, Ba Đình, Hà Nội", "B-", "DN4010120000306",
                "Đoàn Thị Phương (vợ)", "0869000406", null, new[] { "H:Nghiến răng khi ngủ" }),
            /* 26 */ new("Hồ Thị Thanh Xuân", "Female", "1970-09-10", "0947000307", null, "120 Thái Hà, Trung Liệt, Đống Đa, Hà Nội", "A+", "HT3010120000307",
                "Hồ Văn Kiên (con trai)", "0947000407", null, new[] { "C:Tiểu đường", "C:Loãng xương" }),
            /* 27 */ new("Châu Gia Bảo", "Male", "2005-05-05", "0388000308", "bao.chau@example.com", "9 Phan Đình Phùng, Quán Thánh, Ba Đình, Hà Nội", "O+", null,
                "Châu Thị Liên (mẹ)", "0388000408", "Sinh viên, muốn tư vấn niềng răng.", Array.Empty<string>()),
            /* 28 */ new("Lâm Thị Bảo Ngân", "Female", "1989-03-03", "0935000309", "ngan.lam@example.com", "75 Khâm Thiên, Phương Liên, Đống Đa, Hà Nội", "B+", "DN4010120000309",
                "Lâm Văn Hòa (chồng)", "0935000409", null, new[] { "C:Đang mang thai|Thai 20 tuần" }),
            /* 29 */ new("Trần Thị Hoa", "Female", "1987-06-06", null, "hoa.tran@example.com", "12 Ngõ 34 Trần Duy Hưng, Trung Hòa, Cầu Giấy, Hà Nội", "A+", "DN4010120000310",
                "Nguyễn Văn An (chồng)", "0912345678", "Chồng đặt lịch qua tài khoản gia đình.", new[] { "A:Iod" }, Holder: 0, Relationship: "SPOUSE"),
        };

        // Roster indexes (InTreatment 0..19, Newcomers 20..29) that get a portal account: 10 in all
        private static readonly int[] WithAccount = { 0, 1, 2, 4, 6, 9, 13, 16, 20, 24 };

        // Complaint of each new patient's first visit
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
            "Răng cửa mẻ, muốn phục hình thẩm mỹ",
        };

        private static readonly string[] VisitTimes = { "08:00", "08:30", "09:00", "09:30", "10:00", "10:30", "13:30", "14:00", "14:30", "15:00", "15:30", "16:00" };

        private sealed partial class Builder
        {
            private static readonly TimeSpan Offset = TimeSpan.FromHours(ClinicTimeConstants.UtcOffsetHours);
            private const string DeskAssignment = "Phòng tiếp tân";
            private const string DoctorAssignment = "Khám & điều trị";
            private const string ImagingAssignment = "Chụp phim";

            private readonly AppIdentityDbContext _db;
            private readonly DateTimeOffset _now;
            private readonly DateOnly _today;
            private readonly ClinicHours _hours;
            private readonly List<StaffProfile> _doctors;
            private readonly List<StaffProfile> _receptionists;
            private readonly List<StaffProfile> _technicians;
            private readonly string? _managerUserId;
            private readonly Service _exam;
            private readonly List<Service> _services;
            private readonly List<ProcedureCatalogItem> _catalog;
            private readonly IImagingFileStore? _fileStore;
            private readonly ILogger _logger;

            private readonly Dictionary<int, Room?> _staffRoom = new();
            private readonly Room? _xrayRoom;
            private readonly Dictionary<(int Staff, DateOnly Date, bool Morning), StaffSchedule> _shifts = new();
            private readonly Patient[] _patients = new Patient[30];
            private readonly string?[] _userIds = new string?[30];
            private readonly List<(Appointment Visit, TreatmentPlanStage Stage)> _sessionLinks = new();
            private readonly List<Picture> _pictures = new();
            private readonly List<Payment> _payments = new();
            private readonly List<RefundAdjustmentRequest> _refunds = new();
            private readonly Dictionary<int, Invoice> _planInvoices = new();
            private readonly Dictionary<int, Invoice> _examInvoices = new();
            private readonly Dictionary<int, Appointment> _nextVisits = new();
            private readonly HashSet<(int, DateOnly, TimeOnly)> _busySlots = new();
            private readonly Dictionary<string, int> _queueNumbers = new();
            private int _invoiceCounter = 900000;
            private int _receiptCounter = 900000;
            private int _timeIndex;

            private sealed record Picture(ImagingRequest Request, string Code, StaffProfile Technician, StaffProfile? Reviewer, string Reading, DateTimeOffset At);

            public Builder(AppIdentityDbContext db, DateTimeOffset now, DateOnly today, ClinicHours hours, List<Room> rooms, List<StaffProfile> doctors,
                List<StaffProfile> receptionists, List<StaffProfile> technicians, string? managerUserId, Service exam, List<Service> services,
                List<ProcedureCatalogItem> catalog, IImagingFileStore? fileStore, ILogger logger)
            {
                _db = db;
                _now = now;
                _today = today;
                _hours = hours;
                _doctors = doctors;
                _receptionists = receptionists;
                _technicians = technicians;
                _managerUserId = managerUserId;
                _exam = exam;
                _services = services;
                _catalog = catalog;
                _fileStore = fileStore;
                _logger = logger;

                // Seats as in BuildStaffDays: doctors 0 and 1 in exam room 1 (2 seats), doctors 2 and 3 in exam room 2 (1 seat,
                // one in the morning, the other in the afternoon), doctor 4 in the minor surgery room (wisdom teeth, implants),
                // technicians in the X-ray room, receptionists at the desk (no room)
                var general = rooms.Where(r => r.RoomType == RoomTypeConstants.GeneralTreatment)
                    .OrderByDescending(r => r.SlotCount).ThenBy(r => r.Id).ToList();
                var surgery = rooms.FirstOrDefault(r => r.RoomType == RoomTypeConstants.MinorSurgery);
                _xrayRoom = rooms.FirstOrDefault(r => r.RoomType == RoomTypeConstants.XRay);
                for (var i = 0; i < doctors.Count; i++)
                {
                    _staffRoom[doctors[i].Id] = i switch
                    {
                        0 or 1 => general.FirstOrDefault(),
                        2 or 3 => general.ElementAtOrDefault(1) ?? general.FirstOrDefault(),
                        _ => surgery ?? general.FirstOrDefault()
                    };
                }
                foreach (var technician in technicians)
                {
                    _staffRoom[technician.Id] = _xrayRoom;
                }
            }

            public int ShiftCount => _shifts.Count;
            public int PatientCount => _patients.Count(p => p != null);
            public int AccountCount => _userIds.Count(u => u != null);
            public int DependentCount => _patients.Count(p => p?.ManagedByUserId != null);
            public int VisitCount { get; private set; }
            public int PictureCount { get; private set; }

            private StaffProfile Doc(int index) => _doctors[index % _doctors.Count];
            private StaffProfile Desk => _receptionists[0];
            private StaffProfile SecondDesk => _receptionists[_receptionists.Count > 1 ? 1 : 0];
            // The technician on duty that day: one a day in the X-ray room (1 seat), in turn, today the first
            private StaffProfile? TechOn(DateOnly date)
            {
                if (_technicians.Count == 0)
                {
                    return null;
                }
                var n = _technicians.Count;
                return _technicians[((date.DayNumber - _today.DayNumber) % n + n) % n];
            }

            // Whether the doctor works that half day: doctor 2 only in the morning, doctor 3 only in the afternoon (they share
            // the one seat of exam room 2), the others both
            private bool Works(StaffProfile doctor, bool morning) => _doctors.IndexOf(doctor) switch
            {
                2 => morning,
                3 => !morning,
                _ => true
            };

            // A visit time moved into the doctor's half day when the doctor does not work at that time
            private string DutyTime(StaffProfile doctor, string time)
            {
                var start = Parse(time);
                var morning = start < _hours.MorningEnd;
                if (Works(doctor, morning))
                {
                    return time;
                }
                var gap = _hours.AfternoonStart - _hours.MorningStart;
                var moved = morning ? start.Add(gap) : start.Add(-gap);
                var latest = (morning ? _hours.AfternoonEnd : _hours.MorningEnd).AddMinutes(-30);
                return (moved > latest ? latest : moved).ToString("HH:mm", CultureInfo.InvariantCulture);
            }

            // ---------- Staff days ----------

            public void BuildStaffDays()
            {
                for (var day = -14; day <= 30; day++)
                {
                    var date = _today.AddDays(day);
                    if (date.DayOfWeek == DayOfWeek.Sunday && day != 0 && day != 1)
                    {
                        continue;
                    }
                    var staff = _doctors.Select(s => (s, DoctorAssignment))
                        .Concat(_receptionists.Select(s => (s, DeskAssignment)))
                        .Concat(TechOn(date) is StaffProfile technician ? new[] { (technician, ImagingAssignment) } : Array.Empty<(StaffProfile, string)>());
                    foreach (var (person, assignment) in staff)
                    {
                        var doctor = assignment == DoctorAssignment;
                        if (!doctor || Works(person, true))
                        {
                            AddShift(person, assignment, date, day, _hours.MorningStart, _hours.MorningEnd, true);
                        }
                        if (!doctor || Works(person, false))
                        {
                            AddShift(person, assignment, date, day, _hours.AfternoonStart, _hours.AfternoonEnd, false);
                        }
                    }
                }

                // Leave: one to decide, one approved (that shift is off), one rejected
                var pending = Doc(2);
                var approved = Doc(3);
                var pendingDate = _today.AddDays(OpenDay(8));
                var approvedDate = _today.AddDays(OpenDay(10));
                _db.LeaveRequests.Add(new LeaveRequest
                {
                    StaffProfileId = pending.Id,
                    LeaveDate = pendingDate,
                    Slot = LeaveRequestConstants.SlotMorning,
                    Reason = "Đưa con đi khám bệnh định kỳ",
                    Status = LeaveRequestConstants.Pending,
                    CreatedAt = _now.AddHours(-20)
                });
                _db.LeaveRequests.Add(new LeaveRequest
                {
                    StaffProfileId = approved.Id,
                    LeaveDate = approvedDate,
                    Slot = LeaveRequestConstants.SlotAfternoon,
                    Reason = "Tham dự hội thảo nha khoa",
                    Status = LeaveRequestConstants.Approved,
                    ReviewedByUserId = _managerUserId,
                    ReviewedAt = _now.AddDays(-2),
                    CreatedAt = _now.AddDays(-4)
                });
                if (_shifts.TryGetValue((approved.Id, approvedDate, false), out var off))
                {
                    off.IsPresent = false;
                    off.AbsenceReason = "Nghỉ phép đã duyệt: tham dự hội thảo nha khoa";
                }
                _db.LeaveRequests.Add(new LeaveRequest
                {
                    StaffProfileId = SecondDesk.Id,
                    LeaveDate = _today.AddDays(OpenDay(3)),
                    Slot = LeaveRequestConstants.SlotMorning,
                    Reason = "Việc gia đình",
                    Status = LeaveRequestConstants.Rejected,
                    ReviewedByUserId = _managerUserId,
                    ReviewedAt = _now.AddDays(-1),
                    RejectionReason = "Ca sáng hôm đó thiếu lễ tân, vui lòng đổi ngày khác",
                    CreatedAt = _now.AddDays(-3)
                });
            }

            // Past shifts are worked; today's is started once its start time has come (on time); later ones not yet,
            // so starting a shift early, late or never (auto absent at the end) can still be tried
            private void AddShift(StaffProfile person, string assignment, DateOnly date, int day, TimeOnly start, TimeOnly end, bool morning)
            {
                var started = day < 0 || (day == 0 && start <= TimeOnly.FromDateTime(ClinicClock.ToClinicTime(_now)));
                var shift = new StaffSchedule
                {
                    StaffProfileId = person.Id,
                    RoomId = _staffRoom.TryGetValue(person.Id, out var room) ? room?.Id : null,
                    ScheduleDate = date,
                    ShiftStart = start,
                    ShiftEnd = end,
                    Assignment = assignment,
                    IsPresent = started ? true : null,
                    ActualStartTime = started ? start : null,
                    ActualEndTime = day < 0 ? end : null,
                    CreatedAt = At(Math.Min(day, 0) - 20, "08:00")
                };
                _db.StaffSchedules.Add(shift);
                _shifts[(person.Id, date, morning)] = shift;
            }

            // ---------- Patients ----------

            public async Task CreatePatientsAsync(UserManager<ApplicationUser> userManager, string? password)
            {
                if (string.IsNullOrWhiteSpace(password))
                {
                    _logger.LogWarning("{Key} is empty: the demo patients get no portal account.", PasswordConfigKey);
                }

                var roster = InTreatment.Concat(Newcomers).ToArray();
                for (var i = 0; i < roster.Length; i++)
                {
                    var person = roster[i];
                    var createdDay = i < InTreatment.Length ? Courses.First(c => c.Patient == i).Start - 3 : -1 - i % 5;
                    if (!string.IsNullOrWhiteSpace(password) && WithAccount.Contains(i) && person.Phone != null)
                    {
                        _userIds[i] = await CreateAccountAsync(userManager, person, password, createdDay);
                    }
                    var holder = person.Holder is int h ? _userIds[h] : null;
                    _patients[i] = await NewPatientAsync(person, createdDay, _userIds[i], holder);
                }
            }

            private async Task<string?> CreateAccountAsync(UserManager<ApplicationUser> userManager, Person person, string password, int day)
            {
                var phone = ToE164(person.Phone!);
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

            private async Task<Patient> NewPatientAsync(Person person, int createdDay, string? userId, string? holderUserId)
            {
                var createdAt = At(createdDay, "09:00");
                var patient = new Patient
                {
                    UserId = userId,
                    ManagedByUserId = holderUserId,
                    Relationship = holderUserId != null ? person.Relationship : null,
                    PatientCode = await PatientCodeSequence.NextAsync(_db),
                    FullName = person.Name,
                    PhoneNumber = person.Phone != null ? ToE164(person.Phone) : null,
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
                        CreatedByUserId = Desk.UserId,
                        CreatedAt = createdAt
                    });
                }

                _db.Patients.Add(patient);
                return patient;
            }

            public async Task BuildPatientsAsync()
            {
                foreach (var course in Courses)
                {
                    BuildCourse(course);
                }

                // Visits that did not happen
                Missed(8, -12, AppointmentConstants.NoShowStatus, null);
                Missed(19, -5, AppointmentConstants.CancelledStatus, "Bệnh nhân báo bận việc gia đình");

                BuildToday();
                BuildRequests();
                await Task.CompletedTask;
            }

            public void LinkSessions()
            {
                foreach (var (visit, stage) in _sessionLinks)
                {
                    visit.TreatmentPlanStageId = stage.Id;
                }
            }

            // ---------- Treatment courses ----------

            private void BuildCourse(Course course)
            {
                var spec = PlanCatalog[course.Plan];
                var tooth = course.Tooth ?? spec.DefaultTooth;
                string T(string text) => text.Replace("{t}", tooth ?? string.Empty);
                var patient = _patients[course.Patient];
                var doctor = Doc(course.Doctor);

                // The exam where the plan was made, with its film and prescription
                var first = Finished(patient, doctor, course.Start, NextTime(), new[] { Of(_exam) }, T(spec.Complaint), T(spec.Notes),
                    spec.Diagnoses.Select(d => (d.Code, d.Name, d.OnTooth ? tooth : null)).ToArray());
                if (spec.Film != null)
                {
                    Film(first, doctor, spec.Film, T, course.Picture);
                }
                if (spec.Drugs.Length > 0)
                {
                    Prescribe(first, spec.Drugs);
                }
                _examInvoices[course.Patient] = Bill(first, paid: true);

                var lines = spec.Stages.Select(s => Proc(s.Services)).ToArray();
                var prices = spec.Stages.Select((s, i) => s.Price ?? lines[i].Price).ToArray();
                var plan = new TreatmentPlan
                {
                    Examination = first.Examination!,
                    Patient = patient,
                    CreatedByDoctor = doctor,
                    PlanName = T(spec.Name),
                    Description = T(spec.Description),
                    TotalStages = spec.Stages.Length,
                    EstimatedTotalCost = prices.Sum(),
                    Status = TreatmentPlanConstants.InProgress,
                    ApprovedAt = first.CheckInAt!.Value.AddMinutes(50),
                    CreatedAt = first.CheckInAt!.Value.AddMinutes(40)
                };
                _db.TreatmentPlans.Add(plan);
                first.Examination!.FollowUpDate = _today.AddDays(course.Next?.Day ?? (course.Done.LastOrDefault() + 14));
                first.Examination.FollowUpNotes = "Theo kế hoạch điều trị: " + plan.PlanName;

                var invoice = new Invoice
                {
                    InvoiceNumber = NextInvoiceNumber(_today.AddDays(course.Start)),
                    Patient = patient,
                    TreatmentPlan = plan,
                    PaymentStatus = InvoiceConstants.Unpaid,
                    Notes = "Hóa đơn kế hoạch điều trị",
                    CreatedAt = plan.ApprovedAt!.Value,
                    CreatedByUserId = Desk.UserId
                };
                _db.Invoices.Add(invoice);
                _planInvoices[course.Patient] = invoice;

                var stages = new List<TreatmentPlanStage>();
                for (var k = 0; k < spec.Stages.Length; k++)
                {
                    var stage = new TreatmentPlanStage
                    {
                        StageNumber = k + 1,
                        StageName = spec.Stages[k].Name,
                        Service = lines[k].Service,
                        ServiceVariant = lines[k].Variant,
                        EstimatedCost = prices[k],
                        StageStatus = TreatmentPlanConstants.StageStatus.Scheduled,
                        AssignedDoctor = doctor,
                        DurationMinutes = lines[k].Variant?.EstimatedMinutes ?? lines[k].Service.EstimatedMinutes ?? 30,
                        CreatedAt = plan.CreatedAt
                    };
                    stage.Procedures.Add(new TreatmentStageProcedure
                    {
                        SortOrder = 1,
                        Name = spec.Stages[k].Name,
                        Unit = "lần",
                        Quantity = 1,
                        UnitPrice = prices[k],
                        ProcedureCatalogItemId = _catalog.FirstOrDefault(c => c.IsActive && Contains(spec.Stages[k].Name, c.Name))?.Id,
                        ServiceId = lines[k].Service.Id,
                        ServiceVariantId = lines[k].Variant?.Id,
                        IsExtra = false
                    });
                    plan.Stages.Add(stage);
                    stages.Add(stage);
                    invoice.Items.Add(new InvoiceItem
                    {
                        TreatmentPlanStage = stage,
                        ServiceName = stage.StageName!,
                        Description = $"Đợt {stage.StageNumber}",
                        UnitPrice = prices[k],
                        Quantity = 1,
                        Amount = prices[k],
                        SortOrder = k
                    });
                }
                invoice.TotalAmount = invoice.Items.Sum(i => i.Amount);
                invoice.FinalAmount = invoice.TotalAmount;

                // Sessions done before today, paid at the desk the same day (the last one leaves Owe unpaid)
                var index = 0;
                foreach (var day in course.Done)
                {
                    var owe = index == course.Done.Length - 1 ? course.Owe : 0m;
                    var visit = Session(patient, doctor, first, stages[index], spec.Stages[index], lines[index], day, NextTime());
                    if (prices[index] - owe > 0)
                    {
                        AddPayment(invoice, prices[index] - owe, visit.UpdatedAt!.Value.AddMinutes(10), stages[index]);
                    }
                    index++;
                }

                // A session finished this morning, at the desk now (not paid, paid in cash, or a transfer waiting)
                if (course.Today is { } today && index < stages.Count)
                {
                    var visit = Session(patient, doctor, first, stages[index], spec.Stages[index], lines[index], 0, today.Time);
                    var paidAt = visit.UpdatedAt!.Value.AddMinutes(10);
                    if (today.Pay == TodayPay.Cash)
                    {
                        AddPayment(invoice, prices[index], paidAt, stages[index], PaymentConstants.Cash);
                    }
                    else if (today.Pay == TodayPay.QrPending)
                    {
                        AddPayment(invoice, prices[index], paidAt, stages[index], PaymentConstants.QrTransfer, PaymentConstants.Pending);
                    }
                    index++;
                }

                // Every session done: the plan is finished
                if (index == stages.Count)
                {
                    plan.Status = TreatmentPlanConstants.Completed;
                    plan.UpdatedAt = At(course.Done.LastOrDefault(course.Start), "17:00");
                }

                // The next session, booked
                var lastDay = course.Today != null ? 0 : course.Done.LastOrDefault(course.Start);
                if (course.Next is { } next && index < stages.Count)
                {
                    var stage = stages[index];
                    var day = next.Day > 1 ? OpenDay(next.Day) : next.Day;
                    var by = next.By switch
                    {
                        "self" => _userIds[course.Patient] ?? Desk.UserId,
                        "holder" => patient.ManagedByUserId ?? Desk.UserId,
                        _ => Desk.UserId
                    };
                    var visit = Upcoming(patient, doctor, day, next.Time, new[] { lines[index] }, next.Status,
                        $"Buổi {stage.StageNumber} kế hoạch: {stage.StageName}", by);
                    visit.ParentAppointment = first;
                    stage.ScheduledDate = visit.AppointmentDate;
                    _sessionLinks.Add((visit, stage));
                    _nextVisits[course.Patient] = visit;
                    lastDay = day;
                    index++;
                }

                // Later sessions: planned dates only
                for (var k = index; k < stages.Count; k++)
                {
                    lastDay += 21;
                    stages[k].ScheduledDate = _today.AddDays(OpenDay(lastDay));
                }

                InvoiceMoneyHelper.Recalculate(invoice);
            }

            // A session of a plan, done: the visit, its record, the stage completed
            private Appointment Session(Patient patient, StaffProfile doctor, Appointment first, TreatmentPlanStage stage, StageSpec spec, Line line,
                int day, string time)
            {
                var queueType = line.Service.RequiredRoomType == RoomTypeConstants.MinorSurgery ? QueueConstants.MinorSurgeryType : QueueConstants.TreatmentType;
                var primary = first.Examination!.Diagnoses.FirstOrDefault();
                var visit = Finished(patient, doctor, day, time, new[] { line }, $"Buổi {stage.StageNumber}: {stage.StageName}",
                    spec.Result ?? $"Đã thực hiện {stage.StageName!.ToLowerInvariant()}, bệnh nhân hợp tác tốt, không đau sau thủ thuật.",
                    primary != null ? new[] { (primary.DiagnosisCode ?? "", primary.DiagnosisName, primary.Teeth) } : Array.Empty<(string, string, string?)>(),
                    queueType);
                visit.ParentAppointment = first;
                stage.Appointment = visit;
                stage.StageStatus = TreatmentPlanConstants.StageStatus.Completed;
                stage.ScheduledDate = visit.AppointmentDate;
                stage.ActualDate = visit.AppointmentDate;
                stage.ActualCost = stage.EstimatedCost;
                stage.PerformedByDoctor = doctor;
                stage.Result = spec.Result ?? "Hoàn thành, răng không đau sau thủ thuật.";
                stage.CompletedAt = visit.UpdatedAt;
                _sessionLinks.Add((visit, stage));
                return visit;
            }

            private void Missed(int patientIndex, int day, string status, string? reason)
            {
                var course = Courses.First(c => c.Patient == patientIndex);
                var doctor = Doc(course.Doctor);
                var visit = NewAppointment(_patients[patientIndex], doctor, day, DutyTime(doctor, "15:00"), new[] { Of(_exam) }, status,
                    "Tái khám theo hẹn", Desk.UserId);
                if (status == AppointmentConstants.CancelledStatus)
                {
                    visit.CancellationReason = reason;
                    visit.CancelledAt = At(day - 1, "19:00");
                    visit.CancelledByUserId = _userIds[patientIndex] ?? Desk.UserId;
                }
                visit.UpdatedAt = At(day, "21:00");
            }

            // ---------- Today ----------

            private void BuildToday()
            {
                // Newcomers 20..29 and patient 7 (a check of her temporary denture)
                var trang = InService(20, 0, "08:00", "Ê buốt răng hàm khi uống nước lạnh");

                var duc = InService(21, 1, "08:30", "Răng khôn hàm dưới mọc, đau âm ỉ");
                OrderFilm(duc, Doc(1), "PANORAMIC", "Hai hàm", "Đánh giá răng khôn và ống thần kinh", done: false);

                var duyen = InService(22, 2, "08:30", "Răng hàm lung lay, chảy máu chân răng");
                OrderFilm(duyen, Doc(2), "PANORAMIC", "Hai hàm", "Đánh giá mức tiêu xương ổ răng", done: true);

                var bao = Finished(_patients[27], Doc(1), 0, "09:00", new[] { Of(_exam) }, "Tư vấn niềng răng",
                    "Răng cửa trên chen chúc 4 mm, khớp cắn sâu nhẹ. Tư vấn chỉnh nha mắc cài hoặc khay trong, hẹn quay lại sau khi cân nhắc chi phí.",
                    new[] { ("K07.3", "Bất thường vị trí răng", (string?)null) });
                Film(bao, bao.Doctor!, new FilmSpec("CEPHALOMETRIC", new[] { "Cephalometric" }, "Sọ nghiêng", "Phân tích xương hàm trước chỉnh nha",
                    "Góc ANB 4 độ, răng cửa trên nghiêng ra trước nhẹ."), t => t, true);
                bao.Examination!.FollowUpDate = _today.AddDays(14);
                bao.Examination.FollowUpNotes = "Quay lại chốt phương án chỉnh nha";
                Bill(bao, paid: false, examFee: true);

                CheckedIn(23, 0, "09:00", "Khám tổng quát, lấy cao răng", 0, null);
                CheckedIn(28, 2, "09:00", "Khám răng định kỳ khi mang thai", 1, "Phụ nữ có thai");
                CheckedIn(26, 0, "09:30", "Đau khớp hàm dữ dội, không há miệng được", 2, "Cấp cứu");
                CheckedIn(25, 2, "09:30", "Đau khớp hàm khi nhai, nghiến răng ban đêm", 0, null);
                CheckedIn(7, 2, "10:00", "Hàm tạm cấn lợi, đau khi nhai", 0, null);

                // Later today and the next days: to confirm, check in, move or cancel
                Upcoming(_patients[24], Doc(3), 0, "18:00", new[] { Of(_exam) }, Pending, "Khám lần đầu: " + NewcomerReasons[4], _userIds[24] ?? Desk.UserId);
                _ = trang;
            }

            private Appointment ArrivedVisit(int patientIndex, int doctorIndex, string time, string status, string complaint)
            {
                var doctor = Doc(doctorIndex);
                var visit = NewAppointment(_patients[patientIndex], doctor, 0, time, new[] { Of(_exam) }, status, "Khám: " + complaint,
                    _userIds[patientIndex] ?? Desk.UserId);
                visit.CheckInAt = At(0, time).AddMinutes(-10);
                visit.UpdatedAt = visit.CheckInAt;
                VisitCount++;
                return visit;
            }

            private void CheckedIn(int patientIndex, int doctorIndex, string time, string complaint, int priority, string? reason)
            {
                var visit = ArrivedVisit(patientIndex, doctorIndex, time, AppointmentConstants.CheckedInStatus, complaint);
                visit.Priority = priority;
                visit.PriorityReason = reason;
                visit.QueueEntries.Add(new QueueEntry
                {
                    QueueType = QueueConstants.ExaminationType,
                    RoomId = RoomOf(visit.Doctor!)?.Id,
                    AssignedStaff = visit.Doctor,
                    QueueNumber = NextQueueNumber(QueueConstants.ExaminationType),
                    Priority = priority,
                    PriorityReason = reason,
                    Status = QueueConstants.Waiting,
                    CreatedAt = visit.CheckInAt!.Value
                });
                ExamFeeInvoice(visit);
            }

            // Being examined now (the doctor started the record)
            private Appointment InService(int patientIndex, int doctorIndex, string time, string complaint)
            {
                var visit = ArrivedVisit(patientIndex, doctorIndex, time, AppointmentConstants.InServiceStatus, complaint);
                var start = At(0, time).AddMinutes(5);
                visit.Examination = new Examination
                {
                    Patient = visit.Patient,
                    Doctor = visit.Doctor!,
                    ChiefComplaint = complaint,
                    ExaminationStatus = ExaminationConstants.InProgress,
                    CreatedAt = start
                };
                visit.QueueEntries.Add(new QueueEntry
                {
                    QueueType = QueueConstants.ExaminationType,
                    RoomId = RoomOf(visit.Doctor!)?.Id,
                    AssignedStaff = visit.Doctor,
                    QueueNumber = NextQueueNumber(QueueConstants.ExaminationType),
                    Status = QueueConstants.InProgress,
                    CalledAt = start.AddMinutes(-2),
                    StartedAt = start,
                    RunningSince = start,
                    CreatedAt = visit.CheckInAt!.Value
                });
                ExamFeeInvoice(visit);
                return visit;
            }

            // The doctor ordered a film during the exam: still to take (patient at imaging, exam paused) or taken and back
            // in the doctor's line with the picture to review
            private void OrderFilm(Appointment visit, StaffProfile doctor, string code, string area, string indication, bool done)
            {
                var service = Imaging(code, "Panorama");
                if (service == null)
                {
                    return;
                }
                var exam = visit.Examination!;
                var at = exam.CreatedAt.AddMinutes(10);
                var technician = TechOn(visit.AppointmentDate);
                var request = new ImagingRequest
                {
                    RequestedByDoctor = doctor,
                    ImagingType = Truncate(service.ServiceName, ImagingRequestConstants.ImagingTypeMaxLength),
                    Service = service,
                    TargetArea = area,
                    ClinicalIndication = indication,
                    RequiredImageCount = 1,
                    RequestStatus = done ? ImagingRequestConstants.Completed : ImagingRequestConstants.Pending,
                    ReceivedByTechnician = done ? technician : null,
                    ReceivedAt = done ? at.AddMinutes(5) : null,
                    CreatedAt = at,
                    UpdatedAt = done ? at.AddMinutes(20) : at
                };
                exam.ImagingRequests.Add(request);

                var examEntry = visit.QueueEntries.First();
                examEntry.Status = done ? QueueConstants.Waiting : QueueConstants.Paused;
                examEntry.RunningSince = null;
                examEntry.ElapsedSeconds = 10 * 60;
                visit.QueueEntries.Add(new QueueEntry
                {
                    QueueType = QueueConstants.ImagingType,
                    RoomId = _xrayRoom?.Id,
                    AssignedStaff = done ? technician : null,
                    QueueNumber = NextQueueNumber(QueueConstants.ImagingType),
                    Status = done ? QueueConstants.Completed : QueueConstants.Waiting,
                    CalledAt = done ? at.AddMinutes(3) : null,
                    StartedAt = done ? at.AddMinutes(5) : null,
                    ElapsedSeconds = done ? 15 * 60 : 0,
                    CompletedAt = done ? at.AddMinutes(20) : null,
                    CreatedAt = at
                });
                visit.ServiceItems.Add(new AppointmentServiceItem
                {
                    Service = service,
                    DurationMinutes = service.EstimatedMinutes ?? 15,
                    PriceAtBooking = service.ReferencePrice,
                    CreatedAt = at
                });
                var invoice = _db.Invoices.Local.First(i => i.Appointment == visit);
                invoice.Items.Add(new InvoiceItem
                {
                    Service = service,
                    ServiceName = service.ServiceName,
                    Description = $"{request.ImagingType} - {area}",
                    UnitPrice = service.ReferencePrice,
                    Quantity = 1,
                    Amount = service.ReferencePrice,
                    ImagingRequest = request,
                    SortOrder = invoice.Items.Count
                });
                invoice.TotalAmount = invoice.Items.Sum(i => i.Amount);
                invoice.FinalAmount = invoice.TotalAmount;
                if (done && technician != null)
                {
                    _pictures.Add(new Picture(request, service.ServiceCode, technician, null, "", at.AddMinutes(15)));
                }
            }

            // ---------- Change requests and refunds ----------

            private void BuildRequests()
            {
                if (_nextVisits.TryGetValue(6, out var move))
                {
                    _db.AppointmentChangeRequests.Add(new AppointmentChangeRequest
                    {
                        Patient = _patients[6],
                        Appointment = move,
                        RequestType = AppointmentChangeRequestConstants.Type.Reschedule,
                        Reason = "Bận công tác đột xuất",
                        PreferredTimes = "Sáng thứ Bảy tuần sau\nChiều thứ Hai tuần sau",
                        Note = "Nhờ phòng khám giữ đúng bác sĩ đang điều trị.",
                        Status = AppointmentChangeRequestConstants.Status.Pending,
                        CreatedAt = _now.AddHours(-3)
                    });
                }
                if (_nextVisits.TryGetValue(16, out var drop))
                {
                    _db.AppointmentChangeRequests.Add(new AppointmentChangeRequest
                    {
                        Patient = _patients[16],
                        Appointment = drop,
                        RequestType = AppointmentChangeRequestConstants.Type.Cancel,
                        Reason = "Đi công tác nước ngoài 3 tuần",
                        Note = "Về nước sẽ gọi lại để đặt buổi tiếp theo.",
                        Status = AppointmentChangeRequestConstants.Status.Pending,
                        CreatedAt = _now.AddHours(-5)
                    });
                }

                // To approve (manager), to pay out (receptionist), done
                Refund(_planInvoices[9], 500000m, null, PaymentConstants.RefundRequestStatus.Pending,
                    "Áp dụng ưu đãi khách hàng thân thiết sau khi đã thu tiền buổi 1", -1);
                var tam = _examInvoices[19];
                Refund(tam, 100000m, tam.FinalAmount - 100000m, PaymentConstants.RefundRequestStatus.Approved,
                    "Phim chụp mờ phải chụp lại, hoàn một phần phí chụp", -2);
                var lanAnh = _examInvoices[5];
                Refund(lanAnh, 300000m, lanAnh.FinalAmount - 300000m, PaymentConstants.RefundRequestStatus.Processed,
                    "Thu nhầm phí chụp chỉnh nha 3D theo giá cũ", Courses.First(c => c.Patient == 5).Start + 1);
            }

            private void Refund(Invoice invoice, decimal amount, decimal? workDone, string status, string reason, int day)
            {
                var payment = invoice.Payments.FirstOrDefault(p => p.PaymentStatus == PaymentConstants.Confirmed);
                var at = At(day, "10:00");
                var refund = new RefundAdjustmentRequest
                {
                    Invoice = invoice,
                    Payment = payment,
                    RequestType = PaymentConstants.RefundRequestType.Refund,
                    Amount = amount,
                    RequestedAmount = amount,
                    WorkDoneAmount = workDone,
                    Reason = reason,
                    Status = status,
                    RequestedByUserId = Desk.UserId,
                    CreatedAt = at
                };
                if (status != PaymentConstants.RefundRequestStatus.Pending)
                {
                    refund.ApprovedByUserId = _managerUserId;
                    refund.ApprovedAt = at.AddHours(2);
                }
                if (status == PaymentConstants.RefundRequestStatus.Processed)
                {
                    refund.ProcessedByUserId = Desk.UserId;
                    refund.ProcessedAt = at.AddHours(3);
                }
                invoice.RefundAdjustmentRequests.Add(refund);
                _refunds.Add(refund);
                InvoiceMoneyHelper.Recalculate(invoice);
            }

            // ---------- Pictures ----------

            public async Task StorePicturesAsync()
            {
                foreach (var picture in _pictures)
                {
                    var request = picture.Request;
                    var name = new string(picture.Code.Where(c => char.IsLetterOrDigit(c) || c == '_').ToArray()).ToLowerInvariant() + ".png";
                    var sample = Path.Combine(AppContext.BaseDirectory, ImagingConsoleConstants.SamplesFolder, name);
                    string path;
                    long? size = null;
                    if (_fileStore != null && File.Exists(sample))
                    {
                        var data = await File.ReadAllBytesAsync(sample);
                        path = string.Join('/', picture.At.ToString("yyyy", CultureInfo.InvariantCulture), picture.At.ToString("MM", CultureInfo.InvariantCulture),
                            ImagingCaptureConstants.OrderReferencePrefix + request.Id, $"{ImagingRequestConstants.UploadFolderPrefix}_{Guid.NewGuid():N}.png");
                        await _fileStore.SaveAsync(path, data);
                        size = data.LongLength;
                    }
                    else
                    {
                        // No sample for this film: a picture the web app ships
                        path = ImagingCaptureConstants.MockFilePrefix + "xray/pano_full_adult_01.png";
                        name = "pano_full_adult_01.png";
                    }

                    var reviewed = picture.Reviewer != null;
                    _db.ImagingResults.Add(new ImagingResult
                    {
                        ImagingRequestId = request.Id,
                        UploadedByTechnicianId = picture.Technician.Id,
                        FilePath = path,
                        FileName = name,
                        FileSize = size,
                        MimeType = ImagingConsoleConstants.PngMimeType,
                        TechnicianNotes = "Ảnh rõ, đúng vùng chỉ định.",
                        ReviewStatus = reviewed ? MedicalRecordConstants.ReviewedImageStatus : MedicalRecordConstants.PendingImageStatus,
                        ReviewedByDoctorId = picture.Reviewer?.Id,
                        DoctorNotes = reviewed ? picture.Reading : null,
                        ReviewedAt = reviewed ? picture.At.AddMinutes(10) : null,
                        CreatedAt = picture.At
                    });
                    PictureCount++;
                }
            }

            // ---------- Cash desk ----------

            // Sessions of the last 3 days (closed; the 2 oldest reconciled, yesterday's not yet, with a handover) and today's
            // session of the first receptionist, open. Figures come from the payments seeded above.
            public void BuildCash()
            {
                var first = Desk;
                var second = SecondDesk;
                foreach (var day in new[] { -3, -2 })
                {
                    var session = ClosedSession(first, day, "07:30", "19:30", null, day == -2 ? 20000m : 0m);
                    if (_managerUserId != null)
                    {
                        _db.DailyReconciliations.Add(new DailyReconciliation
                        {
                            ClinicDate = _today.AddDays(day),
                            SessionCount = 1,
                            CashCollected = session.CashCollected ?? 0m,
                            CashExpected = session.ExpectedCash ?? 0m,
                            CashCounted = session.CountedCash ?? 0m,
                            CashDifference = session.Difference ?? 0m,
                            TransferConfirmed = session.TransferConfirmed ?? 0m,
                            RefundTotal = session.RefundPaidOut ?? 0m,
                            Notes = day == -2 ? "Thiếu 20.000đ tiền mặt, đã nhắc lễ tân kiểm đếm kỹ." : null,
                            ConfirmedByUserId = _managerUserId,
                            ConfirmedAt = At(day + 1, "07:45")
                        });
                    }
                }

                // Yesterday: morning desk handed over to the afternoon desk; the day waits for the manager
                ClosedSession(second, -1, "07:30", "12:30", first.UserId, 0m);
                var afternoon = ClosedSession(first, -1, "12:30", "19:30", null, 0m, expense: (CashSessionConstants.ExpenseSupplies, 200000m, "Mua bông gạc, găng tay"));
                _ = afternoon;

                var opened = At(0, "07:30");
                if (opened > _now)
                {
                    opened = _now.AddMinutes(-1);
                }
                var today = new CashSession
                {
                    OpenedByUserId = first.UserId,
                    OpenedAt = opened,
                    OpeningCash = 2000000m,
                    Status = CashSessionConstants.Open,
                    CreatedAt = opened
                };
                today.Expenses.Add(new CashExpense
                {
                    Amount = 50000m,
                    Category = CashSessionConstants.ExpenseOther,
                    Description = "Mua nước uống cho phòng chờ",
                    CreatedByUserId = first.UserId,
                    CreatedAt = opened.AddMinutes(20)
                });
                _db.CashSessions.Add(today);
            }

            private CashSession ClosedSession(StaffProfile desk, int day, string from, string to, string? handoverTo, decimal shortBy,
                (string Category, decimal Amount, string Description)? expense = null)
            {
                var opened = At(day, from);
                var closed = At(day, to);
                var mine = _payments.Where(p => p.ConfirmedByUserId == desk.UserId && p.PaymentStatus == PaymentConstants.Confirmed
                    && p.PaidAt >= opened && p.PaidAt <= closed).ToList();
                var cash = mine.Where(p => p.PaymentMethod == PaymentConstants.Cash).Sum(p => p.Amount);
                var transfer = mine.Where(p => p.PaymentMethod != PaymentConstants.Cash).Sum(p => p.Amount);
                var refunds = _refunds.Where(r => r.ProcessedByUserId == desk.UserId && r.ProcessedAt >= opened && r.ProcessedAt <= closed).Sum(r => r.Amount);
                var spent = expense?.Amount ?? 0m;
                var expected = 2000000m + cash - spent - refunds;
                var session = new CashSession
                {
                    OpenedByUserId = desk.UserId,
                    OpenedAt = opened,
                    OpeningCash = 2000000m,
                    Status = CashSessionConstants.Closed,
                    ClosedAt = closed,
                    CashCollected = cash,
                    TransferConfirmed = transfer,
                    ExpenseTotal = spent,
                    RefundPaidOut = refunds,
                    ExpectedCash = expected,
                    CountedCash = expected - shortBy,
                    Difference = -shortBy,
                    CountedTransfer = transfer,
                    TransferDifference = 0m,
                    HandoverToUserId = handoverTo,
                    Notes = shortBy != 0 ? $"Thiếu {shortBy:N0}đ khi kiểm đếm cuối ca." : handoverTo != null ? "Bàn giao quỹ cho ca chiều." : null,
                    CreatedAt = opened,
                    UpdatedAt = closed
                };
                if (expense is { } e)
                {
                    session.Expenses.Add(new CashExpense
                    {
                        Amount = e.Amount,
                        Category = e.Category,
                        Description = e.Description,
                        CreatedByUserId = desk.UserId,
                        CreatedAt = opened.AddHours(1)
                    });
                }
                _db.CashSessions.Add(session);
                return session;
            }

            // ---------- Shared helpers ----------

            private string NextTime() => VisitTimes[_timeIndex++ % VisitTimes.Length];

            private int NextQueueNumber(string type)
            {
                _queueNumbers[type] = _queueNumbers.GetValueOrDefault(type) + 1;
                return _queueNumbers[type];
            }

            private Room? RoomOf(StaffProfile staff) => _staffRoom.TryGetValue(staff.Id, out var room) ? room : null;

            // A day ahead that has shifts (no Sunday)
            private int OpenDay(int day)
            {
                while (_today.AddDays(day).DayOfWeek == DayOfWeek.Sunday)
                {
                    day++;
                }
                return day;
            }

            private int PastDay(int day)
            {
                while (day < 0 && _today.AddDays(day).DayOfWeek == DayOfWeek.Sunday)
                {
                    day--;
                }
                return day;
            }

            // Who took the money: yesterday morning the second receptionist, otherwise the first
            private StaffProfile DeskAt(DateTimeOffset at) =>
                at.ToOffset(Offset).Date == _today.AddDays(-1).ToDateTime(TimeOnly.MinValue) && at.ToOffset(Offset).TimeOfDay < TimeSpan.FromHours(12.5)
                    ? SecondDesk
                    : Desk;

            private DateTimeOffset At(int day, string time) => new(_today.AddDays(day).ToDateTime(Parse(time)), Offset);

            private static TimeOnly Parse(string time) => TimeOnly.ParseExact(time, "HH:mm", CultureInfo.InvariantCulture);

            private static string ToE164(string phone) => "+84" + phone[1..];

            private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];

            private static bool Contains(string text, string part) =>
                CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, part, CompareOptions.IgnoreCase) >= 0;
        }

        private sealed partial class Builder
        {
            // A visit that is over: checked in, examined (the record locked after a month), the line of the day finished
            private Appointment Finished(Patient patient, StaffProfile doctor, int day, string time, Line[] lines, string complaint, string notes,
                (string Code, string Name, string? Tooth)[] diagnoses, string? queueType = null)
            {
                time = DutyTime(doctor, time);
                if (day < 0)
                {
                    day = PastDay(day);
                }
                var start = At(day, time);
                var visit = NewAppointment(patient, doctor, day, time, lines, AppointmentConstants.CompletedStatus, complaint, Desk.UserId);
                visit.CheckInAt = start.AddMinutes(-10);
                visit.UpdatedAt = start.AddMinutes(50);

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

                var type = queueType ?? QueueConstants.ExaminationType;
                visit.QueueEntries.Add(new QueueEntry
                {
                    QueueType = type,
                    RoomId = RoomOf(doctor)?.Id,
                    QueueNumber = day == 0 ? NextQueueNumber(type) : 1 + VisitCount % 20,
                    Status = QueueConstants.Completed,
                    AssignedStaff = doctor,
                    CalledAt = start.AddMinutes(-2),
                    StartedAt = start,
                    ElapsedSeconds = 40 * 60,
                    CompletedAt = start.AddMinutes(40),
                    CreatedAt = start.AddMinutes(-10)
                });
                VisitCount++;
                return visit;
            }

            // A booked visit ahead (the slot of the doctor moves by 30 minutes when already taken)
            private Appointment Upcoming(Patient patient, StaffProfile doctor, int day, string time, Line[] lines, string status, string notes, string? createdBy)
            {
                var start = Parse(DutyTime(doctor, time));
                var date = _today.AddDays(day);
                while (!_busySlots.Add((doctor.Id, date, start)))
                {
                    start = start.AddMinutes(30);
                }
                var visit = NewAppointment(patient, doctor, day, start.ToString("HH:mm"), lines, status, notes, createdBy);
                // A booking waiting more than 4 hours shows among the late ones to confirm
                visit.CreatedAt = status == AppointmentConstants.PendingStatus ? _now.AddHours(-6) : _now.AddDays(-3);
                foreach (var item in visit.ServiceItems)
                {
                    item.CreatedAt = visit.CreatedAt;
                }
                VisitCount++;
                return visit;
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

            // A film taken and read during the exam: completed and billed, the reading in the record; with picture = true the
            // picture is stored too (reviewed by the doctor)
            private void Film(Appointment visit, StaffProfile doctor, FilmSpec film, Func<string, string> text, bool picture)
            {
                var service = Imaging(film.Code, film.Names);
                if (service == null)
                {
                    return;
                }

                var exam = visit.Examination!;
                var at = exam.CreatedAt.AddMinutes(10);
                var technician = TechOn(visit.AppointmentDate);
                var reading = text(film.Reading);
                var request = new ImagingRequest
                {
                    RequestedByDoctor = doctor,
                    ImagingType = Truncate(service.ServiceName, ImagingRequestConstants.ImagingTypeMaxLength),
                    Service = service,
                    TargetArea = text(film.Area),
                    ClinicalIndication = film.Indication,
                    RequiredImageCount = 1,
                    RequestStatus = ImagingRequestConstants.Completed,
                    ReceivedByTechnician = technician,
                    ReceivedAt = at.AddMinutes(5),
                    Notes = "Kết quả: " + reading,
                    CreatedAt = at,
                    UpdatedAt = at.AddMinutes(25)
                };
                exam.ImagingRequests.Add(request);
                exam.ClinicalNotes = $"{exam.ClinicalNotes} Phim {service.ServiceName} ({request.TargetArea}): {reading}";
                visit.ServiceItems.Add(new AppointmentServiceItem
                {
                    Service = service,
                    DurationMinutes = service.EstimatedMinutes ?? 15,
                    PriceAtBooking = service.ReferencePrice,
                    CreatedAt = at
                });
                if (picture && technician != null)
                {
                    _pictures.Add(new Picture(request, service.ServiceCode, technician, doctor, reading, at.AddMinutes(15)));
                }
            }

            private static void Prescribe(Appointment visit, Drug[] drugs)
            {
                var exam = visit.Examination!;
                var prescription = new Prescription
                {
                    Patient = exam.Patient,
                    PrescribedByDoctor = exam.Doctor,
                    Status = PrescriptionConstants.Finalized,
                    CreatedAt = exam.CreatedAt.AddMinutes(35)
                };
                foreach (var (drug, index) in drugs.Select((x, i) => (x, i)))
                {
                    prescription.Items.Add(new PrescriptionItem
                    {
                        MedicationName = drug.Name,
                        Dosage = drug.Dosage,
                        Frequency = drug.Frequency,
                        Duration = drug.Duration,
                        Quantity = drug.Quantity,
                        Instructions = drug.Instructions,
                        SortOrder = index + 1
                    });
                }
                exam.Prescriptions.Add(prescription);
            }

            // ---------- Money ----------

            // The invoice of a visit, from its service lines (exam fee, films); paid in full at the desk, or still open
            private Invoice Bill(Appointment visit, bool paid, bool examFee = false)
            {
                var createdAt = (visit.CheckInAt ?? At(0, "08:00")).AddMinutes(1);
                var invoice = new Invoice
                {
                    InvoiceNumber = NextInvoiceNumber(visit.AppointmentDate),
                    Appointment = visit,
                    Patient = visit.Patient,
                    PaymentStatus = InvoiceConstants.Unpaid,
                    Notes = examFee ? CashierConstants.ExamFeeInvoiceNote : null,
                    CreatedAt = createdAt,
                    CreatedByUserId = Desk.UserId
                };
                var films = visit.Examination?.ImagingRequests.ToList() ?? new List<ImagingRequest>();
                foreach (var item in visit.ServiceItems)
                {
                    var film = films.FirstOrDefault(f => f.Service == item.Service);
                    if (film != null)
                    {
                        films.Remove(film);
                    }
                    invoice.Items.Add(new InvoiceItem
                    {
                        Service = item.Service,
                        ServiceName = item.Variant != null ? $"{item.Service.ServiceName} · {item.Variant.VariantName}" : item.Service.ServiceName,
                        Description = film != null ? $"{film.ImagingType} - {film.TargetArea}" : null,
                        UnitPrice = item.PriceAtBooking,
                        Quantity = 1,
                        Amount = item.PriceAtBooking,
                        ImagingRequest = film,
                        SortOrder = invoice.Items.Count
                    });
                }
                invoice.TotalAmount = invoice.Items.Sum(i => i.Amount);
                invoice.FinalAmount = invoice.TotalAmount;
                _db.Invoices.Add(invoice);
                if (paid && invoice.FinalAmount > 0)
                {
                    AddPayment(invoice, invoice.FinalAmount, (visit.UpdatedAt ?? createdAt).AddMinutes(10), null);
                }
                InvoiceMoneyHelper.Recalculate(invoice);
                return invoice;
            }

            // The exam-fee invoice opened at check-in, paid when the visit ends
            private void ExamFeeInvoice(Appointment visit)
            {
                var invoice = new Invoice
                {
                    InvoiceNumber = NextInvoiceNumber(visit.AppointmentDate),
                    Appointment = visit,
                    Patient = visit.Patient,
                    PaymentStatus = InvoiceConstants.Unpaid,
                    Notes = CashierConstants.ExamFeeInvoiceNote,
                    CreatedAt = visit.CheckInAt!.Value,
                    CreatedByUserId = Desk.UserId
                };
                invoice.Items.Add(new InvoiceItem
                {
                    Service = _exam,
                    ServiceName = _exam.ServiceName,
                    UnitPrice = _exam.ReferencePrice,
                    Quantity = 1,
                    Amount = _exam.ReferencePrice,
                    SortOrder = 0
                });
                invoice.TotalAmount = invoice.Items.Sum(i => i.Amount);
                invoice.FinalAmount = invoice.TotalAmount;
                _db.Invoices.Add(invoice);
            }

            // A receipt at the desk: cash, bank transfer or QR in turn when no method is given. A transfer still PENDING waits
            // for the bank (no confirmation yet).
            private void AddPayment(Invoice invoice, decimal amount, DateTimeOffset at, TreatmentPlanStage? stage, string? method = null,
                string status = PaymentConstants.Confirmed)
            {
                var methods = new[] { PaymentConstants.Cash, PaymentConstants.BankTransfer, PaymentConstants.QrTransfer };
                method ??= methods[_receiptCounter % methods.Length];
                var desk = DeskAt(at);
                var confirmed = status == PaymentConstants.Confirmed;
                _receiptCounter++;
                var date = DateOnly.FromDateTime(at.ToOffset(Offset).DateTime);
                var payment = new Payment
                {
                    Amount = amount,
                    PaymentMethod = method,
                    PaymentStatus = status,
                    TreatmentPlanStage = stage,
                    ReceiptCode = $"{CashierConstants.ReceiptCodePrefix}-{date:yyMMdd}-{_receiptCounter:D6}",
                    TransactionReference = method == PaymentConstants.Cash ? null : $"FT{date:yyMMdd}{_receiptCounter:D6}",
                    CreatedByUserId = desk.UserId,
                    CreatedAt = at,
                    PaidAt = confirmed ? at : null,
                    ConfirmedByUserId = confirmed ? desk.UserId : null
                };
                invoice.Payments.Add(payment);
                _payments.Add(payment);
                InvoiceMoneyHelper.Recalculate(invoice);
            }

            private string NextInvoiceNumber(DateOnly date) => $"{InvoiceConstants.NumberPrefix}-{date:yyMMdd}-{++_invoiceCounter:D6}";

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
                _logger.LogWarning("Demo data: no active service matches {Names}; the session uses the exam service.", string.Join(", ", names));
                return Of(_exam);
            }

            private Service? Imaging(string code, params string[] names)
            {
                var films = _services.Where(s => s.RequiredRoomType == RoomTypeConstants.XRay).ToList();
                return films.FirstOrDefault(s => string.Equals(s.ServiceCode, code, StringComparison.OrdinalIgnoreCase))
                    ?? names.Select(n => films.FirstOrDefault(s => Contains(s.ServiceName, n))).FirstOrDefault(s => s != null);
            }
        }

        // The treatment plans of the 20 patients in treatment, and where each one stands today
        // {t} in a text is replaced by the plan's tooth (or teeth)
        private sealed record Diagnosis(string Code, string Name, bool OnTooth = true);

        private sealed record FilmSpec(string Code, string[] Names, string Area, string Indication, string Reading);

        private sealed record Drug(string Name, string Dosage, string Frequency, string Duration, int Quantity, string? Instructions = null);

        // Price null = the price of the service line
        private sealed record StageSpec(string Name, string[] Services, decimal? Price = null, string? Result = null);

        private sealed record PlanSpec(
            string Name, string Description, string Complaint, string Notes, Diagnosis[] Diagnoses, FilmSpec? Film, Drug[] Drugs,
            StageSpec[] Stages, string? DefaultTooth = null);

        private static readonly Dictionary<string, PlanSpec> PlanCatalog = new()
        {
            ["RootCanal"] = new("Điều trị tủy và bọc sứ răng {t}", "Lấy tủy, trám bít ống tủy rồi bọc mão sứ để bảo vệ răng {t}.",
                "Đau nhức răng {t} về đêm, đau lan lên thái dương",
                "Răng {t} sâu lớn thông tủy, gõ đau, thử lạnh đau kéo dài. Chỉ định điều trị tủy 2 lần hẹn rồi bọc mão sứ.",
                new[] { new Diagnosis("K04.0", "Viêm tủy răng không hồi phục") },
                new FilmSpec("ENDODONTIC", new[] { "ống tủy", "quanh chóp" }, "Răng {t}", "Đánh giá ống tủy và vùng chóp", "Răng {t} có 3 ống tủy, dây chằng quanh chóp giãn nhẹ, chưa thấy nang chóp."),
                new[] { new Drug("Ibuprofen 400mg", "1 viên", "Khi đau, cách nhau ít nhất 6 giờ", "3 ngày", 6, "Uống sau ăn") },
                new[]
                {
                    new StageSpec("Mở tủy, lấy tủy, đặt thuốc", new[] { "Điều trị tủy" }, 800000m, "Đã lấy tủy, đặt Ca(OH)2, trám tạm."),
                    new StageSpec("Trám bít ống tủy", new[] { "Điều trị tủy" }, 700000m, "Ống tủy khô, đã trám bít bằng gutta-percha."),
                    new StageSpec("Mài cùi, gắn mão sứ Katana", new[] { "Răng sứ Katana", "Bọc răng sứ" }),
                }, "36"),
            ["Implant"] = new("Cấy ghép Implant răng {t}", "Cấy trụ Implant thay răng {t} đã mất, gắn trụ liền thương rồi lắp mão sứ.",
                "Mất răng {t} hơn 1 năm, ăn nhai khó",
                "Mất răng {t}, sống hàm đủ rộng, xương loại D2. Chỉ định cấy Implant 1 trụ, chờ tích hợp xương 3 tháng.",
                new[] { new Diagnosis("K08.1", "Mất răng do nhổ hoặc bệnh nha chu") },
                new FilmSpec("IMPLANT_PLANNING", new[] { "Implant" }, "Vùng răng {t}", "Khảo sát mật độ và chiều cao xương", "Chiều cao xương 11 mm, rộng 7 mm, cách ống thần kinh 3 mm: đặt được trụ 4.0 x 10 mm."),
                new[] { new Drug("Amoxicillin 500mg", "1 viên", "3 lần/ngày sau ăn", "5 ngày", 15, "Uống đủ liều, không tự ngưng"), new Drug("Paracetamol 500mg", "1 viên", "Khi đau", "3 ngày", 8) },
                new[]
                {
                    new StageSpec("Cấy trụ Implant", new[] { "Implant" }, 12000000m, "Trụ ổn định sơ khởi tốt, khâu 3 mũi."),
                    new StageSpec("Gắn trụ liền thương (abutment)", new[] { "Implant" }, 2000000m, "Mô mềm lành tốt, đã gắn abutment."),
                    new StageSpec("Lắp mão sứ trên Implant", new[] { "Implant" }, 4000000m),
                }, "46"),
            ["Braces"] = new("Niềng răng mắc cài kim loại", "Chỉnh nha cố định 2 hàm, siết dây định kỳ mỗi tháng.",
                "Răng hàm trên chen chúc, hô nhẹ, muốn niềng răng",
                "Khớp cắn loại II, răng cửa trên chen chúc 5 mm. Chỉ định chỉnh nha mắc cài kim loại, nhổ 2 răng 14, 24.",
                new[] { new Diagnosis("K07.3", "Bất thường vị trí răng", false), new Diagnosis("K07.2", "Bất thường khớp cắn hai hàm", false) },
                new FilmSpec("CEPHALOMETRIC", new[] { "Cephalometric" }, "Sọ nghiêng", "Phân tích xương hàm trước chỉnh nha", "Góc ANB 5 độ, răng cửa trên nghiêng ra trước; phù hợp chỉnh nha có nhổ răng."),
                Array.Empty<Drug>(),
                new[]
                {
                    new StageSpec("Gắn mắc cài 2 hàm", new[] { "mắc cài kim loại", "Niềng răng" }, 8000000m, "Đã gắn mắc cài, dây NiTi 0.014."),
                    new StageSpec("Siết dây lần 1", new[] { "mắc cài kim loại", "Niềng răng" }, 2000000m, "Thay dây 0.016, răng dịch chuyển tốt."),
                    new StageSpec("Siết dây lần 2", new[] { "mắc cài kim loại", "Niềng răng" }, 2000000m, "Thay dây 0.018, đóng khoảng nhổ răng."),
                    new StageSpec("Siết dây lần 3", new[] { "mắc cài kim loại", "Niềng răng" }, 2000000m, "Đóng khoảng còn 2 mm."),
                    new StageSpec("Siết dây lần 4", new[] { "mắc cài kim loại", "Niềng răng" }, 2000000m),
                    new StageSpec("Tháo mắc cài, gắn hàm duy trì", new[] { "mắc cài kim loại", "Niềng răng" }, 2000000m),
                }),
            ["ChildBraces"] = new("Chỉnh nha trẻ em khí cụ tháo lắp", "Nong hàm và sắp đều răng cửa cho trẻ, kiểm tra mỗi tháng.",
                "Răng cửa mọc lệch, chen chúc",
                "Bộ răng hỗn hợp, răng cửa dưới chen chúc 3 mm, hàm trên hẹp. Chỉ định khí cụ nong hàm tháo lắp.",
                new[] { new Diagnosis("K07.3", "Bất thường vị trí răng", false) },
                new FilmSpec("PANORAMIC", new[] { "Panorama" }, "Hai hàm", "Kiểm tra mầm răng vĩnh viễn", "Đủ mầm răng vĩnh viễn, răng nanh trên đang mọc đúng hướng."),
                Array.Empty<Drug>(),
                new[]
                {
                    new StageSpec("Lấy dấu, gắn khí cụ nong hàm", new[] { "Niềng răng trẻ em", "Niềng răng" }, 6000000m, "Bé đeo khí cụ tốt, hướng dẫn vặn ốc nong 2 lần/tuần."),
                    new StageSpec("Kiểm tra, điều chỉnh khí cụ lần 1", new[] { "Niềng răng trẻ em", "Niềng răng" }, 2000000m, "Hàm trên nong được 2 mm."),
                    new StageSpec("Kiểm tra, điều chỉnh khí cụ lần 2", new[] { "Niềng răng trẻ em", "Niềng răng" }, 2000000m),
                    new StageSpec("Kiểm tra, điều chỉnh khí cụ lần 3", new[] { "Niềng răng trẻ em", "Niềng răng" }, 2000000m),
                }),
            ["Aligner"] = new("Niềng răng khay trong suốt", "Chỉnh nha bằng 30 khay trong suốt, giao khay theo từng đợt.",
                "Răng thưa, lệch nhẹ, muốn niềng răng không mắc cài",
                "Răng cửa trên thưa 2 mm, răng 22 xoay nhẹ. Phù hợp chỉnh nha khay trong, dự kiến 30 khay.",
                new[] { new Diagnosis("K07.3", "Bất thường vị trí răng", false) },
                new FilmSpec("ORTHODONTIC_3D", new[] { "Chỉnh nha 3D" }, "Hai hàm", "Dựng mô phỏng 3D lên kế hoạch khay", "Chân răng song song, xương ổ đủ dày để dịch chuyển răng cửa."),
                Array.Empty<Drug>(),
                new[]
                {
                    new StageSpec("Scan hàm, gắn attachment, giao khay 1-10", new[] { "khay trong", "Niềng răng" }, 20000000m, "Đã gắn 8 attachment, khay khít."),
                    new StageSpec("Kiểm tra, giao khay 11-20", new[] { "khay trong", "Niềng răng" }, 12500000m),
                    new StageSpec("Kiểm tra, giao khay 21-30, tinh chỉnh", new[] { "khay trong", "Niềng răng" }, 12500000m),
                }),
            ["Perio"] = new("Điều trị viêm nha chu 2 hàm", "Làm sạch cao răng dưới lợi từng hàm, kiểm tra lại sau 1 tháng.",
                "Lợi sưng, chảy máu, răng hàm lung lay nhẹ",
                "Túi nha chu sâu 4-5 mm vùng răng hàm hai bên, tiêu xương ngang nhẹ. Chỉ định điều trị nha chu không phẫu thuật theo từng hàm.",
                new[] { new Diagnosis("K05.3", "Viêm nha chu mạn tính", false), new Diagnosis("K03.6", "Cao răng", false) },
                new FilmSpec("PANORAMIC", new[] { "Panorama" }, "Hai hàm", "Đánh giá mức tiêu xương ổ răng", "Tiêu xương ngang mức độ nhẹ vùng răng hàm hai hàm, chưa thấy tổn thương chóp."),
                new[] { new Drug("Nước súc miệng Chlorhexidine 0,12%", "15 ml", "2 lần/ngày sau đánh răng", "14 ngày", 1, "Súc 30 giây rồi nhổ, không nuốt") },
                new[]
                {
                    new StageSpec("Làm sạch dưới lợi hàm trên", new[] { "viêm nha chu" }, 750000m, "Hết chảy máu khi thăm khám hàm trên."),
                    new StageSpec("Làm sạch dưới lợi hàm dưới", new[] { "viêm nha chu" }, 750000m, "Túi lợi giảm còn 3 mm."),
                    new StageSpec("Kiểm tra, đánh bóng 2 hàm", new[] { "Lấy cao răng" }),
                }),
            ["Fillings"] = new("Trám răng sâu 3 răng", "Trám composite lần lượt các răng 16, 26, 36.",
                "Ê buốt khi ăn ngọt ở cả hai bên hàm",
                "Sâu ngà mặt nhai răng 16, 26, 36, chưa vào tủy. Chỉ định trám composite từng răng.",
                new[] { new Diagnosis("K02.1", "Sâu ngà răng") },
                new FilmSpec("PANORAMIC", new[] { "Panorama" }, "Hai hàm", "Đánh giá độ sâu các lỗ sâu", "Lỗ sâu răng 16, 26, 36 lan tới ngà, chưa thấy tổn thương vùng chóp."),
                Array.Empty<Drug>(),
                new[]
                {
                    new StageSpec("Trám răng 16", new[] { "Trám răng", "Hàn răng" }, null, "Đã trám composite, chỉnh khớp cắn."),
                    new StageSpec("Trám răng 26", new[] { "Trám răng", "Hàn răng" }, null, "Đã trám composite, chỉnh khớp cắn."),
                    new StageSpec("Trám răng 36", new[] { "Trám răng", "Hàn răng" }),
                }, "16, 26, 36"),
            ["Wisdom"] = new("Nhổ 2 răng khôn hàm dưới", "Nhổ lần lượt răng 38 rồi răng 48, cách nhau 2-3 tuần.",
                "Răng khôn hàm dưới hai bên mọc lệch, sưng đau khi nhai",
                "Răng 38, 48 mọc lệch gần 45 độ, lợi trùm viêm. Chỉ định nhổ từng bên dưới gây tê.",
                new[] { new Diagnosis("K01.1", "Răng mọc ngầm, mọc lệch") },
                new FilmSpec("PANORAMIC", new[] { "Panorama" }, "Hai hàm", "Đánh giá vị trí răng khôn và ống thần kinh", "Răng 38, 48 mọc lệch gần, chân răng cách ống thần kinh răng dưới khoảng 2 mm."),
                new[] { new Drug("Amoxicillin 500mg", "1 viên", "3 lần/ngày sau ăn", "5 ngày", 15, "Uống đủ liều, không tự ngưng"), new Drug("Paracetamol 500mg", "1 viên", "Khi đau, cách nhau ít nhất 6 giờ", "3 ngày", 8) },
                new[]
                {
                    new StageSpec("Nhổ răng khôn 38", new[] { "Nhổ răng khôn" }, null, "Nhổ trọn răng, khâu 2 mũi."),
                    new StageSpec("Nhổ răng khôn 48", new[] { "Nhổ răng khôn" }),
                }, "38, 48"),
            ["Bridge"] = new("Làm cầu răng sứ {t}", "Mài 2 răng trụ, làm cầu sứ 3 đơn vị thay răng 25 đã mất.",
                "Mất răng 25, muốn làm răng cố định",
                "Mất răng 25, răng 24 và 26 chắc, không sâu. Chỉ định cầu răng sứ 3 đơn vị 24-26.",
                new[] { new Diagnosis("K08.1", "Mất răng do nhổ hoặc bệnh nha chu") },
                null,
                Array.Empty<Drug>(),
                new[]
                {
                    new StageSpec("Mài cùi, lấy dấu, gắn cầu tạm", new[] { "Cầu răng sứ" }, 3000000m, "Đã mài 24, 26 và gắn cầu tạm."),
                    new StageSpec("Thử và gắn cầu sứ 3 đơn vị", new[] { "Cầu răng sứ" }, 4500000m, "Cầu sát khít, khớp cắn ổn."),
                    new StageSpec("Kiểm tra cầu sứ sau 1 tháng", new[] { "Cầu răng sứ" }, 0m),
                }, "24-26"),
            ["Denture"] = new("Làm hàm tháo lắp bán phần hàm dưới", "Lấy dấu, thử hàm rồi giao hàm tháo lắp thay các răng hàm dưới đã mất.",
                "Mất nhiều răng hàm dưới, ăn nhai khó",
                "Mất răng 35, 36, 45, 46, 47; sống hàm tiêu vừa. Chỉ định hàm tháo lắp bán phần nhựa dẻo.",
                new[] { new Diagnosis("K08.1", "Mất răng do nhổ hoặc bệnh nha chu", false) },
                new FilmSpec("PANORAMIC", new[] { "Panorama" }, "Hai hàm", "Đánh giá sống hàm và răng còn lại", "Các răng còn lại không có tổn thương chóp, sống hàm dưới tiêu mức độ vừa."),
                Array.Empty<Drug>(),
                new[]
                {
                    new StageSpec("Lấy dấu hàm, ghi khớp cắn", new[] { "Hàm răng tháo lắp" }, 1000000m, "Lấy dấu alginate 2 hàm."),
                    new StageSpec("Thử sáp, so màu răng", new[] { "Hàm răng tháo lắp" }, 1000000m),
                    new StageSpec("Giao hàm, chỉnh khớp cắn", new[] { "Hàm răng tháo lắp" }, 1000000m),
                }),
            ["Veneer"] = new("Dán sứ Veneer 4 răng cửa trên", "Mài tối thiểu và dán mặt sứ cho răng 12, 11, 21, 22.",
                "Răng cửa trên ố màu, mẻ cạnh, muốn làm đẹp",
                "Răng 12, 11, 21, 22 nhiễm màu, mẻ cạnh cắn nhẹ; men răng tốt. Phù hợp dán sứ Veneer.",
                new[] { new Diagnosis("K03.7", "Thay đổi màu mô cứng của răng", false) },
                null,
                Array.Empty<Drug>(),
                new[]
                {
                    new StageSpec("Mài răng, lấy dấu, làm mặt dán tạm", new[] { "Veneer" }, 11000000m, "Mài 0,5 mm, gắn veneer tạm."),
                    new StageSpec("Thử và gắn 4 mặt dán sứ", new[] { "Veneer" }, 11000000m),
                }, "12, 11, 21, 22"),
            ["Whitening"] = new("Tẩy trắng răng tại phòng khám", "2 lần tẩy trắng tại phòng khám, cách nhau 1 tuần.",
                "Răng ố vàng, muốn làm trắng răng",
                "Răng nhiễm màu ngoại sinh do cà phê, men răng tốt, không ê buốt. Chỉ định tẩy trắng 2 lần.",
                new[] { new Diagnosis("K03.7", "Thay đổi màu mô cứng của răng", false) },
                null,
                Array.Empty<Drug>(),
                new[]
                {
                    new StageSpec("Lấy cao răng, tẩy trắng lần 1", new[] { "Tẩy trắng" }, 1500000m, "Răng sáng lên 4 tông."),
                    new StageSpec("Tẩy trắng lần 2", new[] { "Tẩy trắng" }, 1000000m),
                }),
            ["Crowns"] = new("Bọc sứ Emax răng {t}", "Mài cùi và bọc 2 mão sứ Emax cho răng cửa bị vỡ.",
                "Răng cửa {t} mẻ góc do va chạm, muốn phục hình thẩm mỹ",
                "Răng {t} vỡ góc cắt, tủy còn sống, không đau. Chỉ định bọc mão sứ Emax.",
                new[] { new Diagnosis("S02.5", "Gãy răng") },
                new FilmSpec("ENDODONTIC", new[] { "ống tủy", "quanh chóp" }, "Răng {t}", "Kiểm tra chân răng trước khi bọc sứ", "Chân răng {t} nguyên vẹn, không thấy đường gãy dưới lợi."),
                Array.Empty<Drug>(),
                new[]
                {
                    new StageSpec("Mài cùi, lấy dấu, gắn răng tạm", new[] { "Răng sứ Emax", "Bọc răng sứ" }, 4000000m, "Đã mài cùi, gắn răng tạm."),
                    new StageSpec("Thử và gắn 2 mão sứ Emax", new[] { "Răng sứ Emax", "Bọc răng sứ" }, 7000000m),
                }, "11, 21"),
        };

        // A session finished today: how it was paid at the desk
        private enum TodayPay { Unpaid, Cash, QrPending }

        private sealed record TodaySession(string Time, TodayPay Pay);

        // The next session, booked: Status PENDING or CONFIRMED; By "staff", "self" (the patient's account) or "holder" (the
        // account managing this dependent)
        private sealed record NextVisit(int Day, string Time, string Status, string By = "staff");

        // Patient (roster index), plan, tooth (null = the plan's), doctor (index of the kept doctors), day of the first exam,
        // days of the sessions done (stage 1, 2, ...), what is still owed on the last session done
        private sealed record Course(
            int Patient, string Plan, string? Tooth, int Doctor, int Start, int[] Done, decimal Owe = 0m,
            TodaySession? Today = null, NextVisit? Next = null, bool Picture = false);

        private const string Confirmed = "CONFIRMED";
        private const string Pending = "PENDING";

        private static readonly Course[] Courses =
        {
            // Patient 0 is the test patient account: his plan is finished and nothing is booked, so he can book for himself;
            // his son (11) is in a plan with no session booked yet, his wife (29) has nothing booked
            new(0, "RootCanal", "36", 0, -21, new[] { -14, -7, -3 }, Picture: true),
            new(1, "Veneer", null, 1, -30, new[] { -23 }, Next: new(1, "08:00", Confirmed)),
            new(2, "Braces", null, 0, -150, new[] { -143, -113, -83, -53 }, Next: new(1, "10:00", Pending, "self"), Picture: true),
            new(3, "Perio", null, 4, -20, new[] { -13 }, Today: new("08:00", TodayPay.Unpaid)),
            new(4, "Implant", "46", 4, -100, new[] { -90, -30 }, Next: new(1, "13:30", Confirmed), Picture: true),
            new(5, "Aligner", null, 1, -60, new[] { -50 }, Next: new(1, "14:30", Confirmed)),
            new(6, "Crowns", null, 3, -25, new[] { -18 }, Owe: 2000000m, Next: new(1, "15:30", Confirmed)),
            new(7, "Denture", null, 2, -35, new[] { -28 }),
            new(8, "Fillings", null, 0, -40, new[] { -33 }, Next: new(1, "16:30", Confirmed)),
            new(9, "Whitening", null, 2, -9, new[] { -2 }, Next: new(1, "17:30", Confirmed)),
            new(10, "Implant", "36", 4, -120, new[] { -110 }, Today: new("08:30", TodayPay.Unpaid)),
            new(11, "ChildBraces", null, 1, -90, new[] { -83, -53 }, Picture: true),
            new(12, "Bridge", null, 1, -45, new[] { -38 }, Today: new("08:00", TodayPay.Cash)),
            new(13, "RootCanal", "26", 2, -10, new[] { -3 }, Next: new(3, "10:00", Pending, "self")),
            new(14, "Wisdom", null, 4, -20, new[] { -13 }, Next: new(0, "16:00", Confirmed), Picture: true),
            new(15, "Fillings", null, 2, -18, new[] { -11 }, Today: new("08:00", TodayPay.QrPending)),
            new(16, "Perio", null, 3, -8, new[] { -1 }, Next: new(4, "09:00", Confirmed)),
            new(17, "RootCanal", "47", 0, -50, new[] { -43, -36 }, Owe: 700000m, Next: new(5, "14:00", Confirmed)),
            new(18, "Denture", null, 2, -16, new[] { -1 }, Next: new(1, "09:00", Pending, "holder")),
            new(19, "Fillings", null, 1, -22, new[] { -15 }, Next: new(6, "10:30", Confirmed)),
        };

        // Past activity for the dashboards and reports: about 150 former patients (simple full profiles, no account) seen every
        // working day since 1 January of last year, so revenue by day / week / month / year has figures to compare with the
        // period before. Also debts of different ages, refund requests in every state and follow-ups due this week.
        private const int HistoryPatientCount = 150;

        private static readonly string[] FamilyNames = { "Nguyễn", "Trần", "Lê", "Phạm", "Hoàng", "Vũ", "Đặng", "Bùi", "Đỗ", "Hồ", "Ngô", "Dương", "Lý", "Phan", "Võ", "Trịnh", "Đinh", "Mai", "Tạ", "Cao" };
        private static readonly string[] MaleNames = { "Văn Hải", "Minh Tuấn", "Quang Dũng", "Đức Anh", "Hoàng Long", "Văn Toàn", "Thành Công", "Quốc Việt", "Mạnh Hùng", "Trung Kiên", "Hữu Phước", "Gia Bảo", "Đình Khang", "Công Thành", "Văn Lâm" };
        private static readonly string[] FemaleNames = { "Thị Lan", "Thu Trang", "Ngọc Ánh", "Thị Hằng", "Minh Thư", "Thanh Hương", "Bảo Anh", "Thị Nga", "Khánh Linh", "Hồng Nhung", "Phương Thảo", "Thị Yến", "Mỹ Linh", "Thùy Dung", "Hà My" };
        private static readonly string[] Streets = { "Trần Duy Hưng, Cầu Giấy", "Nguyễn Trãi, Thanh Xuân", "Láng Hạ, Đống Đa", "Kim Mã, Ba Đình", "Minh Khai, Hai Bà Trưng", "Lạc Long Quân, Tây Hồ", "Hoàng Quốc Việt, Cầu Giấy", "Giải Phóng, Hoàng Mai", "Nguyễn Văn Cừ, Long Biên", "Quang Trung, Hà Đông" };
        private static readonly string[] BloodTypes = { "O+", "A+", "B+", "AB+", "O-", "A-" };
        private static readonly string[][] HistoryBackgrounds =
        {
            Array.Empty<string>(), new[] { "H:Ê buốt răng" }, new[] { "H:Chảy máu chân răng" }, new[] { "C:Tăng huyết áp", "M:Amlodipin 5mg|Uống mỗi sáng" },
            new[] { "A:Penicillin" }, new[] { "H:Từng nhổ răng" }, new[] { "C:Tiểu đường", "M:Metformin 500mg|2 lần/ngày" }, new[] { "H:Nghiến răng khi ngủ" }
        };

        // What a past visit was for: complaint, findings, diagnosis, the treatment done that day (none = exam only)
        private sealed record PastCase(string Complaint, string Notes, string Code, string Diagnosis, bool OnTooth, string[]? Treatment, int Weight);

        private static readonly PastCase[] PastCases =
        {
            new("Khám răng định kỳ", "Răng miệng ổn định, vôi răng ít. Hướng dẫn chải răng đúng cách.", "K03.6", "Cặn bám trên răng", false, null, 18),
            new("Lấy cao răng định kỳ", "Vôi răng nhiều mặt trong răng cửa dưới, lợi viêm nhẹ. Đã lấy cao răng và đánh bóng.", "K05.1", "Viêm lợi mạn tính", false, new[] { "Lấy cao răng" }, 22),
            new("Ê buốt khi ăn đồ lạnh", "Sâu ngà mặt nhai, chưa vào tủy. Đã nạo ngà và trám composite.", "K02.1", "Sâu ngà răng", true, new[] { "Trám răng" }, 20),
            new("Đau nhức răng về đêm", "Viêm tủy không hồi phục. Đã mở tủy, lấy tủy, đặt thuốc.", "K04.0", "Viêm tủy răng", true, new[] { "Điều trị tủy" }, 9),
            new("Răng lung lay, đau khi nhai", "Răng sâu vỡ lớn không giữ được. Đã nhổ răng, cầm máu tốt.", "K08.1", "Mất răng do sâu răng", true, new[] { "Nhổ răng thường" }, 8),
            new("Muốn làm trắng răng", "Răng nhiễm màu nhẹ do cà phê. Đã tẩy trắng tại ghế 1 lần.", "K03.7", "Răng đổi màu sau mọc", false, new[] { "Tẩy trắng" }, 5),
            new("Răng cửa mẻ, mất thẩm mỹ", "Răng đã điều trị tủy, mẻ góc. Đã mài và gắn mão sứ.", "K03.8", "Bệnh mô cứng của răng", true, new[] { "Katana", "Bọc răng sứ" }, 6),
            new("Răng khôn mọc lệch đau", "Răng khôn hàm dưới mọc lệch 45 độ, viêm quanh thân răng. Đã tiểu phẫu nhổ.", "K01.1", "Răng ngầm", true, new[] { "Nhổ răng khôn" }, 6),
            new("Mất răng hàm lâu năm", "Mất răng hàm dưới, xương đủ. Đã cấy trụ Implant.", "K08.1", "Mất răng do sâu răng", true, new[] { "Implant" }, 1),
            new("Chảy máu chân răng", "Viêm nha chu giai đoạn đầu, túi lợi 4 mm. Đã làm sạch dưới lợi.", "K05.3", "Viêm nha chu mạn tính", false, new[] { "Điều trị viêm nha chu" }, 5),
        };

        private sealed partial class Builder
        {
            private readonly Random _random = new(2025);
            private readonly List<(Patient Patient, int Day)> _formerPatients = new();
            private readonly List<(Appointment Visit, Invoice Invoice)> _pastVisits = new();
            private int _caseWeightTotal;

            public int HistoryVisitCount { get; private set; }

            public async Task BuildHistoryAsync()
            {
                var first = new DateOnly(_today.Year - 1, 1, 1);
                var firstDay = first.DayNumber - _today.DayNumber;
                _caseWeightTotal = PastCases.Sum(c => c.Weight);

                // Former patients register through the period, a few more each month as the clinic grows
                for (var k = 0; k < HistoryPatientCount; k++)
                {
                    var day = firstDay + (int)((-firstDay - 2) * Math.Pow(k / (double)HistoryPatientCount, 0.8));
                    _formerPatients.Add((await NewPatientAsync(FormerPerson(k), day, null, null), day));
                }

                for (var day = firstDay; day <= -1; day++)
                {
                    var date = _today.AddDays(day);
                    if (date.DayOfWeek == DayOfWeek.Sunday)
                    {
                        continue;
                    }

                    // More visits as time goes by (about +60% over the period), Saturdays busier
                    var progress = (day - firstDay) / (double)-firstDay;
                    var count = 3 + (int)Math.Round(progress * 3) + (date.DayOfWeek == DayOfWeek.Saturday ? 2 : 0) + _random.Next(0, 3);
                    var times = VisitTimes.OrderBy(_ => _random.Next()).Take(count).OrderBy(t => t).ToList();
                    foreach (var time in times)
                    {
                        var patient = PickFormer(day);
                        var roll = _random.Next(100);
                        if (roll < 4)
                        {
                            PastMissed(patient, day, time, AppointmentConstants.NoShowStatus);
                        }
                        else if (roll < 9)
                        {
                            PastMissed(patient, day, time, AppointmentConstants.CancelledStatus);
                        }
                        else
                        {
                            PastVisit(patient, day, time);
                        }
                    }
                }

                BuildDebts();
                BuildMoreRefunds();
                BuildFollowUps();
            }

            private Person FormerPerson(int k)
            {
                var female = k % 2 == 1;
                var family = FamilyNames[k % FamilyNames.Length];
                var given = female ? FemaleNames[k / 2 % FemaleNames.Length] : MaleNames[k / 2 % MaleNames.Length];
                var name = $"{family} {given}";
                var year = 1950 + k * 7 % 60;
                var phone = "097" + (2100000 + k).ToString("D7");
                var contact = $"{FamilyNames[(k + 3) % FamilyNames.Length]} {(female ? MaleNames : FemaleNames)[k % 15]}";
                return new Person(name, female ? "Female" : "Male", $"{year}-{1 + k % 12:D2}-{1 + k % 28:D2}", phone,
                    k % 3 == 0 ? null : $"bn{k + 31:D3}@example.com", $"{10 + k % 190} {Streets[k % Streets.Length]}, Hà Nội",
                    BloodTypes[k % BloodTypes.Length], k % 4 == 0 ? null : $"DN40101{200000 + k:D6}",
                    contact + (female ? " (chồng)" : " (vợ)"), "098" + (3100000 + k).ToString("D7"), null, HistoryBackgrounds[k % HistoryBackgrounds.Length]);
            }

            private Patient PickFormer(int day)
            {
                var registered = _formerPatients.Count(p => p.Day <= day);
                return _formerPatients[_random.Next(Math.Max(1, registered))].Patient;
            }

            private void PastVisit(Patient patient, int day, string time)
            {
                var pick = _random.Next(_caseWeightTotal);
                var past = PastCases.First(c => (pick -= c.Weight) < 0);
                var lines = new List<Line> { Of(_exam) };
                if (past.Treatment != null)
                {
                    lines.Add(Proc(past.Treatment));
                }
                var surgery = lines.Any(l => l.Service.RequiredRoomType == RoomTypeConstants.MinorSurgery);
                var doctor = surgery ? Doc(DoctorCount - 1) : Doc(_random.Next(DoctorCount - 1));
                var tooth = past.OnTooth ? new[] { "16", "26", "36", "46", "11", "21", "38", "48", "17", "47" }[_random.Next(10)] : null;
                var visit = Finished(patient, doctor, day, time, lines.ToArray(), past.Complaint, past.Notes,
                    new[] { (past.Code, past.Diagnosis, tooth) }, surgery ? QueueConstants.MinorSurgeryType : null);
                _pastVisits.Add((visit, Bill(visit, paid: true)));
                HistoryVisitCount++;
            }

            private void PastMissed(Patient patient, int day, string time, string status)
            {
                var doctor = Doc(_random.Next(DoctorCount - 1));
                var visit = NewAppointment(patient, doctor, day, DutyTime(doctor, time), new[] { Of(_exam) }, status, "Khám răng định kỳ", Desk.UserId);
                if (status == AppointmentConstants.CancelledStatus)
                {
                    visit.CancellationReason = new[] { "Bận việc đột xuất", "Đã khỏi đau", "Đổi sang ngày khác", "Đi công tác" }[_random.Next(4)];
                    visit.CancelledAt = At(day - 1, "18:00");
                    visit.CancelledByUserId = Desk.UserId;
                }
                visit.UpdatedAt = At(day, "21:00");
                HistoryVisitCount++;
            }

            // Treatments paid only in part: the rest is a debt, from a few days to several months old
            private void BuildDebts()
            {
                foreach (var age in new[] { 2, 6, 11, 19, 33, 47, 68, 95, 130, 180 })
                {
                    var (visit, invoice) = _pastVisits.Where(v => v.Visit.AppointmentDate <= _today.AddDays(-age) && v.Invoice.Items.Count > 1 && v.Invoice.FinalAmount >= 400000m)
                        .OrderByDescending(v => v.Visit.AppointmentDate).FirstOrDefault(v => v.Invoice.RefundAdjustmentRequests.Count == 0 && v.Invoice.Payments.Count == 1);
                    if (visit == null)
                    {
                        continue;
                    }
                    var payment = invoice.Payments.Single();
                    var share = new[] { 0.3m, 0.5m, 0.6m, 0.7m }[age % 4];
                    payment.Amount = Math.Round(invoice.FinalAmount * share / 10000m) * 10000m;
                    invoice.Notes = "Bệnh nhân hẹn trả phần còn lại lần sau";
                    InvoiceMoneyHelper.Recalculate(invoice);
                }
            }

            // Refunds in every state, made by the desk or sent by patients from the portal
            private void BuildMoreRefunds()
            {
                var paid = _pastVisits.Where(v => v.Invoice.PaymentStatus == InvoiceConstants.Paid && v.Invoice.RefundAdjustmentRequests.Count == 0)
                    .OrderByDescending(v => v.Visit.AppointmentDate).Select(v => v.Invoice).ToList();
                var plan = new (int Age, string Status, string Category, string Reason, decimal Share)[]
                {
                    (1, PaymentConstants.RefundRequestStatus.Pending, "Thanh toán trùng giao dịch", "Bệnh nhân chuyển khoản 2 lần cho cùng hóa đơn", 1m),
                    (3, PaymentConstants.RefundRequestStatus.Pending, "Sai chi phí dịch vụ", "Thu theo giá cũ của dịch vụ lấy cao răng", 0.3m),
                    (4, PaymentConstants.RefundRequestStatus.Approved, "Thanh toán thừa", "Thu thừa tiền mặt khi trả lại tiền thối", 0.2m),
                    (6, PaymentConstants.RefundRequestStatus.Approved, "Dịch vụ chưa thực hiện", "Bệnh nhân không làm tẩy trắng như dự kiến", 0.5m),
                    (12, PaymentConstants.RefundRequestStatus.Processed, "Thanh toán thừa", "Chuyển khoản thừa 100.000đ", 0.1m),
                    (25, PaymentConstants.RefundRequestStatus.Processed, "Dịch vụ chưa thực hiện", "Hủy trám răng thứ hai sau khi khám lại", 0.4m),
                    (40, PaymentConstants.RefundRequestStatus.Processed, "Không hài lòng về kết quả điều trị", "Màu trám lệch, đã làm lại và hoàn một phần", 0.3m),
                    (75, PaymentConstants.RefundRequestStatus.Processed, "Thanh toán trùng giao dịch", "Thanh toán QR bị trừ tiền hai lần", 1m),
                    (8, PaymentConstants.RefundRequestStatus.Rejected, "Không hài lòng về kết quả điều trị", "Muốn hoàn tiền lấy cao răng vì vẫn ê buốt", 1m),
                    (20, PaymentConstants.RefundRequestStatus.Rejected, "Khác", "Đổi ý sau khi đã điều trị xong", 0.5m),
                };
                foreach (var item in plan)
                {
                    var invoice = paid.FirstOrDefault(i => i.CreatedAt <= At(-item.Age, "23:59") && i.RefundAdjustmentRequests.Count == 0);
                    if (invoice != null)
                    {
                        AddRefund(invoice, item.Status, item.Category, item.Reason, item.Share, item.Age, Desk.UserId);
                    }
                }

                // Two requests patients sent from the portal about their first exam
                foreach (var patientIndex in new[] { 1, 13 })
                {
                    if (_userIds[patientIndex] is { } userId && _examInvoices.TryGetValue(patientIndex, out var invoice) && invoice.RefundAdjustmentRequests.Count == 0)
                    {
                        AddRefund(invoice, PaymentConstants.RefundRequestStatus.Pending, "Sai chi phí dịch vụ", "Hóa đơn tính phí chụp phim nhưng tôi chưa được chụp", 0.5m, 0, userId);
                    }
                }
            }

            private void AddRefund(Invoice invoice, string status, string category, string reason, decimal share, int age, string requestedBy)
            {
                var netPaid = invoice.Payments.Where(p => p.PaymentStatus == PaymentConstants.Confirmed).Sum(p => p.Amount);
                var amount = Math.Max(10000m, Math.Round(netPaid * share / 10000m) * 10000m);
                if (amount > netPaid)
                {
                    amount = netPaid;
                }
                var at = At(-age, "16:30");
                if (at > _now)
                {
                    at = _now.AddHours(-2);
                }
                var decided = status is PaymentConstants.RefundRequestStatus.Approved or PaymentConstants.RefundRequestStatus.Processed;
                var refund = new RefundAdjustmentRequest
                {
                    Invoice = invoice,
                    Payment = invoice.Payments.FirstOrDefault(p => p.PaymentStatus == PaymentConstants.Confirmed),
                    RequestType = PaymentConstants.RefundRequestType.Refund,
                    Amount = amount,
                    RequestedAmount = amount,
                    WorkDoneAmount = decided ? netPaid - amount : null,
                    Reason = reason,
                    ReasonCategory = category,
                    Status = status,
                    RequestedByUserId = requestedBy,
                    CreatedAt = at,
                    UpdatedAt = at
                };
                if (decided)
                {
                    refund.ApprovedByUserId = _managerUserId;
                    refund.ApprovedAt = at.AddHours(1);
                }
                if (status == PaymentConstants.RefundRequestStatus.Processed)
                {
                    refund.ProcessedByUserId = Desk.UserId;
                    refund.ProcessedAt = at.AddDays(1).AddHours(-7);
                }
                if (status == PaymentConstants.RefundRequestStatus.Rejected)
                {
                    refund.RejectionReason = "Dịch vụ đã thực hiện đúng chỉ định, không thuộc trường hợp hoàn tiền";
                    refund.UpdatedAt = at.AddHours(3);
                }
                invoice.RefundAdjustmentRequests.Add(refund);
                _refunds.Add(refund);
                InvoiceMoneyHelper.Recalculate(invoice);
            }

            // Recent patients the desk should call back: due this week, and a few already overdue
            private void BuildFollowUps()
            {
                var recent = _pastVisits.Where(v => v.Visit.AppointmentDate >= _today.AddDays(-25) && v.Visit.Examination != null)
                    .OrderByDescending(v => v.Visit.AppointmentDate).Select(v => v.Visit.Examination!).Take(9).ToList();
                var offsets = new[] { 1, 2, 3, 4, 5, 6, -2, -4, -7 };
                for (var i = 0; i < recent.Count; i++)
                {
                    var day = offsets[i] > 0 ? OpenDay(offsets[i]) : offsets[i];
                    recent[i].FollowUpDate = _today.AddDays(day);
                    recent[i].FollowUpNotes = new[] { "Tái khám kiểm tra miếng trám", "Tái khám sau nhổ răng", "Kiểm tra lợi sau lấy cao răng" }[i % 3];
                }
            }
        }
    }
}
