using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using System;
using System.Threading.Tasks;
using Xunit;

namespace OZE.UnitTest.Services.WorkShifts
{
    // OZ-WS-03 GetWorkShiftById
    [Trait("Tab", "OZ-WS-03")]
    public class GetWorkShiftByIdTests : WorkShiftTestBase
    {
        // OZ-WS-03 GetWorkShiftById UTC023
        // [UTC023] Type: Normal
        // Pre-conditions: Can connect with server
        //   Shift 100 has a room
        // Input: Id=100
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetWorkShiftByIdAsync_ShouldReturnShift_WhenShiftExistsWithRoom()
        {
            // Arrange
            const long shiftId = 100;
            var sampleSchedule = CreateSampleSchedule(shiftId);

            _workShiftRepositoryMock
                .Setup(r => r.GetByIdAsync(shiftId))
                .ReturnsAsync(sampleSchedule);

            // Act
            var result = await _service.GetWorkShiftByIdAsync(shiftId);

            // Assert
            result.Should().NotBeNull();
            result.Id.Should().Be(shiftId);
            result.StaffUserId.Should().Be(ValidStaffUserId);
            result.StaffName.Should().Be("Bs. Nguyen Van A");
            result.RoomId.Should().Be(ValidRoomId);
            result.RoomName.Should().Be(ValidRoomName);
            result.ScheduleDate.Should().Be(sampleSchedule.ScheduleDate);
            result.ShiftStart.Should().Be(sampleSchedule.ShiftStart);
            result.ShiftEnd.Should().Be(sampleSchedule.ShiftEnd);
            result.Assignment.Should().Be(sampleSchedule.Assignment);
            result.Notes.Should().Be(sampleSchedule.Notes);
            result.CreatedAt.Should().Be(sampleSchedule.CreatedAt);

            _workShiftRepositoryMock.Verify(r => r.GetByIdAsync(shiftId), Times.Once);
        }

        // OZ-WS-03 GetWorkShiftById UTC024
        // [UTC024] Type: Normal
        // Pre-conditions: Can connect with server
        //   Shift 101 has no room
        // Input: Id=101
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetWorkShiftByIdAsync_ShouldReturnShift_WhenShiftExistsWithoutRoom()
        {
            // Arrange
            const long shiftId = 101;
            var staff = CreateSampleStaff();
            var scheduleWithoutRoom = new StaffSchedule
            {
                Id = shiftId,
                StaffProfileId = staff.Id,
                StaffProfile = staff,
                RoomId = null,
                Room = null,
                ScheduleDate = TomorrowDate,
                ShiftStart = new TimeOnly(13, 0),
                ShiftEnd = new TimeOnly(17, 0),
                Assignment = "Truc tong dai ho tro",
                Notes = "Khong can phong",
                IsPresent = null,
                CreatedAt = DateTimeOffset.UtcNow
            };

            _workShiftRepositoryMock
                .Setup(r => r.GetByIdAsync(shiftId))
                .ReturnsAsync(scheduleWithoutRoom);

            // Act
            var result = await _service.GetWorkShiftByIdAsync(shiftId);

            // Assert
            result.Should().NotBeNull();
            result.Id.Should().Be(shiftId);
            result.RoomId.Should().BeNull();
            result.RoomName.Should().BeNull();
            result.StaffUserId.Should().Be(ValidStaffUserId);
            result.Assignment.Should().Be("Truc tong dai ho tro");
            result.Notes.Should().Be("Khong can phong");
        }

        // OZ-WS-03 GetWorkShiftById UTC025
        // [UTC025] Type: Normal
        // Pre-conditions: Can connect with server
        //   Shift 102, staff was present
        // Input: Id=102
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetWorkShiftByIdAsync_ShouldReturnShift_WithCompletedAttendanceDetails()
        {
            // Arrange
            const long shiftId = 102;
            var sampleSchedule = CreateSampleSchedule(shiftId);
            sampleSchedule.IsPresent = true;
            sampleSchedule.AbsenceReason = null;
            sampleSchedule.ActualStartTime = new TimeOnly(7, 50);
            sampleSchedule.ActualEndTime = new TimeOnly(12, 10);

            _workShiftRepositoryMock
                .Setup(r => r.GetByIdAsync(shiftId))
                .ReturnsAsync(sampleSchedule);

            // Act
            var result = await _service.GetWorkShiftByIdAsync(shiftId);

            // Assert
            result.Should().NotBeNull();
            result.IsPresent.Should().BeTrue();
            result.AbsenceReason.Should().BeNull();
            result.ActualStartTime.Should().Be(new TimeOnly(7, 50));
            result.ActualEndTime.Should().Be(new TimeOnly(12, 10));
        }

        // OZ-WS-03 GetWorkShiftById UTC026
        // [UTC026] Type: Normal
        // Pre-conditions: Can connect with server
        //   Shift 103, staff was absent
        // Input: Id=103
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetWorkShiftByIdAsync_ShouldReturnShift_WithAbsenceDetails()
        {
            // Arrange
            const long shiftId = 103;
            var sampleSchedule = CreateSampleSchedule(shiftId);
            sampleSchedule.IsPresent = false;
            sampleSchedule.AbsenceReason = "Nghi phep dot xuat vi ly do suc khoe";
            sampleSchedule.ActualStartTime = null;
            sampleSchedule.ActualEndTime = null;

            _workShiftRepositoryMock
                .Setup(r => r.GetByIdAsync(shiftId))
                .ReturnsAsync(sampleSchedule);

            // Act
            var result = await _service.GetWorkShiftByIdAsync(shiftId);

            // Assert
            result.Should().NotBeNull();
            result.IsPresent.Should().BeFalse();
            result.AbsenceReason.Should().Be("Nghi phep dot xuat vi ly do suc khoe");
            result.ActualStartTime.Should().BeNull();
            result.ActualEndTime.Should().BeNull();
        }

        // OZ-WS-03 GetWorkShiftById UTC027
        // [UTC027] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Shift 99999 does not exist
        // Input: Id=99999
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Work shift not found"
        [Fact]
        public async Task GetWorkShiftByIdAsync_ShouldThrowNotFoundException_WhenShiftDoesNotExist()
        {
            // Arrange
            const long nonExistentId = 99999;

            _workShiftRepositoryMock
                .Setup(r => r.GetByIdAsync(nonExistentId))
                .ReturnsAsync((StaffSchedule?)null);

            // Act
            var act = () => _service.GetWorkShiftByIdAsync(nonExistentId);

            // Assert
            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.WorkShiftNotFound);
            _workShiftRepositoryMock.Verify(r => r.GetByIdAsync(nonExistentId), Times.Once);
        }
    }
}
