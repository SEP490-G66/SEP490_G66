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
        [Fact]
        public async Task CallAsync_ShouldThrow_WhenEntryNotFound()
        {
            var act = () => _service.CallAsync(999);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.EntryNotFound);
        }

        // A doctor cannot call another doctor's patient
        // OZ-Q-03 CallQueueEntry UTC016
        [Fact]
        public async Task CallAsync_ShouldThrow_WhenPatientOfAnotherDoctor()
        {
            Entry(QueueConstants.Waiting, assignedTo: 99);

            var act = () => _service.CallAsync(EntryId, doctorUserId: DoctorUserId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.NotYourPatientToCall);
        }

        // A doctor off shift cannot call a new patient
        // OZ-Q-03 CallQueueEntry UTC017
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
        [Fact]
        public async Task CallAsync_ShouldThrow_WhenNumberFromYesterday()
        {
            Entry(QueueConstants.Waiting, createdAt: DateTimeOffset.Now.AddDays(-1));

            var act = () => _service.CallAsync(EntryId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.NotInTodayQueue);
        }

        // Only a waiting number can be called
        // OZ-Q-03 CallQueueEntry UTC019
        [Fact]
        public async Task CallAsync_ShouldThrow_WhenAlreadyCalled()
        {
            Entry(QueueConstants.Called);

            var act = () => _service.CallAsync(EntryId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.OnlyWaitingCanBeCalled);
        }
    }

    // SkipQueueEntry
    [Trait("Tab", "OZ-Q-04")]
    public class SkipQueueNumberTests : QueueNumberTestBase
    {
        // A called patient who did not come in is SKIPPED (end of the queue), one more missed call
        // OZ-Q-04 SkipQueueEntry UTC020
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
        [Fact]
        public async Task SkipAsync_ShouldThrow_WhenStillWaiting()
        {
            Entry(QueueConstants.Waiting);

            var act = () => _service.SkipAsync(EntryId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.OnlyCalledCanBeSkipped);
        }

        // A doctor cannot skip another doctor's patient
        // OZ-Q-04 SkipQueueEntry UTC022
        [Fact]
        public async Task SkipAsync_ShouldThrow_WhenPatientOfAnotherDoctor()
        {
            Entry(QueueConstants.Called, assignedTo: 99);

            var act = () => _service.SkipAsync(EntryId, DoctorUserId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.NotYourPatient);
        }
    }
}
