using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.WorkShifts
{
    // Overlapping shifts are allowed up to Room.SlotCount
    // OZ-WS-09 RoomCapacity
    [Trait("Tab", "OZ-WS-09")]
    public class RoomCapacityWorkShiftTests : WorkShiftTestBase
    {
        // OZ-WS-09 RoomCapacity UTC065
        // [UTC065] Type: Normal
        // Pre-conditions: Can connect with server
        //   Room has 2 slots, 1 is used
        // Input: StaffUserId="staff-user-1"
        //   ScheduleDate=31/10/2026
        //   ShiftStart="08:00"
        //   ShiftEnd="12:00"
        //   RoomId=5
        //   Assignment="Kham rang tong quat"
        //   Note="Truc ca sang"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateWorkShiftAsync_ShouldAllowSecondOverlap_WhenRoomHasTwoSlots()
        {
            SetupValidStaffAndRoom();
            _roomRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(CreateSampleRoom(slotCount: 2));
            _workShiftRepositoryMock
                .Setup(r => r.CountRoomOverlapsAsync(ValidRoomId, It.IsAny<DateOnly>(), It.IsAny<TimeOnly>(), It.IsAny<TimeOnly>(), null))
                .ReturnsAsync(1);

            var result = await _service.CreateWorkShipAsync(CreateValidRequest());

            result.Should().NotBeNull();
            _workShiftRepositoryMock.Verify(r => r.AddAsync(It.IsAny<StaffSchedule>()), Times.Once);
        }

        // OZ-WS-09 RoomCapacity UTC066
        // [UTC066] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Room has 2 slots, both used
        // Input: StaffUserId="staff-user-1"
        //   ScheduleDate=31/10/2026
        //   ShiftStart="08:00"
        //   ShiftEnd="12:00"
        //   RoomId=5
        //   Assignment="Kham rang tong quat"
        //   Note="Truc ca sang"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This room is already used by another shift at that time"
        [Fact]
        public async Task CreateWorkShiftAsync_ShouldReject_WhenOverlapsReachSlotCount()
        {
            SetupValidStaffAndRoom();
            _roomRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(CreateSampleRoom(slotCount: 2));
            _workShiftRepositoryMock
                .Setup(r => r.CountRoomOverlapsAsync(ValidRoomId, It.IsAny<DateOnly>(), It.IsAny<TimeOnly>(), It.IsAny<TimeOnly>(), null))
                .ReturnsAsync(2);

            var act = () => _service.CreateWorkShipAsync(CreateValidRequest());

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.RoomOverlap);
        }

        // OZ-WS-09 RoomCapacity UTC067
        // [UTC067] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Room has 1 slot, already used
        // Input: StaffUserId="staff-user-1"
        //   ScheduleDate=31/10/2026
        //   ShiftStart="08:00"
        //   ShiftEnd="12:00"
        //   RoomId=5
        //   Assignment="Kham rang tong quat"
        //   Note="Truc ca sang"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This room is already used by another shift at that time"
        [Fact]
        public async Task CreateWorkShiftAsync_ShouldRejectSecondOverlap_WhenRoomHasOneSlot()
        {
            SetupValidStaffAndRoom();
            _roomRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(CreateSampleRoom(slotCount: 1));
            _workShiftRepositoryMock
                .Setup(r => r.CountRoomOverlapsAsync(ValidRoomId, It.IsAny<DateOnly>(), It.IsAny<TimeOnly>(), It.IsAny<TimeOnly>(), null))
                .ReturnsAsync(1);

            var act = () => _service.CreateWorkShipAsync(CreateValidRequest());

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.RoomOverlap);
        }
    }
}
