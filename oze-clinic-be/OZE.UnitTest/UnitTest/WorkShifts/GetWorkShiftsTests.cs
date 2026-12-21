using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace OZE.UnitTest.Services.WorkShifts
{
    // OZ-WS-02 GetWorkShifts
    [Trait("Tab", "OZ-WS-02")]
    public class GetWorkShiftsTests : WorkShiftTestBase
    {
        // OZ-WS-02 GetWorkShifts UTC014
        // [UTC014] Type: Normal
        // Pre-conditions: Can connect with server
        //   Shifts exist this week
        // Input: FromDate=null
        //   ToDate=null
        //   StaffUserId=null
        //   RoomId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetWorkShiftsAsync_ShouldUseDefaultCurrentWeek_WhenFromDateAndToDateAreNull()
        {
            // Arrange
            var query = new WorkShiftQueryRequest
            {
                FromDate = null,
                ToDate = null
            };

            var expectedFromDate = StartOfCurrentWeek;
            var expectedToDate = expectedFromDate.AddDays(WorkShiftConstants.DaysInWeek - 1);

            var schedules = new List<StaffSchedule>
            {
                CreateSampleSchedule(1, expectedFromDate)
            };

            _workShiftRepositoryMock
                .Setup(r => r.GetAllAsync(expectedFromDate, expectedToDate, null, null))
                .ReturnsAsync(schedules);

            // Act
            var result = await _service.GetWorkShiftsAsync(query);

            // Assert
            result.Should().NotBeNull();
            result.Should().HaveCount(1);
            result[0].Id.Should().Be(1);
            _workShiftRepositoryMock.Verify(r => r.GetAllAsync(expectedFromDate, expectedToDate, null, null), Times.Once);
        }

        // OZ-WS-02 GetWorkShifts UTC015
        // [UTC015] Type: Normal
        // Pre-conditions: Can connect with server
        //   Shifts exist in the date range
        // Input: FromDate=01/11/2026
        //   ToDate=15/11/2026
        //   StaffUserId=null
        //   RoomId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetWorkShiftsAsync_ShouldFilterByCustomDateRange_WhenBothDatesProvided()
        {
            // Arrange
            var fromDate = TomorrowDate;
            var toDate = TomorrowDate.AddDays(14);
            var query = new WorkShiftQueryRequest
            {
                FromDate = fromDate,
                ToDate = toDate
            };

            var schedules = new List<StaffSchedule>
            {
                CreateSampleSchedule(1, fromDate),
                CreateSampleSchedule(2, toDate)
            };

            _workShiftRepositoryMock
                .Setup(r => r.GetAllAsync(fromDate, toDate, null, null))
                .ReturnsAsync(schedules);

            // Act
            var result = await _service.GetWorkShiftsAsync(query);

            // Assert
            result.Should().HaveCount(2);
            _workShiftRepositoryMock.Verify(r => r.GetAllAsync(fromDate, toDate, null, null), Times.Once);
        }

        // OZ-WS-02 GetWorkShifts UTC016
        // [UTC016] Type: Normal
        // Pre-conditions: Can connect with server
        //   Shifts exist this week
        // Input: FromDate=null
        //   ToDate=null
        //   StaffUserId="staff-user-1"
        //   RoomId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetWorkShiftsAsync_ShouldFilterByStaffUserId_WhenStaffUserIdProvided()
        {
            // Arrange
            var query = new WorkShiftQueryRequest
            {
                StaffUserId = ValidStaffUserId
            };

            var expectedFromDate = StartOfCurrentWeek;
            var expectedToDate = expectedFromDate.AddDays(WorkShiftConstants.DaysInWeek - 1);

            _workShiftRepositoryMock
                .Setup(r => r.GetAllAsync(expectedFromDate, expectedToDate, ValidStaffUserId, null))
                .ReturnsAsync(new List<StaffSchedule> { CreateSampleSchedule(1) });

            // Act
            var result = await _service.GetWorkShiftsAsync(query);

            // Assert
            result.Should().HaveCount(1);
            result[0].StaffUserId.Should().Be(ValidStaffUserId);
            _workShiftRepositoryMock.Verify(r => r.GetAllAsync(expectedFromDate, expectedToDate, ValidStaffUserId, null), Times.Once);
        }

        // OZ-WS-02 GetWorkShifts UTC017
        // [UTC017] Type: Normal
        // Pre-conditions: Can connect with server
        //   Shifts exist this week
        // Input: FromDate=null
        //   ToDate=null
        //   StaffUserId=null
        //   RoomId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetWorkShiftsAsync_ShouldFilterByRoomId_WhenRoomIdProvided()
        {
            // Arrange
            var query = new WorkShiftQueryRequest
            {
                RoomId = ValidRoomId
            };

            var expectedFromDate = StartOfCurrentWeek;
            var expectedToDate = expectedFromDate.AddDays(WorkShiftConstants.DaysInWeek - 1);

            _workShiftRepositoryMock
                .Setup(r => r.GetAllAsync(expectedFromDate, expectedToDate, null, ValidRoomId))
                .ReturnsAsync(new List<StaffSchedule> { CreateSampleSchedule(1) });

            // Act
            var result = await _service.GetWorkShiftsAsync(query);

            // Assert
            result.Should().HaveCount(1);
            result[0].RoomId.Should().Be(ValidRoomId);
            _workShiftRepositoryMock.Verify(r => r.GetAllAsync(expectedFromDate, expectedToDate, null, ValidRoomId), Times.Once);
        }

        // OZ-WS-02 GetWorkShifts UTC018
        // [UTC018] Type: Normal
        // Pre-conditions: Can connect with server
        //   Shifts exist in the date range
        // Input: FromDate=01/11/2026
        //   ToDate=04/11/2026
        //   StaffUserId="staff-user-1"
        //   RoomId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetWorkShiftsAsync_ShouldFilterByAllCriteria_WhenAllFiltersProvided()
        {
            // Arrange
            var fromDate = TomorrowDate;
            var toDate = TomorrowDate.AddDays(3);
            var query = new WorkShiftQueryRequest
            {
                FromDate = fromDate,
                ToDate = toDate,
                StaffUserId = ValidStaffUserId,
                RoomId = ValidRoomId
            };

            _workShiftRepositoryMock
                .Setup(r => r.GetAllAsync(fromDate, toDate, ValidStaffUserId, ValidRoomId))
                .ReturnsAsync(new List<StaffSchedule> { CreateSampleSchedule(10, fromDate) });

            // Act
            var result = await _service.GetWorkShiftsAsync(query);

            // Assert
            result.Should().HaveCount(1);
            result[0].Id.Should().Be(10);
            result[0].StaffUserId.Should().Be(ValidStaffUserId);
            result[0].RoomId.Should().Be(ValidRoomId);
            _workShiftRepositoryMock.Verify(r => r.GetAllAsync(fromDate, toDate, ValidStaffUserId, ValidRoomId), Times.Once);
        }

        // OZ-WS-02 GetWorkShifts UTC019
        // [UTC019] Type: Normal
        // Pre-conditions: Can connect with server
        //   Shifts exist in the date range
        //   One shift has no room
        // Input: FromDate=01/11/2026
        //   ToDate=03/11/2026
        //   StaffUserId=null
        //   RoomId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetWorkShiftsAsync_ShouldMapFieldsCorrectly_IncludingShiftsWithoutRoom()
        {
            // Arrange
            var shiftWithRoom = CreateSampleSchedule(1, TomorrowDate);
            var shiftWithoutRoom = new StaffSchedule
            {
                Id = 2,
                StaffProfileId = ValidStaffProfileId,
                StaffProfile = CreateSampleStaff(),
                RoomId = null,
                Room = null,
                ScheduleDate = TomorrowDate.AddDays(1),
                ShiftStart = new TimeOnly(13, 0),
                ShiftEnd = new TimeOnly(17, 0),
                Assignment = "Truc le tan",
                Notes = "Khong can phong",
                IsPresent = false,
                AbsenceReason = "Phep nam",
                ActualStartTime = null,
                ActualEndTime = null,
                CreatedAt = DateTimeOffset.UtcNow
            };

            var query = new WorkShiftQueryRequest
            {
                FromDate = TomorrowDate,
                ToDate = TomorrowDate.AddDays(2)
            };

            _workShiftRepositoryMock
                .Setup(r => r.GetAllAsync(TomorrowDate, TomorrowDate.AddDays(2), null, null))
                .ReturnsAsync(new List<StaffSchedule> { shiftWithRoom, shiftWithoutRoom });

            // Act
            var result = await _service.GetWorkShiftsAsync(query);

            // Assert
            result.Should().HaveCount(2);

            // Item 1: With room
            result[0].Id.Should().Be(1);
            result[0].StaffUserId.Should().Be(ValidStaffUserId);
            result[0].StaffName.Should().Be("Bs. Nguyen Van A");
            result[0].RoomId.Should().Be(ValidRoomId);
            result[0].RoomName.Should().Be(ValidRoomName);
            result[0].IsPresent.Should().BeTrue();
            result[0].ActualStartTime.Should().Be(new TimeOnly(7, 55));
            result[0].ActualEndTime.Should().Be(new TimeOnly(12, 5));

            // Item 2: Without room
            result[1].Id.Should().Be(2);
            result[1].RoomId.Should().BeNull();
            result[1].RoomName.Should().BeNull();
            result[1].Assignment.Should().Be("Truc le tan");
            result[1].Notes.Should().Be("Khong can phong");
            result[1].IsPresent.Should().BeFalse();
            result[1].AbsenceReason.Should().Be("Phep nam");
        }

        // OZ-WS-02 GetWorkShifts UTC020
        // [UTC020] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Shifts exist in the date range
        // Input: FromDate=01/11/2026
        //   ToDate=01/11/2026
        //   StaffUserId=null
        //   RoomId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetWorkShiftsAsync_ShouldSucceed_WhenFromDateEqualsToDate()
        {
            // Arrange
            var singleDate = TomorrowDate;
            var query = new WorkShiftQueryRequest
            {
                FromDate = singleDate,
                ToDate = singleDate
            };

            _workShiftRepositoryMock
                .Setup(r => r.GetAllAsync(singleDate, singleDate, null, null))
                .ReturnsAsync(new List<StaffSchedule> { CreateSampleSchedule(1, singleDate) });

            // Act
            var result = await _service.GetWorkShiftsAsync(query);

            // Assert
            result.Should().HaveCount(1);
            result[0].ScheduleDate.Should().Be(singleDate);
            _workShiftRepositoryMock.Verify(r => r.GetAllAsync(singleDate, singleDate, null, null), Times.Once);
        }

        // OZ-WS-02 GetWorkShifts UTC021
        // [UTC021] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Shifts exist in the date range
        // Input: FromDate=01/11/2026
        //   ToDate=null
        //   StaffUserId=null
        //   RoomId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetWorkShiftsAsync_ShouldDefaultToDateTo7DaysFromProvidedFromDate_WhenOnlyFromDateProvided()
        {
            // Arrange
            var fromDate = TomorrowDate;
            var expectedToDate = fromDate.AddDays(WorkShiftConstants.DaysInWeek - 1);
            var query = new WorkShiftQueryRequest
            {
                FromDate = fromDate,
                ToDate = null
            };

            _workShiftRepositoryMock
                .Setup(r => r.GetAllAsync(fromDate, expectedToDate, null, null))
                .ReturnsAsync(new List<StaffSchedule>());

            // Act
            var result = await _service.GetWorkShiftsAsync(query);

            // Assert
            result.Should().NotBeNull();
            _workShiftRepositoryMock.Verify(r => r.GetAllAsync(fromDate, expectedToDate, null, null), Times.Once);
        }

        // OZ-WS-02 GetWorkShifts UTC022
        // [UTC022] Type: Boundary
        // Pre-conditions: Can connect with server
        // Input: FromDate=01/11/2026
        //   ToDate=31/10/2026
        //   StaffUserId=null
        //   RoomId=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "From date must be earlier than or equal to to date"
        [Fact]
        public async Task GetWorkShiftsAsync_ShouldThrowBadRequestException_WhenToDateIsExactlyOneDayBeforeFromDate()
        {
            // Arrange
            var fromDate = TomorrowDate;
            var toDate = fromDate.AddDays(-1);
            var query = new WorkShiftQueryRequest
            {
                FromDate = fromDate,
                ToDate = toDate
            };

            // Act
            var act = () => _service.GetWorkShiftsAsync(query);

            // Assert
            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.InvalidDateRange);
            _workShiftRepositoryMock.Verify(r => r.GetAllAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<string?>(), It.IsAny<int?>()), Times.Never);
        }
    }
}
