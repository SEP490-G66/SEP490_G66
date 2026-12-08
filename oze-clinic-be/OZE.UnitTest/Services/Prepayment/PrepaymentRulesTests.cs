using FluentAssertions;
using Moq;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using OZE.UnitTest.Services.Imaging;
using OZE.UnitTest.Services.TreatmentPlans;
using Xunit;

namespace OZE.UnitTest.Services.Prepayment
{
    // A treatment session is paid before it is done, during a visit ("làm luôn") or at a later booked visit
    [Trait("Tab", "Prepay-Session")]
    public class SessionPrepaymentTests : TreatmentPlanTestBase
    {
        private const long ExaminationId = 900;
        private readonly Mock<ICashierService> _cashier = new();
        private readonly Mock<IQueueService> _queue = new();
        private readonly TreatmentPlanService _paidFirst;
        private readonly Appointment _visit = new() { Id = 77, PatientId = 3, Status = AppointmentConstants.InServiceStatus };

        public SessionPrepaymentTests()
        {
            _paidFirst = new TreatmentPlanService(_planRepo.Object, _staffRepo.Object, _medicalRecordRepo.Object, _serviceRepo.Object,
                cashier: _cashier.Object, queueService: _queue.Object);
            _planRepo.Setup(r => r.GetExaminationWithVisitAsync(ExaminationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Examination
                {
                    Id = ExaminationId, AppointmentId = _visit.Id, Appointment = _visit, PatientId = 3, DoctorId = 5,
                    ExaminationStatus = ExaminationConstants.InProgress
                });
        }

        private void Paid(long stageId, bool paid) =>
            _cashier.Setup(c => c.IsSessionPaidAsync(3, PlanId, stageId, It.IsAny<CancellationToken>())).ReturnsAsync(paid);

        [Fact]
        public async Task StartStageAsync_ShouldRefuse_WhenTheSessionIsNotPaid()
        {
            Paid(301, false);

            var act = () => _paidFirst.StartStageAsync(PlanId, 301, DoctorUserId);

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.SessionNotPaid);
            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Scheduled);
        }

