using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.WorkShifts
{
    // OZ-WS-05 DeleteWorkShift
    [Trait("Tab", "OZ-WS-05")]
    public class DeleteWorkShiftTests : WorkShiftTestBase
    {
        private StaffSchedule SetupShift(DateOnly date, TimeOnly start, bool hasAppointments = false)
        {
            var shift = CreateSampleSchedule(id: 1, date: date);
            shift.ShiftStart = start;
            shift.ShiftEnd = start == TimeOnly.MaxValue ? TimeOnly.MaxValue : start.AddHours(4);
            _workShiftRepositoryMock.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(shift);
            _workShiftRepositoryMock
                .Setup(r => r.HasBookedAppointmentsAsync(shift.StaffProfileId, shift.ScheduleDate, shift.ShiftStart, shift.ShiftEnd))
                .ReturnsAsync(hasAppointments);
            _workShiftRepositoryMock.Setup(r => r.SaveChangesAsync()).Returns(Task.CompletedTask);
            return shift;
        }

        // OZ-WS-05 DeleteWorkShift UTC042
        [Fact]
        public async Task DeleteWorkShiftAsync_ShouldRemoveShift_WhenFutureAndNoAppointments()
        {
            var shift = SetupShift(TomorrowDate, new TimeOnly(8, 0));

            await _service.DeleteWorkShiftAsync(1);

            _workShiftRepositoryMock.Verify(r => r.Remove(shift), Times.Once);
            _workShiftRepositoryMock.Verify(r => r.SaveChangesAsync(), Times.Once);
        }

        // OZ-WS-05 DeleteWorkShift UTC043
        [Fact]
        public async Task DeleteWorkShiftAsync_ShouldRemoveShift_WhenShiftIsTodayButNotStarted()
        {
            var shift = SetupShift(TodayDate, TimeOnly.MaxValue);

            await _service.DeleteWorkShiftAsync(1);

            _workShiftRepositoryMock.Verify(r => r.Remove(shift), Times.Once);
        }

        // OZ-WS-05 DeleteWorkShift UTC044
        [Fact]
        public async Task DeleteWorkShiftAsync_ShouldThrowNotFound_WhenShiftDoesNotExist()
        {
            _workShiftRepositoryMock.Setup(r => r.GetByIdAsync(999)).ReturnsAsync((StaffSchedule?)null);

            var act = () => _service.DeleteWorkShiftAsync(999);

            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.WorkShiftNotFound);
            _workShiftRepositoryMock.Verify(r => r.Remove(It.IsAny<StaffSchedule>()), Times.Never);
        }

        // OZ-WS-05 DeleteWorkShift UTC045
        [Fact]
        public async Task DeleteWorkShiftAsync_ShouldThrowBadRequest_WhenShiftIsInThePast()
        {
            SetupShift(YesterdayDate, new TimeOnly(8, 0));

            var act = () => _service.DeleteWorkShiftAsync(1);

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.ShiftAlreadyStarted);
            _workShiftRepositoryMock.Verify(r => r.Remove(It.IsAny<StaffSchedule>()), Times.Never);
        }
    }
}
