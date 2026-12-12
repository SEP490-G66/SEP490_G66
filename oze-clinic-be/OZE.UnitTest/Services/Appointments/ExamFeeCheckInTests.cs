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
    // The exam fee is paid after the visit, but it goes on the visit invoice at check-in so the desk always sees it
    [Trait("Tab", "OZ-APPT-14")]
    public class ExamFeeCheckInTests : AppointmentActionTestBase
    {
        private readonly Mock<ICashierRepository> _cashierRepo = new();
        private readonly Mock<IQueueService> _queue = new();
        private readonly AppointmentService _withCashier;
        private Invoice? _opened;

        public ExamFeeCheckInTests()
        {
            SetupDoctorShift(Today, TimeOnly.MinValue, TimeOnly.MaxValue);
            _appointmentRepoMock.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.CheckInEarlyMinutes)).ReturnsAsync("30");
            _withCashier = new AppointmentService(_appointmentRepoMock.Object, _registrationRepoMock.Object, _serviceRepoMock.Object,
                _smsSenderMock.Object, _emailSenderMock.Object, _auditLogMock.Object, _loggerMock.Object, _userManagerMock.Object,
                queueService: _queue.Object, notifications: _notificationsMock.Object, cashierRepository: _cashierRepo.Object);
            _cashierRepo.Setup(r => r.AddInvoiceAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()))
                .Callback<Invoice, CancellationToken>((i, _) => _opened = i).Returns(Task.CompletedTask);
        }

        private Appointment ExamAt(decimal price)
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today, TimeOnly.MinValue);
            appointment.ServiceItems.First().PriceAtBooking = price;
            return appointment;
        }

        // UTCID01 (N): the exam fee goes on the visit invoice and the patient is checked in and queued at once
        [Fact]
        public async Task CheckIn_ShouldRecordTheExamFee_AndQueueAtOnce()
        {
            var appointment = ExamAt(150000m);

            var result = await _withCashier.CheckInAppointmentAsync(Id, null);

            appointment.Status.Should().Be(AppointmentConstants.CheckedInStatus);
            appointment.CheckInAt.Should().NotBeNull();
            _opened.Should().NotBeNull();
            _opened!.AppointmentId.Should().Be(Id);
            _opened.FinalAmount.Should().Be(150000m);
            _opened.Notes.Should().Be(CashierConstants.ExamFeeInvoiceNote);
            _queue.Verify(q => q.EnqueueAsync(Id, QueueConstants.ExaminationType, It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (N): an exam at 0 ₫ has nothing to pay: straight to the doctor's queue
        [Fact]
        public async Task CheckIn_ShouldEnterTheQueue_WhenTheExamIsFree()
        {
            ExamAt(0m);

            await _withCashier.CheckInAppointmentAsync(Id, null);

            _opened.Should().BeNull();
            _queue.Verify(q => q.EnqueueAsync(Id, QueueConstants.ExaminationType, It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID03 (N): the fee was already paid (checked in again): no second invoice, the patient queues
        [Fact]
        public async Task CheckIn_ShouldEnterTheQueue_WhenTheExamFeeIsPaid()
        {
            ExamAt(150000m);
            var paid = new Invoice
            {
                AppointmentId = Id,
                Notes = CashierConstants.ExamFeeInvoiceNote,
                Items = new List<InvoiceItem> { new() { Amount = 150000m } },
                Payments = new List<Payment> { new() { Amount = 150000m, PaymentStatus = PaymentConstants.Confirmed } }
            };
            _cashierRepo.Setup(r => r.GetTrackedVisitInvoiceAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync(paid);

            await _withCashier.CheckInAppointmentAsync(Id, null);

            _cashierRepo.Verify(r => r.AddInvoiceAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID04 (N): an unpaid exam fee does not hold the priority chosen at the desk back
        [Fact]
        public async Task CheckIn_ShouldQueueWithThePriority_WhenTheExamFeeIsNotPaid()
        {
            var appointment = ExamAt(150000m);

            await _withCashier.CheckInAppointmentAsync(Id, new CheckInRequest { Priority = PriorityConstants.High, Reason = "Nguoi cao tuoi" });

            appointment.Status.Should().Be(AppointmentConstants.CheckedInStatus);
            appointment.Priority.Should().Be(PriorityConstants.High);
            _queue.Verify(q => q.EnqueueAsync(Id, QueueConstants.ExaminationType, It.IsAny<int?>(), It.IsAny<int?>(), PriorityConstants.High, "Nguoi cao tuoi", It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID05 (N): a visit booked for a treatment session not paid yet is never held at the desk: the session is paid
        // after it is done, so the patient is checked in and queued at once
        [Fact]
        public async Task CheckIn_ShouldNeverHoldASessionForPayment()
        {
            var appointment = ExamAt(150000m);
            appointment.TreatmentPlanStageId = 301;

            await _withCashier.CheckInAppointmentAsync(Id, null);

            appointment.Status.Should().Be(AppointmentConstants.CheckedInStatus);
            _queue.Verify(q => q.EnqueueAsync(Id, QueueConstants.ExaminationType, It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            _cashierRepo.Verify(r => r.GetAccountsAsync(It.IsAny<IReadOnlyCollection<CashierPatientInfo>>(), It.IsAny<CancellationToken>()), Times.Never);
            _auditLogMock.Verify(a => a.LogAsync(AuditConstants.AppointmentCheckedIn, AuditConstants.AppointmentEntity, Id.ToString(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()), Times.Once);
        }
    }
}
