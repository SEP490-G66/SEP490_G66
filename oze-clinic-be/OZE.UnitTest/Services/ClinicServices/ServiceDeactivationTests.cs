using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.ClinicServices
{
    // SCIT17 / SCIT12: turning a service off while booked appointments use it, and the audit trail of service changes
    [Trait("Tab", "OZ-SVC-07")]
    public class ServiceDeactivationTests : ClinicServiceTestBase
    {
        private readonly Mock<IAuditLogService> _audit = new();
        private readonly Mock<INotificationService> _notifications = new();
        private readonly ClinicServiceService _sut;

        public ServiceDeactivationTests()
        {
            _sut = new ClinicServiceService(_serviceRepositoryMock.Object, _mapper, _loggerMock.Object, _cache, _audit.Object, _notifications.Object);
        }

        private Service GivenService(bool isActive = true)
        {
            var service = new Service { Id = 5, ServiceCode = "DV005", ServiceName = "Tay trang", IsActive = isActive };
            _serviceRepositoryMock.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(service);
            _serviceRepositoryMock.Setup(r => r.GetByIdAsync(5, true, It.IsAny<CancellationToken>())).ReturnsAsync(service);
            return service;
        }

        private void GivenUpcoming(params ServiceUpcomingAppointment[] appointments)
        {
            _serviceRepositoryMock
                .Setup(r => r.GetUpcomingAppointmentsAsync(5, It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(appointments.ToList());
        }

        [Fact]
        public async Task Deactivate_WithUpcomingAppointments_TurnsOffAndNotifiesDeskOnceAndEachPatient()
        {
            var service = GivenService();
            GivenUpcoming(
                new ServiceUpcomingAppointment(11, 101, new DateOnly(2026, 12, 13), new TimeOnly(8, 30)),
                new ServiceUpcomingAppointment(12, 102, new DateOnly(2026, 12, 14), null));

            var result = await _sut.ToggleServiceStatusAsync(5, false);

            result.Success.Should().BeTrue();
            service.IsActive.Should().BeFalse();
            _notifications.Verify(n => n.NotifyRolesAsync(
                It.Is<IReadOnlyCollection<string>>(roles => roles.Single() == RoleConstants.ReceptionistRole),
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.ServiceDeactivatedForDeskTitle && c.Message.Contains("Tay trang") && c.Message.Contains(" 2 ")),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            _notifications.Verify(n => n.NotifyPatientAsync(101,
                It.Is<NotificationContent>(c => c.ReferenceId == "11" && c.Message.Contains("lúc 08:30 ngày 13/12/2026")), It.IsAny<CancellationToken>()), Times.Once);
            _notifications.Verify(n => n.NotifyPatientAsync(102,
                It.Is<NotificationContent>(c => c.ReferenceId == "12" && c.Message.StartsWith("Lịch hẹn ngày 14/12/2026")), It.IsAny<CancellationToken>()), Times.Once);
            _audit.Verify(a => a.LogAsync(AuditConstants.ServiceDeactivated, AuditConstants.ServiceEntity, "5",
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()), Times.Once);
        }

        [Fact]
        public async Task Deactivate_WithoutUpcomingAppointments_SendsNoNotification()
        {
            GivenService();
            GivenUpcoming();

            var result = await _sut.ToggleServiceStatusAsync(5, false);

            result.Success.Should().BeTrue();
            _notifications.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Activate_IsAuditedAndSendsNoNotification()
        {
            GivenService(isActive: false);

            var result = await _sut.ToggleServiceStatusAsync(5, true);

            result.Success.Should().BeTrue();
            _audit.Verify(a => a.LogAsync(AuditConstants.ServiceActivated, AuditConstants.ServiceEntity, "5",
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()), Times.Once);
            _notifications.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task GetDeactivationImpact_ReturnsTheUpcomingCount()
        {
            GivenService();
            GivenUpcoming(new ServiceUpcomingAppointment(11, 101, new DateOnly(2026, 12, 13), null));

            var result = await _sut.GetDeactivationImpactAsync(5);

            result.Success.Should().BeTrue();
            result.Data!.UpcomingAppointmentCount.Should().Be(1);
        }

        [Fact]
        public async Task GetDeactivationImpact_UnknownService_Fails()
        {
            var result = await _sut.GetDeactivationImpactAsync(99);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ServiceMessage.ServiceNotFound);
        }

    }
}
