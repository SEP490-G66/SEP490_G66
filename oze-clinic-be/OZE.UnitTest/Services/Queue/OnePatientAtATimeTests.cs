using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using OZE.UnitTest.Services.Examinations;
using Xunit;

namespace OZE.UnitTest.Services.Queue
{
    // QCIT06 / QCIT07: a doctor sees one patient at a time, and a patient at imaging is not in the doctor's queue
    [Trait("Tab", "OZ-Q-03")]
    public class OnePatientAtATimeTests : QueueEntryTestBase
    {
        private QueueEntry Other(long id, string status) => new()
        {
            Id = id,
            AppointmentId = id,
            QueueType = QueueConstants.ExaminationType,
            AssignedStaffId = DoctorId,
            Status = status,
            CreatedAt = DateTimeOffset.Now,
            Appointment = new Appointment { Id = id, Patient = new Patient { FullName = $"Patient {id}" } }
        };

        private void DoctorEntries(params QueueEntry[] entries)
        {
            _queueRepo.Setup(r => r.GetActiveEntriesAsync(QueueConstants.ExaminationType, null, DoctorId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(entries.ToList());
            _queueRepo.Setup(r => r.IsOffDutyAsync(DoctorId, It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
            _queueRepo.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.CheckInLateMinutes, It.IsAny<CancellationToken>())).ReturnsAsync("15");
        }

        // UTCID01 (A): the doctor already called a patient: another one cannot be called
        [Theory]
        [InlineData(QueueConstants.Called)]
        [InlineData(QueueConstants.Attended)]
        [InlineData(QueueConstants.InProgress)]
        public async Task CallAsync_ShouldThrow_WhenDoctorAlreadyHasPatient(string status)
        {
            var entry = Entry(QueueConstants.Waiting);
            DoctorEntries(entry, Other(301, status));

            var act = () => _service.CallAsync(EntryId, doctorUserId: DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.DoctorAlreadyHasPatient);
        }

        // UTCID02 (N): the other patient was sent to the X-ray (examination PAUSED) or missed the call (SKIPPED): the
        // doctor is free to call
        [Theory]
        [InlineData(QueueConstants.Paused)]
        [InlineData(QueueConstants.Skipped)]
        [InlineData(QueueConstants.Waiting)]
        public async Task CallAsync_ShouldCall_WhenOtherPatientNotWithDoctor(string status)
        {
            var entry = Entry(QueueConstants.Waiting);
            DoctorEntries(entry, Other(301, status));

            var result = await _service.CallAsync(EntryId, doctorUserId: DoctorUserId);

            result.Status.Should().Be(QueueConstants.Called);
        }

        // UTCID02b (N): a SKIPPED patient (end of the queue) can be called again
        [Fact]
        public async Task CallAsync_ShouldCallAgain_WhenSkipped()
        {
            var entry = Entry(QueueConstants.Skipped);
            entry.SkipCount = 1;
            DoctorEntries(entry);

            var result = await _service.CallAsync(EntryId, doctorUserId: DoctorUserId);

            result.Status.Should().Be(QueueConstants.Called);
        }

        // UTCID03 (A): a patient at imaging (examination entry PAUSED) cannot be called into the doctor's room
        [Fact]
        public async Task CallAsync_ShouldThrow_WhenPatientAtImaging()
        {
            var entry = Entry(QueueConstants.Paused);
            DoctorEntries(entry);

            var act = () => _service.CallAsync(EntryId, doctorUserId: DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.PatientAtImaging);
        }


        // UTCID05 (A): "call next" is refused too while the doctor has a patient
        [Fact]
        public async Task CallNextAsync_ShouldThrow_WhenDoctorAlreadyHasPatient()
        {
            var entry = Entry(QueueConstants.Waiting);
            DoctorEntries(entry, Other(301, QueueConstants.InProgress));

            var act = () => _service.CallNextAsync(QueueConstants.ExaminationType, doctorUserId: DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.DoctorAlreadyHasPatient);
            _queueRepo.Verify(r => r.TryMarkCalledAsync(It.IsAny<long>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID06 (N): the doctor's patient was marked absent (waiting again): "call next" works
        [Fact]
        public async Task CallNextAsync_ShouldCall_WhenNoPatientWithDoctor()
        {
            var entry = Entry(QueueConstants.Waiting);
            DoctorEntries(entry);

            var called = await _service.CallNextAsync(QueueConstants.ExaminationType, doctorUserId: DoctorUserId);

            called!.Id.Should().Be(EntryId);
        }
    }

    // IWIT10 / IWIT11 / IWIT12: the technician calls, marks absent and receives the patient of the imaging queue
    [Trait("Tab", "OZ-Q-05")]
    public class ImagingQueueCallTests
    {
        private const long AppointmentId = 500;
        private readonly Mock<IQueueRepository> _queueRepo = new();
        private readonly Mock<INotificationService> _notifications = new();
        private readonly QueueService _service;

        public ImagingQueueCallTests()
        {
            _service = new QueueService(_queueRepo.Object, new Mock<IRoomRepository>().Object, new Mock<ILogger<QueueService>>().Object, _notifications.Object);
            _queueRepo.Setup(r => r.TryMarkCalledAsync(It.IsAny<long>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
            _queueRepo.Setup(r => r.TryMoveBackAsync(It.IsAny<long>(), It.IsAny<bool>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        }

        private void ImagingEntries(params (long Id, long AppointmentId, string Status)[] entries)
        {
            _queueRepo.Setup(r => r.GetActiveEntriesAsync(QueueConstants.ImagingType, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(entries.Select(e => new QueueEntry
                {
                    Id = e.Id,
                    AppointmentId = e.AppointmentId,
                    QueueType = QueueConstants.ImagingType,
                    Status = e.Status,
                    Appointment = new Appointment { Id = e.AppointmentId, PatientId = 3 }
                }).ToList());
        }

        // UTCID01 (N): every order of the patient is called at once and the patient is told once
        [Fact]
        public async Task CallAppointmentAsync_ShouldCallEveryEntryOfVisit_AndNotifyOnce()
        {
            ImagingEntries((1, AppointmentId, QueueConstants.Waiting), (2, AppointmentId, QueueConstants.Waiting), (3, 999, QueueConstants.Waiting));

            var called = await _service.CallAppointmentAsync(AppointmentId, QueueConstants.ImagingType);

            called.Select(x => x.Id).Should().BeEquivalentTo(new long[] { 1, 2 });
            called.Should().OnlyContain(x => x.Status == QueueConstants.Called);
            _queueRepo.Verify(r => r.TryMarkCalledAsync(3, It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
            _notifications.Verify(n => n.NotifyPatientAsync(3,
                It.Is<NotificationContent>(c => c.Message == NotificationConstants.Text.YourTurnImagingMessage), It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (A): a patient already called cannot be called again
        [Fact]
        public async Task CallAppointmentAsync_ShouldThrow_WhenAlreadyCalled()
        {
            ImagingEntries((1, AppointmentId, QueueConstants.Called));

            var act = () => _service.CallAppointmentAsync(AppointmentId, QueueConstants.ImagingType);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.OnlyWaitingCanBeCalled);
        }

        // UTCID03 (A): a patient not in the imaging queue
        [Fact]
        public async Task CallAppointmentAsync_ShouldThrow_WhenNotInImagingQueue()
        {
            ImagingEntries((3, 999, QueueConstants.Waiting));

            var act = () => _service.CallAppointmentAsync(AppointmentId, QueueConstants.ImagingType);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.NotInImagingQueue);
        }

        // UTCID04 (N): absent: every called entry goes back to waiting with one more missed call, the patient is told
        [Fact]
        public async Task SkipAppointmentAsync_ShouldMoveEveryCalledEntryBack()
        {
            ImagingEntries((1, AppointmentId, QueueConstants.Called), (2, AppointmentId, QueueConstants.Called));

            var skipped = await _service.SkipAppointmentAsync(AppointmentId, QueueConstants.ImagingType);

            skipped.Should().HaveCount(2).And.OnlyContain(x => x.Status == QueueConstants.Skipped && x.SkipCount == 1 && x.CalledAt == null);
            // Mid-visit: never closed as no-show from the imaging room
            _queueRepo.Verify(r => r.TryMoveBackAsync(It.IsAny<long>(), true, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
            _notifications.Verify(n => n.NotifyPatientAsync(3,
                It.Is<NotificationContent>(c => c.Message == NotificationConstants.Text.MissedImagingTurnMessage), It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID04b (N): "Có mặt": the called entries of the visit are ATTENDED
        [Fact]
        public async Task AttendAppointmentAsync_ShouldMarkCalledEntriesAttended()
        {
            ImagingEntries((1, AppointmentId, QueueConstants.Called), (2, AppointmentId, QueueConstants.Called));
            _queueRepo.Setup(r => r.TryMarkAttendedAsync(It.IsAny<long>(), It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var attended = await _service.AttendAppointmentAsync(AppointmentId, QueueConstants.ImagingType);

            attended.Should().HaveCount(2).And.OnlyContain(x => x.Status == QueueConstants.Attended);
        }

        // UTCID04c (A): "Có mặt" before "Gọi"
        [Fact]
        public async Task AttendAppointmentAsync_ShouldThrow_WhenNotCalled()
        {
            ImagingEntries((1, AppointmentId, QueueConstants.Waiting));

            var act = () => _service.AttendAppointmentAsync(AppointmentId, QueueConstants.ImagingType);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.OnlyCalledCanAttend);
        }

        // UTCID04d (A): the technician already has a patient called, present or being imaged: another cannot be called
        [Theory]
        [InlineData(QueueConstants.Called)]
        [InlineData(QueueConstants.Attended)]
        [InlineData(QueueConstants.InProgress)]
        public async Task CallAppointmentAsync_ShouldThrow_WhenTechnicianAlreadyHasPatient(string status)
        {
            ImagingEntries((1, AppointmentId, QueueConstants.Waiting));
            _queueRepo.Setup(r => r.GetStaffProfileIdByUserIdAsync("tech", It.IsAny<CancellationToken>())).ReturnsAsync(8);
            _queueRepo.Setup(r => r.GetActiveEntriesAsync(QueueConstants.ImagingType, null, 8, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntry> { new() { Id = 7, AppointmentId = 777, QueueType = QueueConstants.ImagingType, Status = status, AssignedStaffId = 8 } });

            var act = () => _service.CallAppointmentAsync(AppointmentId, QueueConstants.ImagingType, "tech");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.TechnicianAlreadyHasPatient);
            _queueRepo.Verify(r => r.TryMarkCalledAsync(It.IsAny<long>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID04e (N): the technician is free: the call records who called
        [Fact]
        public async Task CallAppointmentAsync_ShouldAssignTechnician_WhenFree()
        {
            ImagingEntries((1, AppointmentId, QueueConstants.Skipped));
            _queueRepo.Setup(r => r.GetStaffProfileIdByUserIdAsync("tech", It.IsAny<CancellationToken>())).ReturnsAsync(8);
            _queueRepo.Setup(r => r.GetActiveEntriesAsync(QueueConstants.ImagingType, null, 8, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntry>());

            var called = await _service.CallAppointmentAsync(AppointmentId, QueueConstants.ImagingType, "tech");

            called.Should().ContainSingle().Which.AssignedStaffId.Should().Be(8);
            _queueRepo.Verify(r => r.TryMarkCalledAsync(1, null, 8, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID05 (A): only a called patient can be marked absent
        [Fact]
        public async Task SkipAppointmentAsync_ShouldThrow_WhenNotCalled()
        {
            ImagingEntries((1, AppointmentId, QueueConstants.Waiting));

            var act = () => _service.SkipAppointmentAsync(AppointmentId, QueueConstants.ImagingType);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.OnlyCalledCanBeSkipped);
        }

        // UTCID06 (N): received: the open entries of the visit (called or not) become IN_PROGRESS
        [Fact]
        public async Task StartAppointmentAsync_ShouldStartOpenEntriesOfVisit()
        {
            ImagingEntries((1, AppointmentId, QueueConstants.Called), (2, AppointmentId, QueueConstants.Waiting), (3, 999, QueueConstants.Waiting));

            await _service.StartAppointmentAsync(AppointmentId, QueueConstants.ImagingType);

            _queueRepo.Verify(r => r.TryMarkStartedAsync(1, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Once);
            _queueRepo.Verify(r => r.TryMarkStartedAsync(2, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Once);
            _queueRepo.Verify(r => r.TryMarkStartedAsync(3, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    // QCIT07: the doctor's queue leaves out patients at imaging or paying for it
    [Trait("Tab", "OZ-Q-06")]
    public class DoctorRoomHidesImagingTests
    {
        private const string DoctorUserId = "doctor-user";
        private readonly Mock<IQueueRepository> _repo = new();
        private readonly DoctorRoomService _service;

        public DoctorRoomHidesImagingTests()
        {
            _service = new DoctorRoomService(_repo.Object);
            _repo.Setup(r => r.GetStaffProfileIdByUserIdAsync(DoctorUserId, It.IsAny<CancellationToken>())).ReturnsAsync(5);
            _repo.Setup(r => r.GetActiveEntriesAsync(QueueConstants.ExaminationType, null, 5, It.IsAny<CancellationToken>()))
                // Patient 1 is at imaging: the examination entry is PAUSED
                .ReturnsAsync(new List<QueueEntry> { Paused(1), Waiting(2), Waiting(3) });
            _repo.Setup(r => r.GetServiceItemsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<AppointmentServiceItem>());
            _repo.Setup(r => r.GetCompletedTodayAsync(QueueConstants.ExaminationType, 5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntry>());
            _repo.Setup(r => r.GetAppointmentsWithImagingTakenAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new HashSet<long>());
        }

        private static QueueEntry Waiting(long appointmentId) => new()
        {
            Id = appointmentId,
            AppointmentId = appointmentId,
            QueueType = QueueConstants.ExaminationType,
            Status = QueueConstants.Waiting,
            Appointment = new Appointment { Id = appointmentId, Patient = new Patient { FullName = $"Patient {appointmentId}" } }
        };

        private static QueueEntry Paused(long appointmentId)
        {
            var entry = Waiting(appointmentId);
            entry.Status = QueueConstants.Paused;
            return entry;
        }

        // UTCID01 (N): only the patients not at imaging (examination entry not PAUSED) are listed
        [Fact]
        public async Task GetAsync_ShouldLeaveOutPatientsAtImaging()
        {
            var room = await _service.GetAsync(DoctorUserId);

            room.Queue.Select(x => x.AppointmentId).Should().Equal(2, 3);
        }
    }

    // IWIT10 / IWIT12 / ISIT16: the technician's queue rows and actions
    [Trait("Tab", "OZ-IMG-07")]
    public class ImagingTechnicianQueueTests
    {
        private const long AppointmentId = 500;
        private readonly Mock<IImagingRequestRepository> _repo = new();
        private readonly Mock<IStaffRepository> _staff = new();
        private readonly Mock<IQueueService> _queue = new();
        private readonly ImagingRequestService _service;
        private readonly ImagingRequest _retake;

        public ImagingTechnicianQueueTests()
        {
            _service = new ImagingRequestService(_repo.Object, _staff.Object, queueService: _queue.Object);
            _retake = new ImagingRequest
            {
                Id = 12,
                ExaminationId = 10,
                ImagingType = ImagingRequestConstants.Panoramic,
                RequestStatus = ImagingRequestConstants.Pending,
                RetakeOfRequestId = 11,
                Notes = string.Format(ImagingRequestConstants.RetakeNotePrefix, 11, "Film bị mờ: chụp lại"),
                CreatedAt = DateTimeOffset.Now,
                Examination = new Examination { Id = 10, AppointmentId = AppointmentId, PatientId = 3, Patient = new Patient { Id = 3, FullName = "Lan" } }
            };
            _repo.Setup(r => r.GetQueueAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<ImagingRequest> { _retake });
            _repo.Setup(r => r.GetByIdAsync(12, It.IsAny<CancellationToken>())).ReturnsAsync(_retake);
            _queue.Setup(q => q.GetQueueEntriesAsync(QueueConstants.ImagingType, null, true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntryResponse> { new() { Id = 1, AppointmentId = AppointmentId, Status = QueueConstants.Called, SkipCount = 1 } });
        }

        // UTCID01 (N): the row tells the retake reason, where the patient is in the imaging queue and the missed calls
        [Fact]
        public async Task GetQueueAsync_ShouldShowRetakeReasonAndQueueState()
        {
            var row = (await _service.GetQueueAsync()).Single();

            row.RetakeReason.Should().Be("Film bị mờ: chụp lại");
            row.AppointmentId.Should().Be(AppointmentId);
            row.QueueStatus.Should().Be(QueueConstants.Called);
            row.SkipCount.Should().Be(1);
        }

        // UTCID02 (N): "Gọi vào chụp" calls the visit of the request
        [Fact]
        public async Task CallPatientAsync_ShouldCallVisitOfRequest()
        {
            await _service.CallPatientAsync(12);

            _queue.Verify(q => q.CallAppointmentAsync(AppointmentId, QueueConstants.ImagingType, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID03 (N): "Vắng mặt" moves the visit of the request back
        [Fact]
        public async Task MarkAbsentAsync_ShouldSkipVisitOfRequest()
        {
            await _service.MarkAbsentAsync(12);

            _queue.Verify(q => q.SkipAppointmentAsync(AppointmentId, QueueConstants.ImagingType, It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID04 (A): a request already closed cannot be called
        [Fact]
        public async Task CallPatientAsync_ShouldThrow_WhenRequestClosed()
        {
            _retake.RequestStatus = ImagingRequestConstants.Completed;

            var act = () => _service.CallPatientAsync(12);

            await act.Should().ThrowAsync<BadRequestException>();
            _queue.Verify(q => q.CallAppointmentAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID05 (N): receiving the requests puts the patient's imaging queue entries IN_PROGRESS
        [Fact]
        public async Task ReceiveAsync_ShouldStartImagingQueueOfVisit()
        {
            _staff.Setup(s => s.GetByUserIdAsync("tech")).ReturnsAsync(new StaffProfile { Id = 8, UserId = "tech" });
            _repo.Setup(r => r.GetTrackedByIdsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<ImagingRequest> { _retake });

            // "Có mặt" done: the patient is in the imaging room
            _queue.Setup(q => q.IsInRoomAsync(AppointmentId, QueueConstants.ImagingType, It.IsAny<CancellationToken>())).ReturnsAsync(true);

            await _service.ReceiveAsync("tech", new ReceiveImagingRequests { RequestIds = new List<long> { 12 } });

            _retake.RequestStatus.Should().Be(ImagingRequestConstants.InProgress);
            _queue.Verify(q => q.StartAppointmentAsync(AppointmentId, QueueConstants.ImagingType, It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID06 (A): "Bắt đầu" before "Có mặt": a patient only called is not taken in
        [Fact]
        public async Task ReceiveAsync_ShouldThrow_WhenPatientNotMarkedPresent()
        {
            _staff.Setup(s => s.GetByUserIdAsync("tech")).ReturnsAsync(new StaffProfile { Id = 8, UserId = "tech" });
            _repo.Setup(r => r.GetTrackedByIdsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<ImagingRequest> { _retake });
            _queue.Setup(q => q.IsInRoomAsync(AppointmentId, QueueConstants.ImagingType, It.IsAny<CancellationToken>())).ReturnsAsync(false);

            var act = () => _service.ReceiveAsync("tech", new ReceiveImagingRequests { RequestIds = new List<long> { 12 } });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.AttendBeforeStart);
            _retake.RequestStatus.Should().Be(ImagingRequestConstants.Pending);
            _queue.Verify(q => q.StartAppointmentAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID07 (N): "Có mặt" marks the visit of the request present in the imaging room
        [Fact]
        public async Task MarkPresentAsync_ShouldAttendVisitOfRequest()
        {
            await _service.MarkPresentAsync(12);

            _queue.Verify(q => q.AttendAppointmentAsync(AppointmentId, QueueConstants.ImagingType, It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID08 (N): "Gọi vào chụp" records the technician who called (one patient at a time per technician)
        [Fact]
        public async Task CallPatientAsync_ShouldPassTechnician()
        {
            await _service.CallPatientAsync(12, "tech");

            _queue.Verify(q => q.CallAppointmentAsync(AppointmentId, QueueConstants.ImagingType, "tech", It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
