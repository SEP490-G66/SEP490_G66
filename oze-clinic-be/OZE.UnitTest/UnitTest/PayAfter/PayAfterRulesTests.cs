using FluentAssertions;
using Moq;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using OZE.UnitTest.Services.TreatmentPlans;
using Xunit;

namespace OZE.UnitTest.Services.PayAfter
{
    // A treatment session is paid after it is done: nothing holds it for money, during a visit ("làm luôn") or at a
    // later booked visit
    [Trait("Tab", "PayAfter-Session")]
    public class SessionPaidAfterTests : TreatmentPlanTestBase
    {
        private const long ExaminationId = 900;
        private readonly Mock<ICashierService> _cashier = new();
        private readonly Mock<IQueueService> _queue = new();
        private readonly TreatmentPlanService _withCashier;
        private readonly Appointment _visit = new() { Id = 77, PatientId = 3, Status = AppointmentConstants.InServiceStatus };

        public SessionPaidAfterTests()
        {
            _withCashier = new TreatmentPlanService(_planRepo.Object, _staffRepo.Object, _medicalRecordRepo.Object, _serviceRepo.Object,
                cashier: _cashier.Object, queueService: _queue.Object);
            _planRepo.Setup(r => r.GetExaminationWithVisitAsync(ExaminationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Examination
                {
                    Id = ExaminationId, AppointmentId = _visit.Id, Appointment = _visit, PatientId = 3, DoctorId = 5,
                    ExaminationStatus = ExaminationConstants.InProgress
                });
        }

#if !REPORT_TESTS
        [Fact]
        public async Task StartStageAsync_ShouldStart_WithNothingPaid()
        {
            await _withCashier.StartStageAsync(PlanId, 301, DoctorUserId);

            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.InProgress);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task DoSessionTodayAsync_ShouldKeepThePatientWithTheDoctor()
        {
            await _withCashier.DoSessionTodayAsync(PlanId, 301, new DoSessionTodayRequest { ExaminationId = ExaminationId }, DoctorUserId);

            _stage1.AppointmentId.Should().Be(_visit.Id);
            _visit.Status.Should().Be(AppointmentConstants.InServiceStatus);
            _queue.Verify(q => q.UpdateStatusAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task DoSessionTodayAsync_ShouldRefuse_ASessionThatIsNotTheNextOne()
        {
            var act = () => _withCashier.DoSessionTodayAsync(PlanId, 302, new DoSessionTodayRequest { ExaminationId = ExaminationId }, DoctorUserId);

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.SessionNotNext);
        }
#endif

#if !REPORT_TESTS
        // Two services planned for the same day (lấy cao răng, then nhổ răng khôn): both are done in this visit
        [Fact]
        public async Task DoSessionTodayAsync_ShouldAllow_TheNextSessionOfAnotherService()
        {
            _stage1.ServiceId = 13;
            _stage2.ServiceId = 4;

            await _withCashier.DoSessionTodayAsync(PlanId, 301, new DoSessionTodayRequest { ExaminationId = ExaminationId }, DoctorUserId);
            await _withCashier.DoSessionTodayAsync(PlanId, 302, new DoSessionTodayRequest { ExaminationId = ExaminationId }, DoctorUserId);

            _stage1.AppointmentId.Should().Be(_visit.Id);
            _stage2.AppointmentId.Should().Be(_visit.Id);
        }
#endif

#if !REPORT_TESTS
        // Sessions of one service stay in order: the second extraction waits for the first
        [Fact]
        public async Task DoSessionTodayAsync_ShouldRefuse_TheSecondSessionOfTheSameService()
        {
            _stage1.ServiceId = 4;
            _stage2.ServiceId = 4;

            var act = () => _withCashier.DoSessionTodayAsync(PlanId, 302, new DoSessionTodayRequest { ExaminationId = ExaminationId }, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.SessionNotNext);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task DoSessionTodayAsync_ShouldRefuse_WithoutAnExaminationGoingOn()
        {
            var act = () => _withCashier.DoSessionTodayAsync(PlanId, 301, new DoSessionTodayRequest { ExaminationId = 1 }, DoctorUserId);

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.SessionTodayNeedsExamination);
        }
#endif
    }

    // Back in the doctor's queue after the X-ray: the order stays normal
    [Trait("Tab", "PayAfter-Queue")]
    public class SessionReturnQueueTests
    {
#if !REPORT_TESTS
        [Fact]
        public void GetGroup_BackFromTheXRay_ShouldKeepTheGroupOfTheVisit()
        {
            var appointment = new Appointment { AppointmentType = AppointmentConstants.WalkInType, Examination = new Examination() };

            WaitingOrder.GetGroup(appointment, 15).Should().Be(WaitingOrder.WalkInGroup);
            WaitingOrder.IsBackFromImaging(appointment).Should().BeTrue();
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void GetGroup_VisitForASession_ShouldWaitLikeOthers()
        {
            var appointment = new Appointment
            {
                AppointmentType = AppointmentConstants.WalkInType, Examination = new Examination(), TreatmentPlanStageId = 301
            };

            WaitingOrder.GetGroup(appointment, 15).Should().Be(WaitingOrder.WalkInGroup);
        }
#endif
    }

    // A receipt paying a treatment session is never voided nor reported (a mistake goes through a refund)
    [Trait("Tab", "PayAfter-Receipt")]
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
            _repo.Setup(r => r.GetAccountsAsync(It.IsAny<IReadOnlyCollection<CashierPatientInfo>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<CashierAccountResponse>
                {
                    new() { Patient = new CashierPatientInfo { Id = PatientId }, Receipts = { new CashierReceiptData { Id = ReceiptId, PatientId = PatientId } } }
                });
        }

#if !REPORT_TESTS
        [Fact]
        public async Task UndoReceiptAsync_ShouldUndo_AReceiptPayingASession()
        {
            // Payment always comes after the work, so a receipt for a session or an X-ray can be undone in the open shift
            await _service.UndoReceiptAsync(PatientId, ReceiptId, "rec-1", "Wrong amount");

            _payment.PaymentStatus.Should().Be(PaymentConstants.Voided);
            _payment.StatusReason.Should().Be("Wrong amount");
        }
#endif
    }

    // "Chụp xong · khám tiếp" only for a patient back with an X-ray taken, not after an order was cancelled
    [Trait("Tab", "PayAfter-Queue")]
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
            _repo.Setup(r => r.GetServiceItemsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<AppointmentServiceItem>());
            _repo.Setup(r => r.GetCompletedTodayAsync(QueueConstants.ExaminationType, 5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntry>());
            // Visit 1 had its X-ray taken; visit 2's only order was cancelled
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

#if !REPORT_TESTS
        [Fact]
        public async Task GetAsync_ShouldMarkReturning_OnlyWhenAnXRayWasTaken()
        {
            var result = await _service.GetAsync(DoctorUserId);

            result.Queue.Single(p => p.AppointmentId == 1).IsReturning.Should().BeTrue();
            result.Queue.Single(p => p.AppointmentId == 2).IsReturning.Should().BeFalse();
        }
#endif
    }
}
