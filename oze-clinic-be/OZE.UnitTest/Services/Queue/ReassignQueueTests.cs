using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Queue
{
    // OZ-Q-05 ReassignQueueEntry and IsDoctorOffDuty
    [Trait("Tab", "OZ-Q-05")]
    public class ReassignQueueTests
    {
        private const long AppointmentId = 100;

        private readonly Mock<IQueueRepository> _queueRepo = new();
        private readonly QueueService _service;

        public ReassignQueueTests()
        {
            _service = new QueueService(_queueRepo.Object, new Mock<IRoomRepository>().Object, new Mock<ILogger<QueueService>>().Object);
        }

        private QueueEntry ActiveEntry(string status)
        {
            var entry = new QueueEntry
            {
                Id = 30,
                AppointmentId = AppointmentId,
                QueueNumber = 7,
                QueueType = QueueConstants.ExaminationType,
                RoomId = 3,
                AssignedStaffId = 10,
                Status = status,
                CalledAt = status == QueueConstants.Called ? DateTimeOffset.UtcNow : null
            };
            _queueRepo.Setup(r => r.GetActiveByAppointmentAndTypeAsync(AppointmentId, QueueConstants.ExaminationType, It.IsAny<CancellationToken>()))
                .ReturnsAsync(entry);
            return entry;
        }

        // UTCID01 (N): a waiting patient moves to the new doctor and room and keeps the queue number
        [Fact]
        public async Task ReassignAsync_ShouldMoveWaitingEntry_AndKeepQueueNumber()
        {
            var entry = ActiveEntry(QueueConstants.Waiting);

            var result = await _service.ReassignAsync(AppointmentId, QueueConstants.ExaminationType, roomId: 4, assignedStaffId: 11);

            result.Should().BeSameAs(entry);
            entry.RoomId.Should().Be(4);
            entry.AssignedStaffId.Should().Be(11);
            entry.QueueNumber.Should().Be(7);
            entry.Status.Should().Be(QueueConstants.Waiting);
            _queueRepo.Verify(r => r.UpdateAsync(entry, It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (N): a patient already called by the doctor who left waits again for the new doctor
        [Fact]
        public async Task ReassignAsync_ShouldPutCalledEntryBackToWaiting()
        {
            var entry = ActiveEntry(QueueConstants.Called);

            await _service.ReassignAsync(AppointmentId, QueueConstants.ExaminationType, roomId: 4, assignedStaffId: 11);

            entry.Status.Should().Be(QueueConstants.Waiting);
            entry.CalledAt.Should().BeNull();
            entry.AssignedStaffId.Should().Be(11);
        }

        // UTCID03 (B): an examination already in progress keeps its status
        [Fact]
        public async Task ReassignAsync_ShouldKeepStatus_WhenInProgress()
        {
            var entry = ActiveEntry(QueueConstants.InProgress);

            await _service.ReassignAsync(AppointmentId, QueueConstants.ExaminationType, roomId: 4, assignedStaffId: 11);

            entry.Status.Should().Be(QueueConstants.InProgress);
        }

        // UTCID04 (B): the room and the doctor can be cleared
        [Fact]
        public async Task ReassignAsync_ShouldAllowEmptyRoomAndDoctor()
        {
            var entry = ActiveEntry(QueueConstants.Waiting);

            await _service.ReassignAsync(AppointmentId, QueueConstants.ExaminationType, roomId: null, assignedStaffId: null);

            entry.RoomId.Should().BeNull();
            entry.AssignedStaffId.Should().BeNull();
        }

        // UTCID05 (B): the appointment has no active queue entry, so nothing is changed
        [Fact]
        public async Task ReassignAsync_ShouldReturnNull_WhenNoActiveEntry()
        {
            _queueRepo.Setup(r => r.GetActiveByAppointmentAndTypeAsync(AppointmentId, QueueConstants.ExaminationType, It.IsAny<CancellationToken>()))
                .ReturnsAsync((QueueEntry?)null);

            var result = await _service.ReassignAsync(AppointmentId, QueueConstants.ExaminationType, roomId: 4, assignedStaffId: 11);

            result.Should().BeNull();
            _queueRepo.Verify(r => r.UpdateAsync(It.IsAny<QueueEntry>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID06 (N): the doctor is off shift today
        [Fact]
        public async Task IsDoctorOffDutyAsync_ShouldReturnTrue_WhenRepositoryReportsOffDuty()
        {
            _queueRepo.Setup(r => r.IsOffDutyAsync(10, DateOnly.FromDateTime(ClinicClock.Today), It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var result = await _service.IsDoctorOffDutyAsync(10);

            result.Should().BeTrue();
        }

        // UTCID07 (N): the doctor is on shift today
        [Fact]
        public async Task IsDoctorOffDutyAsync_ShouldReturnFalse_WhenRepositoryReportsOnDuty()
        {
            _queueRepo.Setup(r => r.IsOffDutyAsync(10, DateOnly.FromDateTime(ClinicClock.Today), It.IsAny<CancellationToken>())).ReturnsAsync(false);

            var result = await _service.IsDoctorOffDutyAsync(10);

            result.Should().BeFalse();
        }
    }
}
