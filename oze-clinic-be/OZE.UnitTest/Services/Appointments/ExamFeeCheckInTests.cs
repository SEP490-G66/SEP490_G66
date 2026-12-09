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
    // The receptionist takes the exam fee before the patient enters the doctor's queue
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

        // UTCID01 (N): the exam fee is opened and the patient goes to the desk; not checked in, not in the doctor's queue
        [Fact]
        public async Task CheckIn_ShouldOpenTheExamFee_AndWaitForPayment()
        {
            var appointment = ExamAt(150000m);

            var result = await _withCashier.CheckInAppointmentAsync(Id, null);

            appointment.Status.Should().Be(AppointmentConstants.ConfirmedStatus);
            appointment.CheckInAt.Should().NotBeNull();
            result.AwaitingPayment.Should().BeTrue();
            result.AwaitingPaymentFor.Should().Be(CashierConstants.UrgentReason.ExamFee);
            _opened.Should().NotBeNull();
            _opened!.AppointmentId.Should().Be(Id);
            _opened.FinalAmount.Should().Be(150000m);
            _opened.Notes.Should().Be(CashierConstants.ExamFeeInvoiceNote);
            _queue.Verify(q => q.EnqueueAsync(It.IsAny<long>(), QueueConstants.ExaminationType, It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID02 (N): an exam at 0 ₫ has nothing to pay: straight to the doctor's queue
        [Fact]
        public async Task CheckIn_ShouldEnterTheQueue_WhenTheExamIsFree()
        {
            ExamAt(0m);

            var result = await _withCashier.CheckInAppointmentAsync(Id, null);

            result.AwaitingPayment.Should().BeFalse();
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

            var result = await _withCashier.CheckInAppointmentAsync(Id, null);

            result.AwaitingPayment.Should().BeFalse();
            _cashierRepo.Verify(r => r.AddInvoiceAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID04 (N): the priority chosen at the desk is kept while the patient pays
        [Fact]
        public async Task CheckIn_ShouldKeepThePriority_WhileWaitingForPayment()
        {
            var appointment = ExamAt(150000m);

            await _withCashier.CheckInAppointmentAsync(Id, new CheckInRequest { Priority = PriorityConstants.High, Reason = "Nguoi cao tuoi" });

            appointment.Status.Should().Be(AppointmentConstants.ConfirmedStatus);
            appointment.Priority.Should().Be(PriorityConstants.High);
            appointment.PriorityReason.Should().Be("Nguoi cao tuoi");
        }

        // UTCID05 (N): paid in full: checked in now and queued with the priority chosen at the desk
        [Fact]
        public async Task EnterQueueAfterPayment_ShouldCheckInTheArrivedPatient_WithTheirPriority()
        {
            var appointment = ExamAt(150000m);
            appointment.CheckInAt = ClinicClock.UtcNow;
            appointment.Priority = PriorityConstants.High;
            appointment.PriorityReason = "Nguoi cao tuoi";

            await _withCashier.EnterQueueAfterPaymentAsync(Id);

            appointment.Status.Should().Be(AppointmentConstants.CheckedInStatus);
            _queue.Verify(q => q.EnqueueAsync(Id, QueueConstants.ExaminationType, It.IsAny<int?>(), It.IsAny<int?>(), PriorityConstants.High, "Nguoi cao tuoi", It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID06 (A): money paid for a booking whose patient has not come to the desk does not check anyone in
        [Fact]
        public async Task EnterQueueAfterPayment_ShouldDoNothing_WhenThePatientHasNotArrived()
        {
            var appointment = ExamAt(150000m);

            await _withCashier.EnterQueueAfterPaymentAsync(Id);

            appointment.Status.Should().Be(AppointmentConstants.ConfirmedStatus);
            _queue.Verify(q => q.EnqueueAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
