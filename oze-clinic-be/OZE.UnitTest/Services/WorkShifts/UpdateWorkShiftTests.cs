using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.WorkShifts
{
    // OZ-WS-04 UpdateWorkShift
    [Trait("Tab", "OZ-WS-04")]
    public class UpdateWorkShiftTests : WorkShiftTestBase
    {
        private const long ShiftId = 1;
        private const string OtherStaffUserId = "staff-user-2";

        // The shift as stored: tomorrow 08:00-12:00, valid staff and room, no clash, no booked appointment
        private StaffSchedule SetupExistingShift(DateOnly? date = null)
        {
            var shift = CreateSampleSchedule(id: ShiftId, date: date ?? TomorrowDate);
            _workShiftRepositoryMock.Setup(r => r.GetByIdAsync(ShiftId)).ReturnsAsync(shift);
            SetupValidStaffAndRoom();
            _workShiftRepositoryMock
                .Setup(r => r.HasBookedAppointmentsAsync(It.IsAny<int>(), It.IsAny<DateOnly>(), It.IsAny<TimeOnly>(), It.IsAny<TimeOnly>()))
                .ReturnsAsync(false);
            return shift;
        }

        private static UpdateWorkShiftRequest Request(DateOnly date, int startHour = 8, int endHour = 12, string staffUserId = ValidStaffUserId, int? roomId = ValidRoomId) => new()
        {
            StaffUserId = staffUserId,
            ScheduleDate = date,
            ShiftStart = new TimeOnly(startHour, 0),
            ShiftEnd = new TimeOnly(endHour, 0),
            RoomId = roomId,
            Assignment = "Nho rang khon",
            Note = "Doi phan cong"
        };

        // OZ-WS-04 UpdateWorkShift UTC028
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldUpdateAssignmentAndNote_WhenTimeIsUnchanged()
        {
            var shift = SetupExistingShift();

            var result = await _service.UpdateWorkShiftAsync(ShiftId, Request(TomorrowDate));

            result.Assignment.Should().Be("Nho rang khon");
            result.Notes.Should().Be("Doi phan cong");
            shift.UpdatedAt.Should().NotBeNull();
            _workShiftRepositoryMock.Verify(r => r.HasBookedAppointmentsAsync(It.IsAny<int>(), It.IsAny<DateOnly>(), It.IsAny<TimeOnly>(), It.IsAny<TimeOnly>()), Times.Never);
            _workShiftRepositoryMock.Verify(r => r.Update(shift), Times.Once);
            _workShiftRepositoryMock.Verify(r => r.SaveChangesAsync(), Times.Once);
        }

        // OZ-WS-04 UpdateWorkShift UTC029
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldChangeTime_WhenNoBookedAppointments()
        {
            var shift = SetupExistingShift();

            var result = await _service.UpdateWorkShiftAsync(ShiftId, Request(TomorrowDate, 13, 17));

            result.ShiftStart.Should().Be(new TimeOnly(13, 0));
            result.ShiftEnd.Should().Be(new TimeOnly(17, 0));
            shift.ShiftStart.Should().Be(new TimeOnly(13, 0));
        }

        // OZ-WS-04 UpdateWorkShift UTC030
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldMoveShiftToAnotherStaff_WhenNoBookedAppointments()
        {
            var shift = SetupExistingShift();
            var other = new StaffProfile { Id = 20, UserId = OtherStaffUserId, FullName = "Bs. Tran Thi B", IsActive = true };
            _staffRepositoryMock.Setup(r => r.GetByUserIdAsync(OtherStaffUserId)).ReturnsAsync(other);

            var result = await _service.UpdateWorkShiftAsync(ShiftId, Request(TomorrowDate, staffUserId: OtherStaffUserId));

            shift.StaffProfileId.Should().Be(20);
            result.StaffUserId.Should().Be(OtherStaffUserId);
            result.StaffName.Should().Be("Bs. Tran Thi B");
        }

        // OZ-WS-04 UpdateWorkShift UTC031
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldSucceed_WhenNewDateIsToday()
        {
            SetupExistingShift();

            var result = await _service.UpdateWorkShiftAsync(ShiftId, Request(TodayDate));

            result.ScheduleDate.Should().Be(TodayDate);
        }

        // OZ-WS-04 UpdateWorkShift UTC032
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldThrowNotFound_WhenShiftDoesNotExist()
        {
            _workShiftRepositoryMock.Setup(r => r.GetByIdAsync(999)).ReturnsAsync((StaffSchedule?)null);

            var act = () => _service.UpdateWorkShiftAsync(999, Request(TomorrowDate));

            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.WorkShiftNotFound);
        }

        // OZ-WS-04 UpdateWorkShift UTC033
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldThrowBadRequest_WhenShiftAlreadyStarted()
        {
            SetupExistingShift(YesterdayDate);

            var act = () => _service.UpdateWorkShiftAsync(ShiftId, Request(TomorrowDate));

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.CannotUpdateStartedShift);
        }

        // OZ-WS-04 UpdateWorkShift UTC034
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldThrowBadRequest_WhenStartEqualsEnd()
        {
            SetupExistingShift();

            var act = () => _service.UpdateWorkShiftAsync(ShiftId, Request(TomorrowDate, 9, 9));

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.InvalidTimeRange);
        }

        // OZ-WS-04 UpdateWorkShift UTC035
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldThrowBadRequest_WhenNewDateIsInThePast()
        {
            SetupExistingShift();

            var act = () => _service.UpdateWorkShiftAsync(ShiftId, Request(YesterdayDate));

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.PastDate);
        }

        // OZ-WS-04 UpdateWorkShift UTC036
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldThrowNotFound_WhenStaffDoesNotExist()
        {
            SetupExistingShift();
            _staffRepositoryMock.Setup(r => r.GetByUserIdAsync("unknown-user")).ReturnsAsync((StaffProfile?)null);

            var act = () => _service.UpdateWorkShiftAsync(ShiftId, Request(TomorrowDate, staffUserId: "unknown-user"));

            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.StaffNotFound);
        }

        // OZ-WS-04 UpdateWorkShift UTC037
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldThrowBadRequest_WhenStaffIsInactive()
        {
            SetupExistingShift();
            _staffRepositoryMock.Setup(r => r.GetByUserIdAsync(ValidStaffUserId)).ReturnsAsync(CreateSampleStaff(isActive: false));

            var act = () => _service.UpdateWorkShiftAsync(ShiftId, Request(TomorrowDate));

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.StaffInactive);
        }

        // OZ-WS-04 UpdateWorkShift UTC038
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldThrowNotFound_WhenRoomDoesNotExist()
        {
            SetupExistingShift();
            _roomRepositoryMock.Setup(r => r.GetByIdAsync(77, It.IsAny<CancellationToken>())).ReturnsAsync((Room?)null);

            var act = () => _service.UpdateWorkShiftAsync(ShiftId, Request(TomorrowDate, roomId: 77));

            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.RoomNotFound);
        }

        // OZ-WS-04 UpdateWorkShift UTC039
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldThrowBadRequest_WhenRoomIsInactive()
        {
            SetupExistingShift();
            _roomRepositoryMock.Setup(r => r.GetByIdAsync(ValidRoomId, It.IsAny<CancellationToken>())).ReturnsAsync(CreateSampleRoom(isActive: false));

            var act = () => _service.UpdateWorkShiftAsync(ShiftId, Request(TomorrowDate));

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.RoomNotActive);
        }

        // OZ-WS-04 UpdateWorkShift UTC040
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldThrowBadRequest_WhenTimeChangesWithBookedAppointments()
        {
            SetupExistingShift();
            _workShiftRepositoryMock
                .Setup(r => r.HasBookedAppointmentsAsync(ValidStaffProfileId, TomorrowDate, new TimeOnly(8, 0), new TimeOnly(12, 0)))
                .ReturnsAsync(true);

            var act = () => _service.UpdateWorkShiftAsync(ShiftId, Request(TomorrowDate, 13, 17));

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.ShiftHasAppointmentsCannotChange);
            _workShiftRepositoryMock.Verify(r => r.SaveChangesAsync(), Times.Never);
        }

        // OZ-WS-04 UpdateWorkShift UTC041
        [Fact]
        public async Task UpdateWorkShiftAsync_ShouldThrowBadRequest_WhenStaffShiftOverlaps()
        {
            SetupExistingShift();
            _workShiftRepositoryMock
                .Setup(r => r.HasOverlapAsync(ValidStaffProfileId, TomorrowDate, new TimeOnly(13, 0), new TimeOnly(17, 0), ShiftId))
                .ReturnsAsync(true);

            var act = () => _service.UpdateWorkShiftAsync(ShiftId, Request(TomorrowDate, 13, 17));

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.WorkShiftMessage.ShiftOverlap);
        }
    }
}
