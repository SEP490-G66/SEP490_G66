using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Queue
{
    // Shared setup for calling and skipping one queue number
    public abstract class QueueNumberTestBase
    {
        protected const long EntryId = 30;
        protected const string DoctorUserId = "doctor-user-1";
        protected const int DoctorId = 10;
        protected readonly Mock<IQueueRepository> _queueRepo = new();
        protected readonly QueueService _service;

        protected QueueNumberTestBase()
        {
            var roomRepo = new Mock<IRoomRepository>();
            roomRepo.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((int id, CancellationToken _) => new Room { Id = id, RoomName = "Room", SlotCount = 2, Status = RoomConstants.ActiveStatus });
            roomRepo.Setup(r => r.CountOccupiedAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(0);
            _service = new QueueService(_queueRepo.Object, roomRepo.Object, new Mock<ILogger<QueueService>>().Object);
            _queueRepo.Setup(r => r.GetStaffProfileIdByUserIdAsync(DoctorUserId, It.IsAny<CancellationToken>())).ReturnsAsync(DoctorId);
            _queueRepo.Setup(r => r.TryMarkCalledAsync(EntryId, It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
            _queueRepo.Setup(r => r.TryMoveBackAsync(EntryId, It.IsAny<bool>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        }

        protected QueueEntry Entry(string status, int assignedTo = DoctorId, DateTimeOffset? createdAt = null)
        {
            var entry = new QueueEntry
            {
                Id = EntryId,
                AppointmentId = 300,
                QueueType = QueueConstants.ExaminationType,
                AssignedStaffId = assignedTo,
                Status = status,
                QueueNumber = 5,
                CreatedAt = createdAt ?? DateTimeOffset.Now,
                Appointment = new Appointment { Id = 300, Patient = new Patient { FullName = "Nguyen Van An", PatientCode = "BN300" } }
            };
            _queueRepo.Setup(r => r.GetByIdAsync(EntryId, It.IsAny<CancellationToken>())).ReturnsAsync(entry);
            return entry;
        }
    }

    // CallQueueEntry
    [Trait("Tab", "OZ-Q-03")]
    public class CallQueueNumberTests : QueueNumberTestBase
    {
        // The doctor on shift calls their own waiting patient into room 3
        // OZ-Q-03 CallQueueEntry UTC014
        // [UTC014] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is on shift now
        //   Queue number 30 is this doctor's patient and is waiting
        // Input: QueueEntryId=30
        //   RoomId=3
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CallAsync_ShouldMarkCalled_WhenOwnWaitingPatient()
        {
            Entry(QueueConstants.Waiting);
            _queueRepo.Setup(r => r.IsOffDutyAsync(DoctorId, It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

            var result = await _service.CallAsync(EntryId, roomId: 3, doctorUserId: DoctorUserId);

            result.Status.Should().Be(QueueConstants.Called);
            result.RoomId.Should().Be(3);
            result.CalledAt.Should().NotBeNull();
        }

        // The number does not exist
        // OZ-Q-03 CallQueueEntry UTC015
        // [UTC015] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Queue number 999 does not exist
        // Input: QueueEntryId=999
        //   RoomId=null
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Queue number not found"
        [Fact]
        public async Task CallAsync_ShouldThrow_WhenEntryNotFound()
        {
            var act = () => _service.CallAsync(999);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.EntryNotFound);
        }

        // A doctor cannot call another doctor's patient
        // OZ-Q-03 CallQueueEntry UTC016
        // [UTC016] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Queue number 30 is another doctor's patient
        // Input: QueueEntryId=30
        //   RoomId=null
        // Expected: Return: F
        //   Exception: ForbiddenException
        //   Log Message: "You can only call your own patients"
        [Fact]
        public async Task CallAsync_ShouldThrow_WhenPatientOfAnotherDoctor()
        {
            Entry(QueueConstants.Waiting, assignedTo: 99);

            var act = () => _service.CallAsync(EntryId, doctorUserId: DoctorUserId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.NotYourPatientToCall);
        }

        // A doctor off shift cannot call a new patient
        // OZ-Q-03 CallQueueEntry UTC017
        // [UTC017] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Queue number 30 is this doctor's patient and is waiting
        //   This doctor is not on shift now
        // Input: QueueEntryId=30
        //   RoomId=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "You are not on a shift now. Start your shift to call new patients; only patients you have already examined can still be called"
        [Fact]
        public async Task CallAsync_ShouldThrow_WhenDoctorOffShift()
        {
            Entry(QueueConstants.Waiting);
            _queueRepo.Setup(r => r.IsOffDutyAsync(DoctorId, It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var act = () => _service.CallAsync(EntryId, doctorUserId: DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.DoctorNotOnShift);
        }

        // A number of yesterday is not in today's queue
        // OZ-Q-03 CallQueueEntry UTC018
        // [UTC018] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Queue number 30 is from yesterday
        // Input: QueueEntryId=30
        //   RoomId=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This number is not in today's queue"
        [Fact]
        public async Task CallAsync_ShouldThrow_WhenNumberFromYesterday()
        {
            Entry(QueueConstants.Waiting, createdAt: DateTimeOffset.Now.AddDays(-1));

            var act = () => _service.CallAsync(EntryId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.NotInTodayQueue);
        }

        // Only a waiting number can be called
        // OZ-Q-03 CallQueueEntry UTC019
        // [UTC019] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Queue number 30 has already been called
        // Input: QueueEntryId=30
        //   RoomId=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Only a number that is waiting can be called"
        [Fact]
        public async Task CallAsync_ShouldThrow_WhenAlreadyCalled()
        {
            Entry(QueueConstants.Called);

            var act = () => _service.CallAsync(EntryId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.OnlyWaitingCanBeCalled);
        }
    }

    // CallQueueEntry out of order: another patient waits ahead of the chosen number
    [Trait("Tab", "OZ-Q-03")]
    public class CallQueueNumberOutOfOrderTests : QueueNumberTestBase
    {
        public CallQueueNumberOutOfOrderTests()
        {
            _queueRepo.Setup(r => r.IsOffDutyAsync(DoctorId, It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
            _queueRepo.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.CheckInLateMinutes, It.IsAny<CancellationToken>())).ReturnsAsync("15");
        }

        private static QueueEntry Other(long id, int number, string status, int priority = PriorityConstants.Normal, string queueType = QueueConstants.ExaminationType) =>
            new()
            {
                Id = id,
                AppointmentId = id * 10,
                QueueType = queueType,
                AssignedStaffId = DoctorId,
                Status = status,
                QueueNumber = number,
                Priority = priority,
                CreatedAt = DateTimeOffset.Now,
                Appointment = new Appointment { Id = id * 10, Priority = priority }
            };

        private void Line(string queueType, params QueueEntry[] entries) =>
            _queueRepo.Setup(r => r.GetActiveEntriesAsync(queueType, null, DoctorId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(entries.ToList());

#if !REPORT_TESTS
        // Number 3 waits ahead of the chosen number 5 (higher priority): the call is refused so the doctor is asked first
        // OZ-Q-03 CallQueueEntry UTC100
        [Fact]
        public async Task CallAsync_ShouldThrowOutOfOrder_WhenAnotherPatientWaitsAhead()
        {
            var entry = Entry(QueueConstants.Waiting);
            entry.Appointment.Priority = PriorityConstants.Normal;
            Line(QueueConstants.ExaminationType, Other(31, 3, QueueConstants.Waiting, PriorityConstants.High), entry);

            var act = () => _service.CallAsync(EntryId, doctorUserId: DoctorUserId);

            var error = (await act.Should().ThrowAsync<ConflictException>()).Which;
            error.Code.Should().Be(QueueConstants.CallOutOfOrderCode);
            error.Message.Should().Be(string.Format(ErrorConstants.QueueMessage.CalledOutOfOrder, "3", 5));
            _queueRepo.Verify(r => r.TryMarkCalledAsync(EntryId, It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        // The doctor confirmed: the chosen number is called although number 3 waits ahead
        // OZ-Q-03 CallQueueEntry UTC101
        [Fact]
        public async Task CallAsync_ShouldCall_WhenForcedOutOfOrder()
        {
            var entry = Entry(QueueConstants.Waiting);
            Line(QueueConstants.ExaminationType, Other(31, 3, QueueConstants.Waiting, PriorityConstants.High), entry);

            var result = await _service.CallAsync(EntryId, doctorUserId: DoctorUserId, force: true);

            result.Status.Should().Be(QueueConstants.Called);
            // Kept on the entry for the day: the board shows "gọi vượt số 3"
            result.CalledAheadOf.Should().Be("3");
            _queueRepo.Verify(r => r.SetCalledAheadOfAsync(It.Is<IReadOnlyCollection<long>>(ids => ids.Single() == EntryId), "3", It.IsAny<CancellationToken>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        // Only waiting patients are ahead: one at imaging (paused) does not hold the chosen number back
        // OZ-Q-03 CallQueueEntry UTC102
        [Fact]
        public async Task CallAsync_ShouldCall_WhenPatientAheadIsAtImaging()
        {
            var entry = Entry(QueueConstants.Waiting);
            Line(QueueConstants.ExaminationType, Other(31, 3, QueueConstants.Paused, PriorityConstants.High), entry);

            var result = await _service.CallAsync(EntryId, doctorUserId: DoctorUserId);

            result.Status.Should().Be(QueueConstants.Called);
        }
#endif

#if !REPORT_TESTS
        // Number 7 waits behind the chosen number 5: no question is asked
        // OZ-Q-03 CallQueueEntry UTC103
        [Fact]
        public async Task CallAsync_ShouldCall_WhenChosenNumberIsFirstInLine()
        {
            var entry = Entry(QueueConstants.Waiting);
            entry.Appointment.Priority = PriorityConstants.High;
            Line(QueueConstants.ExaminationType, entry, Other(31, 7, QueueConstants.Waiting));

            var result = await _service.CallAsync(EntryId, doctorUserId: DoctorUserId);

            result.Status.Should().Be(QueueConstants.Called);
            // Called in turn: nothing recorded
            result.CalledAheadOf.Should().BeNull();
            _queueRepo.Verify(r => r.SetCalledAheadOfAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        // Minor surgery queue (priority, missed calls, number): number 2 waits ahead of number 5
        // OZ-Q-03 CallQueueEntry UTC104
        [Fact]
        public async Task CallAsync_ShouldThrowOutOfOrder_WhenMinorSurgeryNumberWaitsAhead()
        {
            var entry = Entry(QueueConstants.Waiting);
            entry.QueueType = QueueConstants.MinorSurgeryType;
            Line(QueueConstants.MinorSurgeryType, Other(32, 2, QueueConstants.Skipped, queueType: QueueConstants.MinorSurgeryType), entry);

            var act = () => _service.CallAsync(EntryId, doctorUserId: DoctorUserId);

            (await act.Should().ThrowAsync<ConflictException>()).Which.Code.Should().Be(QueueConstants.CallOutOfOrderCode);
        }
#endif
    }

    // SkipQueueEntry
    [Trait("Tab", "OZ-Q-04")]
    public class SkipQueueNumberTests : QueueNumberTestBase
    {
        // A called patient who did not come in is SKIPPED (end of the queue), one more missed call
        // OZ-Q-04 SkipQueueEntry UTC020
        // [UTC020] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Queue number 30 is this doctor's patient
        //   It was called but the patient did not come in
        // Input: QueueEntryId=30
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task SkipAsync_ShouldMarkSkipped_WhenCalled()
        {
            Entry(QueueConstants.Called);

            var result = await _service.SkipAsync(EntryId, DoctorUserId);

            result.Status.Should().Be(QueueConstants.Skipped);
            result.SkipCount.Should().Be(1);
            _queueRepo.Verify(r => r.TryMoveBackAsync(EntryId, false, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // Only a called number can be skipped
        // OZ-Q-04 SkipQueueEntry UTC021
        // [UTC021] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Queue number 30 is still waiting (not called yet)
        // Input: QueueEntryId=30
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Only a number that has been called can be skipped"
        [Fact]
        public async Task SkipAsync_ShouldThrow_WhenStillWaiting()
        {
            Entry(QueueConstants.Waiting);

            var act = () => _service.SkipAsync(EntryId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.OnlyCalledCanBeSkipped);
        }

        // A doctor cannot skip another doctor's patient
        // OZ-Q-04 SkipQueueEntry UTC022
        // [UTC022] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Queue number 30 is another doctor's patient
        //   It has been called
        // Input: QueueEntryId=30
        // Expected: Return: F
        //   Exception: ForbiddenException
        //   Log Message: "You can only skip your own patients"
        [Fact]
        public async Task SkipAsync_ShouldThrow_WhenPatientOfAnotherDoctor()
        {
            Entry(QueueConstants.Called, assignedTo: 99);

            var act = () => _service.SkipAsync(EntryId, DoctorUserId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.NotYourPatient);
        }
    }
}
