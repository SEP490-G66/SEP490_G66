using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Helpers;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.UnitTest.Services.Appointments
{
    // End of day (Clinic.EndOfDayTime): the visits still open are closed and the patient is told
    [Trait("Tab", "OZ-APPT-16")]
    public class EndOfDayCloseTests : AppointmentActionTestBase
    {
        private readonly Mock<ICashierRepository> _cashierRepo = new();
        private readonly Mock<IQueueService> _queue = new();
        private readonly AppointmentService _closer;

        public EndOfDayCloseTests()
        {
            _closer = new AppointmentService(_appointmentRepoMock.Object, _registrationRepoMock.Object, _serviceRepoMock.Object,
                _smsSenderMock.Object, _emailSenderMock.Object, _auditLogMock.Object, _loggerMock.Object, _userManagerMock.Object,
                queueService: _queue.Object, notifications: _notificationsMock.Object, cashierRepository: _cashierRepo.Object);
        }

        private static Invoice ExamInvoice(decimal paid) => new()
        {
            AppointmentId = Id,
            Notes = CashierConstants.ExamFeeInvoiceNote,
            PaymentStatus = paid > 0 ? InvoiceConstants.Paid : InvoiceConstants.Unpaid,
            Items = new List<InvoiceItem> { new() { Amount = 150000m } },
            Payments = paid > 0 ? new List<Payment> { new() { Amount = paid, PaymentStatus = PaymentConstants.Confirmed } } : new List<Payment>()
        };

        // UTCID01 (N): a booking never confirmed is cancelled
        [Fact]
        public async Task Close_ShouldCancel_WhenStillPending()
        {
            var appointment = Existing(AppointmentConstants.PendingStatus, Today);

            (await _closer.CloseAtEndOfDayAsync(Id)).Should().BeTrue();

            appointment.Status.Should().Be(AppointmentConstants.CancelledStatus);
            appointment.CancellationReason.Should().Be(AppointmentConstants.EndOfDayPendingReason);
        }

        // UTCID02 (N): confirmed and never came: no-show, and the patient is told
        [Fact]
        public async Task Close_ShouldMarkNoShow_WhenConfirmedAndNeverCame()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today);

            (await _closer.CloseAtEndOfDayAsync(Id)).Should().BeTrue();

            appointment.Status.Should().Be(AppointmentConstants.NoShowStatus);
            appointment.CancellationReason.Should().BeNull();
            _notificationsMock.Verify(n => n.NotifyPatientAsync(_patient.Id,
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.EndOfDayNoShowTitle), It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID03 (N): came to the desk but did not pay: cancelled with the unpaid invoice
        [Fact]
        public async Task Close_ShouldCancelVisitAndInvoice_WhenCameButDidNotPay()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today);
            appointment.CheckInAt = ClinicClock.UtcNow;
            var invoice = ExamInvoice(0m);
            _cashierRepo.Setup(r => r.GetTrackedVisitInvoiceAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync(invoice);

            (await _closer.CloseAtEndOfDayAsync(Id)).Should().BeTrue();

            appointment.Status.Should().Be(AppointmentConstants.CancelledStatus);
            appointment.CancellationReason.Should().Be(AppointmentConstants.EndOfDayUnpaidReason);
            invoice.PaymentStatus.Should().Be(InvoiceConstants.Cancelled);
        }

        // UTCID04 (N): paid and waiting but never seen: cancelled, out of the queue, the desk is told to refund
        [Fact]
        public async Task Close_ShouldCancelAndAskForRefund_WhenPaidButNotSeen()
        {
            var appointment = Existing(AppointmentConstants.CheckedInStatus, Today);
            var invoice = ExamInvoice(150000m);
            _cashierRepo.Setup(r => r.GetTrackedVisitInvoiceAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync(invoice);

            (await _closer.CloseAtEndOfDayAsync(Id)).Should().BeTrue();

            appointment.Status.Should().Be(AppointmentConstants.CancelledStatus);
            appointment.CancellationReason.Should().Be(AppointmentConstants.EndOfDayNotSeenReason);
            invoice.PaymentStatus.Should().Be(InvoiceConstants.Paid);
            // Never served: the queue entry is NO_SHOW
            _queue.Verify(q => q.UpdateStatusAsync(Id, QueueConstants.ExaminationType, QueueConstants.NoShow, It.IsAny<CancellationToken>()), Times.Once);
            _notificationsMock.Verify(n => n.NotifyRolesAsync(It.Is<IReadOnlyCollection<string>>(r => r.Contains(RoleConstants.ReceptionistRole)),
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.EndOfDayRefundTitle
                    && !c.Message.Contains(_patient.FullName) && !c.Message.Contains(_patient.PatientCode)), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID05 (B): a visit the doctor has started is left to the doctor
        [Fact]
        public async Task Close_ShouldLeaveVisit_WhenDoctorStarted()
        {
            var appointment = Existing(AppointmentConstants.CheckedInStatus, Today, examination: new Examination { Id = 9 });

            (await _closer.CloseAtEndOfDayAsync(Id)).Should().BeFalse();

            appointment.Status.Should().Be(AppointmentConstants.CheckedInStatus);
        }

        // UTCID05b (B): examined and sent to minor surgery (IN_SERVICE, examination locked, surgery entry waiting): the
        // end of the day neither cancels nor no-shows it, and leaves its queues alone
        [Fact]
        public async Task Close_ShouldLeaveVisit_WhenWaitingForMinorSurgery()
        {
            var appointment = Existing(AppointmentConstants.InServiceStatus, Today,
                examination: new Examination { Id = 9, ExaminationStatus = "Locked" });

            (await _closer.CloseAtEndOfDayAsync(Id)).Should().BeFalse();

            appointment.Status.Should().Be(AppointmentConstants.InServiceStatus);
            _queue.Verify(q => q.UpdateStatusAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _appointmentRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // UTCID06 (B): a closed visit is not touched again
        [Fact]
        public async Task Close_ShouldDoNothing_WhenAlreadyFinished()
        {
            Existing(AppointmentConstants.CompletedStatus, Today);

            (await _closer.CloseAtEndOfDayAsync(Id)).Should().BeFalse();
        }

        // UTCID07 (N): after the closing time today's visits are closed too
        [Fact]
        public async Task VisitsToClose_ShouldIncludeToday_AfterClosingTime()
        {
            _appointmentRepoMock.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.ClinicEndOfDayTime)).ReturnsAsync("00:00");

            await _closer.GetVisitsToCloseAsync();

            _appointmentRepoMock.Verify(r => r.GetOpenAppointmentIdsUntilAsync(Today, It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
