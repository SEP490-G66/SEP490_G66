using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;
using OZE.Persistence.Repositories;

namespace OZE.UnitTest.IntegrationTests.AppointmentChangeRequests
{
    // The real request service, repositories and notification service on one DbContext (EF InMemory), as in the API:
    // the receptionists' notification is saved by the same context right after the request
    public class AppointmentChangeRequestNotificationTests : IDisposable
    {
        private const string PatientUserId = "patient-1";
        private const string ReceptionistUserId = "receptionist-1";
        private const string DoctorUserId = "doctor-1";

        private readonly AppIdentityDbContext _dbContext;
        private readonly AppointmentChangeRequestService _service;

        public AppointmentChangeRequestNotificationTests()
        {
            var options = new DbContextOptionsBuilder<AppIdentityDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;
            _dbContext = new AppIdentityDbContext(options);
            var notifications = new NotificationService(new NotificationRepository(_dbContext), NullLogger<NotificationService>.Instance);
            _service = new AppointmentChangeRequestService(
                new AppointmentChangeRequestRepository(_dbContext),
                new PatientRepository(_dbContext),
                Mock.Of<IAppointmentService>(),
                Mock.Of<ITreatmentPlanService>(),
                Mock.Of<IStaffRepository>(),
                notifications);
        }

        private async Task SeedAsync()
        {
            var now = DateTimeOffset.UtcNow;
            _dbContext.Roles.Add(new ApplicationRole { Id = "role-reception", Name = RoleConstants.ReceptionistRole, NormalizedName = RoleConstants.ReceptionistRole.ToUpperInvariant() });
            _dbContext.Users.AddRange(
                new ApplicationUser { Id = PatientUserId, UserName = "patient", CreatedAt = now },
                new ApplicationUser { Id = ReceptionistUserId, UserName = "reception", CreatedAt = now },
                new ApplicationUser { Id = DoctorUserId, UserName = "doctor", CreatedAt = now });
            _dbContext.UserRoles.Add(new IdentityUserRole<string> { UserId = ReceptionistUserId, RoleId = "role-reception" });
            _dbContext.StaffProfiles.AddRange(
                new StaffProfile { Id = 1, UserId = ReceptionistUserId, FullName = "Lễ tân A", IsActive = true, CreatedAt = now },
                new StaffProfile { Id = 2, UserId = DoctorUserId, FullName = "BS. Trần Minh Khoa", IsActive = true, CreatedAt = now });
            _dbContext.Patients.Add(new Patient { Id = 7, UserId = PatientUserId, PatientCode = "BN-7", FullName = "Nguyễn Văn A", CreatedAt = now });
            // A follow-up the clinic arranged: the patient may only ask the desk to change it
            _dbContext.Appointments.Add(new Appointment
            {
                Id = 50,
                PatientId = 7,
                DoctorId = 2,
                AppointmentType = "FOLLOWUP",
                AppointmentDate = new DateOnly(2026, 12, 20),
                TimeSlotStart = new TimeOnly(14, 0),
                Status = AppointmentConstants.ConfirmedStatus,
                CreatedByUserId = ReceptionistUserId,
                ParentAppointmentId = 40,
                CreatedAt = now
            });
            await _dbContext.SaveChangesAsync();
            _dbContext.ChangeTracker.Clear();
        }

#if !REPORT_TESTS
        [Fact]
        public async Task CreateAsync_ShouldNotifyTheReceptionists()
        {
            await SeedAsync();

            var result = await _service.CreateAsync(PatientUserId, new CreateAppointmentChangeRequest
            {
                AppointmentId = 50,
                Type = AppointmentChangeRequestConstants.Type.Reschedule,
                Reason = "Bận việc"
            });

            _dbContext.ChangeTracker.Clear();
            var notification = await _dbContext.Notifications.AsNoTracking().SingleAsync();
            notification.UserId.Should().Be(ReceptionistUserId);
            notification.Title.Should().Be(NotificationConstants.Text.ChangeRequestedTitle);
            notification.ReferenceType.Should().Be(NotificationConstants.Reference.AppointmentChangeRequest);
            notification.ReferenceId.Should().Be(result.Id.ToString());
            notification.Message.Should().NotContain("Nguyễn Văn A").And.Contain("Bận việc");
            result.DoctorName.Should().Be("BS. Trần Minh Khoa");
            (await _dbContext.AppointmentChangeRequests.AsNoTracking().SingleAsync()).Status.Should().Be(AppointmentChangeRequestConstants.Status.Pending);
        }
#endif

        public void Dispose()
        {
            _dbContext.Dispose();
        }
    }
}
