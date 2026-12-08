using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Queue
{
    [Trait("Tab", "OZ-Q-UNIT")]
    public class QueueUnitAssignmentTests
    {
        private readonly Mock<IQueueRepository> _queueRepo = new();
        private readonly Mock<IRoomUnitRepository> _roomUnitRepo = new();
        private readonly QueueService _service;

        public QueueUnitAssignmentTests()
        {
            _service = new QueueService(_queueRepo.Object, _roomUnitRepo.Object, Mock.Of<ILogger<QueueService>>());
            _queueRepo.Setup(r => r.TryMarkCalledAsync(It.IsAny<long>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
        }

        private QueueEntry WaitingEntry(int? roomId = 5) => new()
        {
            Id = 11,
            AppointmentId = 100,
            QueueType = QueueConstants.ImagingType,
            RoomId = roomId,
            Status = QueueConstants.Waiting,
            QueueNumber = 1,
            CreatedAt = ClinicClock.UtcNow,
            Appointment = new Appointment { Id = 100, Patient = new Patient { FullName = "Nguyen A" } }
        };

        [Fact]
        public async Task CallAsync_ShouldAutoAssignFreeActiveUnit_WhenRoomHasUnits()
        {
            var entry = WaitingEntry();
            var unit = new RoomUnit { Id = 7, RoomId = 5, Code = "R5-M1", Name = "May 1", Status = RoomUnitConstants.ActiveStatus, UnitKind = RoomUnitConstants.MachineKind };
            _queueRepo.Setup(r => r.GetByIdAsync(11, It.IsAny<CancellationToken>())).ReturnsAsync(entry);
            _roomUnitRepo.Setup(r => r.CountActiveAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(2);
            _roomUnitRepo.Setup(r => r.FindFirstFreeActiveAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(unit);
            _roomUnitRepo.Setup(r => r.GetByIdAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(unit);

            var result = await _service.CallAsync(11, roomId: 5);

            result.RoomUnitId.Should().Be(7);
            result.RoomUnitCode.Should().Be("R5-M1");
            _queueRepo.Verify(r => r.TryMarkCalledAsync(11, 5, 7, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CallAsync_ShouldRejectExplicitUnit_WhenOccupied()
        {
            var entry = WaitingEntry();
            var unit = new RoomUnit { Id = 7, RoomId = 5, Code = "R5-M1", Name = "May 1", Status = RoomUnitConstants.ActiveStatus, UnitKind = RoomUnitConstants.MachineKind };
            _queueRepo.Setup(r => r.GetByIdAsync(11, It.IsAny<CancellationToken>())).ReturnsAsync(entry);
            _roomUnitRepo.Setup(r => r.GetByIdAsync(5, 7, It.IsAny<CancellationToken>())).ReturnsAsync(unit);
            _roomUnitRepo.Setup(r => r.IsUnitInUseAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var act = () => _service.CallAsync(11, roomId: 5, unitId: 7);

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.RoomUnitMessage.UnitOccupied);
        }

        [Fact]
        public async Task UpdateStatusAsync_ShouldClearRoomUnit_WhenCompleted()
        {
            var entry = WaitingEntry();
            entry.Status = QueueConstants.InProgress;
            entry.RoomUnitId = 7;
            _queueRepo.Setup(r => r.GetActiveByAppointmentAndTypeAsync(100, QueueConstants.ImagingType, It.IsAny<CancellationToken>()))
                .ReturnsAsync(entry);

            var result = await _service.UpdateStatusAsync(100, QueueConstants.ImagingType, QueueConstants.Completed);

            result!.RoomUnitId.Should().BeNull();
            _queueRepo.Verify(r => r.UpdateAsync(It.Is<QueueEntry>(e => e.RoomUnitId == null), It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
