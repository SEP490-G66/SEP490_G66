using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.WorkShifts
{
    // Overlapping shifts are allowed up to Active unit count (0 units → capacity 1)
    [Trait("Tab", "OZ-WS-ROOM-CAP")]
    public class RoomCapacityWorkShiftTests : WorkShiftTestBase
    {
        [Fact]
        public async Task CreateWorkShiftAsync_ShouldAllowSecondOverlap_WhenRoomHasTwoActiveUnits()
        {
            SetupValidStaffAndRoom();
            _roomUnitRepositoryMock
                .Setup(r => r.CountActiveAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(2);
            _workShiftRepositoryMock
                .Setup(r => r.CountRoomOverlapsAsync(ValidRoomId, It.IsAny<DateOnly>(), It.IsAny<TimeOnly>(), It.IsAny<TimeOnly>(), null))
                .ReturnsAsync(1);

            var result = await _service.CreateWorkShipAsync(CreateValidRequest());

            result.Should().NotBeNull();
            _workShiftRepositoryMock.Verify(r => r.AddAsync(It.IsAny<StaffSchedule>()), Times.Once);
        }

        [Fact]
        public async Task CreateWorkShiftAsync_ShouldReject_WhenOverlapsReachActiveUnitCount()
        {
            SetupValidStaffAndRoom();
            _roomUnitRepositoryMock
                .Setup(r => r.CountActiveAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(2);
            _workShiftRepositoryMock
                .Setup(r => r.CountRoomOverlapsAsync(ValidRoomId, It.IsAny<DateOnly>(), It.IsAny<TimeOnly>(), It.IsAny<TimeOnly>(), null))
                .ReturnsAsync(2);

            var act = () => _service.CreateWorkShipAsync(CreateValidRequest());

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.RoomOverlap);
        }

        [Fact]
        public async Task CreateWorkShiftAsync_ShouldTreatZeroUnitsAsCapacityOne()
        {
            SetupValidStaffAndRoom();
            _roomUnitRepositoryMock
                .Setup(r => r.CountActiveAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(0);
            _workShiftRepositoryMock
                .Setup(r => r.CountRoomOverlapsAsync(ValidRoomId, It.IsAny<DateOnly>(), It.IsAny<TimeOnly>(), It.IsAny<TimeOnly>(), null))
                .ReturnsAsync(1);

            var act = () => _service.CreateWorkShipAsync(CreateValidRequest());

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.RoomOverlap);
        }
    }
}