        [Fact]
        public async Task StartStageAsync_ShouldStart_WhenTheSessionIsPaid()
        {
            Paid(301, true);

            await _paidFirst.StartStageAsync(PlanId, 301, DoctorUserId);

            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.InProgress);
        }

        [Fact]
        public async Task DoSessionTodayAsync_NotPaid_ShouldSendThePatientToTheDesk()
        {
            Paid(301, false);

            var result = await _paidFirst.DoSessionTodayAsync(PlanId, 301, new DoSessionTodayRequest { ExaminationId = ExaminationId }, DoctorUserId);

            result.AwaitingPayment.Should().BeTrue();
            result.Amount.Should().Be(1000000);
            _stage1.AppointmentId.Should().Be(_visit.Id);
            _visit.Status.Should().Be(AppointmentConstants.CheckedInStatus);
            _visit.TreatmentPlanStageId.Should().Be(301);
            _queue.Verify(q => q.UpdateStatusAsync(_visit.Id, QueueConstants.ExaminationType, QueueConstants.Cancelled, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task DoSessionTodayAsync_Paid_ShouldKeepThePatientWithTheDoctor()
        {
            Paid(301, true);

            var result = await _paidFirst.DoSessionTodayAsync(PlanId, 301, new DoSessionTodayRequest { ExaminationId = ExaminationId }, DoctorUserId);

            result.AwaitingPayment.Should().BeFalse();
            _visit.Status.Should().Be(AppointmentConstants.InServiceStatus);
            _queue.Verify(q => q.UpdateStatusAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DoSessionTodayAsync_ShouldRefuse_ASessionThatIsNotTheNextOne()
        {
            var act = () => _paidFirst.DoSessionTodayAsync(PlanId, 302, new DoSessionTodayRequest { ExaminationId = ExaminationId }, DoctorUserId);

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.SessionNotNext);
        }

        [Fact]
        public async Task DoSessionTodayAsync_ShouldRefuse_WithoutAnExaminationGoingOn()
        {
            var act = () => _paidFirst.DoSessionTodayAsync(PlanId, 301, new DoSessionTodayRequest { ExaminationId = 1 }, DoctorUserId);

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.SessionTodayNeedsExamination);
        }
    }

    // Back in the doctor's queue after paying the session: no priority, unlike a patient back from the X-ray
    [Trait("Tab", "Prepay-Queue")]
    public class SessionReturnQueueTests
    {
        [Fact]
        public void GetGroup_BackFromTheXRay_ShouldBeCalledFirst()
        {
            var appointment = new Appointment { AppointmentType = AppointmentConstants.BookedType, Examination = new Examination() };

            WaitingOrder.GetGroup(appointment, 15).Should().Be(WaitingOrder.PriorityReturnGroup);
        }

        [Fact]
        public void GetGroup_BackFromTheDeskAfterPayingTheSession_ShouldWaitLikeOthers()
        {
            var appointment = new Appointment
            {
                AppointmentType = AppointmentConstants.WalkInType, Examination = new Examination(), TreatmentPlanStageId = 301
            };

            WaitingOrder.GetGroup(appointment, 15).Should().Be(WaitingOrder.WalkInGroup);
        }
    }

    // Cancelling an X-ray order not paid yet takes its charge off the visit invoice
    [Trait("Tab", "Prepay-Imaging")]
    public class ImagingPrepaymentCancelTests : ImagingRequestTestBase
    {
        [Fact]
        public async Task CancelAsync_AwaitingPayment_ShouldRemoveTheCharge_AndNotTouchTheTechnicians()
        {
            var request = PendingRequest();
            request.RequestStatus = ImagingRequestConstants.AwaitingPayment;
            _staffRepository.Setup(r => r.GetByUserIdAsync(DoctorUserId)).ReturnsAsync(new StaffProfile { Id = 5, UserId = DoctorUserId });
            _imagingRequestRepository.Setup(r => r.GetTrackedByIdAsync(99, It.IsAny<CancellationToken>())).ReturnsAsync(request);

            var result = await _service.CancelAsync(DoctorUserId, 99, new CancelImagingRequest { CancelReason = "Patient refused to pay" });

            result.RequestStatus.Should().Be(ImagingRequestConstants.Cancelled);
            _cashierMock.Verify(c => c.RemoveImagingChargeAsync(99, It.IsAny<CancellationToken>()), Times.Once);
            _notificationsMock.Verify(n => n.NotifyRolesAsync(
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<NotificationContent>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CancelAsync_AlreadyPaid_ShouldBeRefused()
        {
            var request = PendingRequest();
            request.RequestStatus = ImagingRequestConstants.AwaitingPayment;
            _staffRepository.Setup(r => r.GetByUserIdAsync(DoctorUserId)).ReturnsAsync(new StaffProfile { Id = 5, UserId = DoctorUserId });
            _imagingRequestRepository.Setup(r => r.GetTrackedByIdAsync(99, It.IsAny<CancellationToken>())).ReturnsAsync(request);
            _cashierMock.Setup(c => c.RemoveImagingChargeAsync(99, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new BadRequestException(ErrorConstants.ImagingRequestMessage.ChargeAlreadyPaid));

            var act = () => _service.CancelAsync(DoctorUserId, 99, new CancelImagingRequest { CancelReason = "Changed mind" });

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.ImagingRequestMessage.ChargeAlreadyPaid);
            request.RequestStatus.Should().Be(ImagingRequestConstants.AwaitingPayment);
        }
    }

    // A receipt paying a treatment session is never voided nor reported (a mistake goes through a refund)
    [Trait("Tab", "Prepay-Receipt")]
    public class LockedReceiptTests
    {
        private const int PatientId = 5;
        private const string ReceiptId = "PT-261208-000001";
        private readonly Mock<ICashierRepository> _repo = new();
        private readonly CashierService _service;
        private readonly Payment _payment;

        public LockedReceiptTests()
        {
            var sessions = new Mock<ICashSessionRepository>();
            sessions.Setup(s => s.GetOpenByUserAsync("rec-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CashSession { OpenedByUserId = "rec-1", OpenedAt = DateTimeOffset.UtcNow.AddHours(-1) });
            _service = new CashierService(_repo.Object, sessions.Object, new Mock<IAuditLogService>().Object);
            var invoice = new Invoice { Id = 70, PatientId = PatientId, FinalAmount = 800000 };
            _payment = new Payment
            {
                Id = 1, Invoice = invoice, InvoiceId = 70, Amount = 800000, ReceiptCode = ReceiptId, TreatmentPlanStageId = 301,
                PaymentMethod = PaymentConstants.Cash, PaymentStatus = PaymentConstants.Confirmed, ConfirmedByUserId = "rec-1",
                PaidAt = DateTimeOffset.UtcNow.AddMinutes(-5)
            };
            invoice.Payments.Add(_payment);
            _repo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<CashierReceiptData>>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<Task<CashierReceiptData>> action, CancellationToken _) => action());
            _repo.Setup(r => r.GetPatientAsync(PatientId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CashierPatientInfo { Id = PatientId, Code = "BN000211", Name = "Dinh Thu Ha" });
            _repo.Setup(r => r.GetTrackedReceiptPaymentsAsync(PatientId, ReceiptId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new List<Payment> { _payment });
            _repo.Setup(r => r.GetOpenSessionStartsAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<string, DateTimeOffset> { ["rec-1"] = DateTimeOffset.UtcNow.AddHours(-1) });
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task VoidReceiptAsync_ShouldRefuse_AReceiptPayingASession(bool byManager)
        {
            var act = () => _service.VoidReceiptAsync(PatientId, ReceiptId, "rec-1", byManager, "Wrong amount");

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.CashierMessage.ReceiptLocked);
            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
        }
    }

    // "Chụp xong · khám tiếp" only for a patient back with an X-ray taken, not after an unpaid order was cancelled
    [Trait("Tab", "Prepay-Queue")]
    public class DoctorRoomReturningTests
    {
        private const string DoctorUserId = "doctor-user";
        private readonly Mock<IQueueRepository> _repo = new();
        private readonly DoctorRoomService _service;

        public DoctorRoomReturningTests()
        {
            _service = new DoctorRoomService(_repo.Object);
            _repo.Setup(r => r.GetStaffProfileIdByUserIdAsync(DoctorUserId, It.IsAny<CancellationToken>())).ReturnsAsync(5);
            _repo.Setup(r => r.GetActiveEntriesAsync(QueueConstants.ExaminationType, null, 5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntry> { Waiting(1), Waiting(2) });
            _repo.Setup(r => r.GetActiveEntriesAsync(QueueConstants.ImagingType, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntry>());
            _repo.Setup(r => r.GetAppointmentsAwaitingImagingPaymentAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new HashSet<long>());
            _repo.Setup(r => r.GetServiceItemsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<AppointmentServiceItem>());
            _repo.Setup(r => r.GetCompletedTodayAsync(QueueConstants.ExaminationType, 5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntry>());
            // Visit 1 had its X-ray taken; visit 2's only order was cancelled before it was paid
            _repo.Setup(r => r.GetAppointmentsWithImagingTakenAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new HashSet<long> { 1 });
        }

        private static QueueEntry Waiting(long appointmentId) => new()
        {
            Id = appointmentId,
            AppointmentId = appointmentId,
            QueueType = QueueConstants.ExaminationType,
            Status = QueueConstants.Waiting,
            Appointment = new Appointment
            {
                Id = appointmentId,
                Patient = new Patient { FullName = $"Patient {appointmentId}" },
                Examination = new Examination { Id = 100 + appointmentId, ExaminationStatus = ExaminationConstants.InProgress }
            }
        };

        [Fact]
        public async Task GetAsync_ShouldMarkReturning_OnlyWhenAnXRayWasTaken()
        {
            var result = await _service.GetAsync(DoctorUserId);

            result.Queue.Single(p => p.AppointmentId == 1).IsReturning.Should().BeTrue();
            result.Queue.Single(p => p.AppointmentId == 2).IsReturning.Should().BeFalse();
        }
    }
}
