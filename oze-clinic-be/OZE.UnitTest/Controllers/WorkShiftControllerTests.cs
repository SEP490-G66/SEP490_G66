using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.ProjectBase.Controllers;
using System;
using System.Threading.Tasks;
using Xunit;

namespace OZE.UnitTest.Controllers
{
    public class WorkShiftControllerTests
    {
        private readonly Mock<IWorkShipService> _workShiftServiceMock;
        private readonly WorkShiftController _controller;

        public WorkShiftControllerTests()
        {
            _workShiftServiceMock = new Mock<IWorkShipService>();
            _controller = new WorkShiftController(_workShiftServiceMock.Object);
        }

#if !REPORT_TESTS
        [Fact]
        public async Task CreateWorkShiftAsync_ShouldReturnOk_WhenShiftCreatedSuccessfully()
        {
            // Arrange
            var request = new CreateWorkShiftRequest
            {
                StaffUserId = "staff-user-1",
                ScheduleDate = new DateOnly(2026, 11, 20),
                ShiftStart = new TimeOnly(8, 0),
                ShiftEnd = new TimeOnly(12, 0),
                RoomId = 1,
                Assignment = "Kham tong quat"
            };

            var expectedResponse = new WorkShipResponse
            {
                Id = 100,
                StaffUserId = "staff-user-1",
                StaffName = "Bs. Nguyen Van A",
                RoomId = 1,
                RoomName = "Phong 101",
                ScheduleDate = new DateOnly(2026, 11, 20),
                ShiftStart = new TimeOnly(8, 0),
                ShiftEnd = new TimeOnly(12, 0),
                Assignment = "Kham tong quat",
                CreatedAt = DateTimeOffset.UtcNow
            };

            _workShiftServiceMock
                .Setup(s => s.CreateWorkShipAsync(request))
                .ReturnsAsync(expectedResponse);

            // Act
            var actionResult = await _controller.CreateWorkShiftAsync(request);

            // Assert
            var okResult = actionResult.Result.Should().BeOfType<OkObjectResult>().Subject;
            var response = okResult.Value.Should().BeOfType<ApiResponse<WorkShipResponse>>().Subject;
            response.Success.Should().BeTrue();
            response.Message.Should().Be("Work shift created successfully");
            response.Data.Should().NotBeNull();
            response.Data!.Id.Should().Be(100);
            response.Data.StaffUserId.Should().Be("staff-user-1");

            _workShiftServiceMock.Verify(s => s.CreateWorkShipAsync(request), Times.Once);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task CreateWorkShiftAsync_ShouldPropagateException_WhenServiceThrows()
        {
            // Arrange
            var request = new CreateWorkShiftRequest
            {
                StaffUserId = "unknown-user",
                ScheduleDate = new DateOnly(2026, 11, 20),
                ShiftStart = new TimeOnly(8, 0),
                ShiftEnd = new TimeOnly(12, 0)
            };

            _workShiftServiceMock
                .Setup(s => s.CreateWorkShipAsync(request))
                .ThrowsAsync(new NotFoundException(ErrorConstants.WorkShiftMessage.StaffNotFound));

            // Act
            var act = () => _controller.CreateWorkShiftAsync(request);

            // Assert
            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.StaffNotFound);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetWorkShiftsAsync_ShouldReturnOk_WithShiftList()
        {
            // Arrange
            var query = new WorkShiftQueryRequest
            {
                FromDate = new DateOnly(2026, 11, 20),
                ToDate = new DateOnly(2026, 11, 26)
            };

            var expectedList = new System.Collections.Generic.List<WorkShipResponse>
            {
                new()
                {
                    Id = 1,
                    StaffUserId = "staff-user-1",
                    StaffName = "Bs. Nguyen Van A",
                    RoomId = 1,
                    RoomName = "Phong 101",
                    ScheduleDate = new DateOnly(2026, 11, 20),
                    ShiftStart = new TimeOnly(8, 0),
                    ShiftEnd = new TimeOnly(12, 0),
                    CreatedAt = DateTimeOffset.UtcNow
                }
            };

            _workShiftServiceMock
                .Setup(s => s.GetWorkShiftsAsync(query))
                .ReturnsAsync(expectedList);

            // Act
            var actionResult = await _controller.GetWorkShiftsAsync(query);

            // Assert
            var okResult = actionResult.Result.Should().BeOfType<OkObjectResult>().Subject;
            var response = okResult.Value.Should().BeOfType<ApiResponse<System.Collections.Generic.List<WorkShipResponse>>>().Subject;
            response.Success.Should().BeTrue();
            response.Data.Should().NotBeNull();
            response.Data.Should().HaveCount(1);
            response.Data![0].Id.Should().Be(1);

            _workShiftServiceMock.Verify(s => s.GetWorkShiftsAsync(query), Times.Once);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetWorkShiftsAsync_ShouldPropagateException_WhenServiceThrows()
        {
            // Arrange
            var query = new WorkShiftQueryRequest
            {
                FromDate = new DateOnly(2026, 11, 26),
                ToDate = new DateOnly(2026, 11, 20)
            };

            _workShiftServiceMock
                .Setup(s => s.GetWorkShiftsAsync(query))
                .ThrowsAsync(new BadRequestException(ErrorConstants.WorkShiftMessage.InvalidDateRange));

            // Act
            var act = () => _controller.GetWorkShiftsAsync(query);

            // Assert
            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.InvalidDateRange);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetWorkShiftByIdAsync_ShouldReturnOk_WhenShiftExists()
        {
            // Arrange
            const long shiftId = 55;
            var expectedResponse = new WorkShipResponse
            {
                Id = shiftId,
                StaffUserId = "staff-user-1",
                StaffName = "Bs. Nguyen Van A",
                RoomId = 1,
                RoomName = "Phong 101",
                ScheduleDate = new DateOnly(2026, 11, 20),
                ShiftStart = new TimeOnly(8, 0),
                ShiftEnd = new TimeOnly(12, 0),
                CreatedAt = DateTimeOffset.UtcNow
            };

            _workShiftServiceMock
                .Setup(s => s.GetWorkShiftByIdAsync(shiftId))
                .ReturnsAsync(expectedResponse);

            // Act
            var actionResult = await _controller.GetWorkShiftByIdAsync(shiftId);

            // Assert
            var okResult = actionResult.Result.Should().BeOfType<OkObjectResult>().Subject;
            var response = okResult.Value.Should().BeOfType<ApiResponse<WorkShipResponse>>().Subject;
            response.Success.Should().BeTrue();
            response.Data.Should().NotBeNull();
            response.Data!.Id.Should().Be(shiftId);

            _workShiftServiceMock.Verify(s => s.GetWorkShiftByIdAsync(shiftId), Times.Once);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetWorkShiftByIdAsync_ShouldPropagateNotFoundException_WhenShiftNotFound()
        {
            // Arrange
            const long nonExistentId = 999;

            _workShiftServiceMock
                .Setup(s => s.GetWorkShiftByIdAsync(nonExistentId))
                .ThrowsAsync(new NotFoundException(ErrorConstants.WorkShiftMessage.WorkShiftNotFound));

            // Act
            var act = () => _controller.GetWorkShiftByIdAsync(nonExistentId);

            // Assert
            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.WorkShiftNotFound);
        }
#endif
    }
}
