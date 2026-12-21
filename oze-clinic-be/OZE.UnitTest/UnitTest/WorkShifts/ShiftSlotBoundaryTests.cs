using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace OZE.UnitTest.Services.WorkShifts
{
    // OZ-WS-08 ShiftSlotBoundary
    [Trait("Tab", "OZ-WS-08")]
    public class ShiftSlotBoundaryTests : WorkShiftTestBase
    {
        private const long ShiftId = 1;

        private void SetupSlotMinutes(string? value) =>
            _workShiftRepositoryMock.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.SlotDurationMinutes)).ReturnsAsync(value);

        private CreateWorkShiftRequest CreateRequest(TimeOnly start, TimeOnly end)
        {
            var request = CreateValidRequest();
            request.ShiftStart = start;
            request.ShiftEnd = end;
            return request;
        }

        // OZ-WS-08 ShiftSlotBoundary UTC060
        // [UTC060] Type: Normal
        // Pre-conditions: Can connect with server
        //   Slot is 30 minutes
        // Input: StaffUserId="staff-user-1"
        //   ScheduleDate=31/10/2026
        //   ShiftStart="08:30"
        //   ShiftEnd="12:00"
        //   RoomId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateWorkShipAsync_ShouldCreate_WhenStartOnSlotBoundary()
        {
            SetupValidStaffAndRoom();
            SetupSlotMinutes("30");

            var result = await _service.CreateWorkShipAsync(CreateRequest(new TimeOnly(8, 30), new TimeOnly(12, 0)));

            result.ShiftStart.Should().Be(new TimeOnly(8, 30));
            _workShiftRepositoryMock.Verify(r => r.AddAsync(It.IsAny<StaffSchedule>()), Times.Once);
        }

        // OZ-WS-08 ShiftSlotBoundary UTC061
        // [UTC061] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Slot is 30 minutes
        // Input: StaffUserId="staff-user-1"
        //   ScheduleDate=31/10/2026
        //   ShiftStart="08:15"
        //   ShiftEnd="12:00"
        //   RoomId=5
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Shift start time must fall on a booking slot boundary"
        [Fact]
        public async Task CreateWorkShipAsync_ShouldThrow_WhenStartOffSlotBoundary()
        {
            SetupValidStaffAndRoom();
            SetupSlotMinutes("30");

            var act = () => _service.CreateWorkShipAsync(CreateRequest(new TimeOnly(8, 15), new TimeOnly(12, 0)));

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.ShiftStartOffSlot);
            _workShiftRepositoryMock.Verify(r => r.AddAsync(It.IsAny<StaffSchedule>()), Times.Never);
        }

        // OZ-WS-08 ShiftSlotBoundary UTC062
        // [UTC062] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Slot is 15 minutes
        // Input: StaffUserId="staff-user-1"
        //   ScheduleDate=31/10/2026
        //   ShiftStart="08:15"
        //   ShiftEnd="12:00"
        //   RoomId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateWorkShipAsync_ShouldCreate_WhenSlotIsFifteenMinutes()
        {
            SetupValidStaffAndRoom();
            SetupSlotMinutes("15");

            var result = await _service.CreateWorkShipAsync(CreateRequest(new TimeOnly(8, 15), new TimeOnly(12, 0)));

            result.ShiftStart.Should().Be(new TimeOnly(8, 15));
        }

        // OZ-WS-08 ShiftSlotBoundary UTC063
        // [UTC063] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Slot setting is empty, "abc" or "0"
        // Input: StaffUserId="staff-user-1"
        //   ScheduleDate=31/10/2026
        //   ShiftStart="08:15"
        //   ShiftEnd="12:00"
        //   RoomId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateWorkShipAsync_ShouldSkipCheck_WhenSettingMissing()
        {
            SetupValidStaffAndRoom();

            foreach (var value in new string?[] { null, "", "abc", "0" })
            {
                SetupSlotMinutes(value);

                var result = await _service.CreateWorkShipAsync(CreateRequest(new TimeOnly(8, 15), new TimeOnly(12, 0)));

                result.ShiftStart.Should().Be(new TimeOnly(8, 15));
            }
        }

        // OZ-WS-08 ShiftSlotBoundary UTC064
        // [UTC064] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Slot is 30 minutes
        //   Shift 1 starts at 08:15
        // Input: Id=1
        //   StaffUserId="staff-user-1"
        //   ScheduleDate=31/10/2026
        //   ShiftStart="08:15"
        //   ShiftEnd="12:00"
        //   RoomId=5
        //   Note="Doi phan cong"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldAllowEdit_WhenOffBoundaryStartIsUnchanged()
        {
            var shift = CreateSampleSchedule(id: ShiftId);
            shift.ShiftStart = new TimeOnly(8, 15);
            _workShiftRepositoryMock.Setup(r => r.GetByIdAsync(ShiftId)).ReturnsAsync(shift);
            SetupValidStaffAndRoom();
            SetupSlotMinutes("30");

            var result = await _service.UpdateWorkShiftAsync(ShiftId, UpdateRequest(shift.ScheduleDate, new TimeOnly(8, 15)));

            result.Notes.Should().Be("Doi phan cong");
            _workShiftRepositoryMock.Verify(r => r.Update(shift), Times.Once);
        }

        private static UpdateWorkShiftRequest UpdateRequest(DateOnly date, TimeOnly start) => new()
        {
            StaffUserId = ValidStaffUserId,
            ScheduleDate = date,
            ShiftStart = start,
            ShiftEnd = new TimeOnly(12, 0),
            RoomId = ValidRoomId,
            Assignment = "Kham rang tong quat",
            Note = "Doi phan cong"
        };
    }
}
