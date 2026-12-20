using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Schedules
{
    // OZ-DS-01 GetMySchedule
    [Trait("Tab", "OZ-DS-01")]
    public class GetMyScheduleTests : DoctorScheduleTestBase
    {
        // OZ-DS-01 GetMySchedule UTC001
        [Fact]
        public async Task GetMyScheduleAsync_ShouldUseCurrentWeek_WhenNoDates()
        {
            var from = StartOfCurrentWeek;
            var to = from.AddDays(6);
            _shiftRepo.Setup(r => r.GetAllAsync(from, to, DoctorUserId, null))
                .ReturnsAsync(new List<StaffSchedule> { Shift(date: from) });

            var result = await _service.GetMyScheduleAsync(DoctorUserId, new DoctorScheduleQueryRequest());

            result.Should().ContainSingle(x => x.Id == ShiftId);
        }

        // OZ-DS-01 GetMySchedule UTC002
        [Fact]
        public async Task GetMyScheduleAsync_ShouldSucceed_WhenRangeIsSevenDays()
        {
            var from = new DateOnly(2026, 11, 1);
            _shiftRepo.Setup(r => r.GetAllAsync(from, from.AddDays(6), DoctorUserId, null)).ReturnsAsync(new List<StaffSchedule>());

            var result = await _service.GetMyScheduleAsync(DoctorUserId, new DoctorScheduleQueryRequest { FromDate = from, ToDate = from.AddDays(6) });

            result.Should().BeEmpty();
        }

        // OZ-DS-01 GetMySchedule UTC003
        [Fact]
        public async Task GetMyScheduleAsync_ShouldThrow_WhenFromDateAfterToDate()
        {
            var act = () => _service.GetMyScheduleAsync(DoctorUserId, new DoctorScheduleQueryRequest { FromDate = new DateOnly(2026, 11, 2), ToDate = new DateOnly(2026, 11, 1) });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.InvalidDateRange);
        }

        // OZ-DS-01 GetMySchedule UTC004
        [Fact]
        public async Task GetMyScheduleAsync_ShouldThrow_WhenRangeLongerThanOneWeek()
        {
            var act = () => _service.GetMyScheduleAsync(DoctorUserId, new DoctorScheduleQueryRequest { FromDate = new DateOnly(2026, 11, 1), ToDate = new DateOnly(2026, 11, 8) });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.DateRangeTooLong);
        }

        // OZ-DS-01 GetMySchedule UTC005
        [Fact]
        public async Task GetMyScheduleAsync_ShouldThrow_WhenDoctorNotFound()
        {
            var act = () => _service.GetMyScheduleAsync("unknown-user", new DoctorScheduleQueryRequest());

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.DoctorNotFound);
        }
    }

    // OZ-DS-02 GetMyShiftDetail
    [Trait("Tab", "OZ-DS-02")]
    public class GetMyShiftDetailTests : DoctorScheduleTestBase
    {
        // OZ-DS-02 GetMyShiftDetail UTC006
        [Fact]
        public async Task GetMyShiftDetailAsync_ShouldReturnShiftWithAppointments()
        {
            Shift(start: new TimeOnly(8, 0), end: new TimeOnly(12, 0));
            _appointmentRepo.Setup(r => r.GetDoctorAppointmentsAsync(DoctorId, Today, Today))
                .ReturnsAsync(new List<Appointment> { Booked(1, Today, new TimeOnly(9, 0)), Booked(2, Today, new TimeOnly(14, 0)) });

            var result = await _service.GetMyShiftDetailAsync(DoctorUserId, ShiftId);

            result.Id.Should().Be(ShiftId);
            result.RoomName.Should().Be("Phong kham 1");
            result.AppointmentCount.Should().Be(1);
            result.Appointments.Should().ContainSingle(x => x.Id == 1);
        }

        // OZ-DS-02 GetMyShiftDetail UTC007
        [Fact]
        public async Task GetMyShiftDetailAsync_ShouldThrow_WhenShiftNotFound()
        {
            _shiftRepo.Setup(r => r.GetByIdAsync(999)).ReturnsAsync((StaffSchedule?)null);

            var act = () => _service.GetMyShiftDetailAsync(DoctorUserId, 999);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.ShiftNotFound);
        }

        // OZ-DS-02 GetMyShiftDetail UTC008
        [Fact]
        public async Task GetMyShiftDetailAsync_ShouldThrow_WhenShiftBelongsToAnotherDoctor()
        {
            Shift(staffId: 99);

            var act = () => _service.GetMyShiftDetailAsync(DoctorUserId, ShiftId);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.ShiftNotFound);
        }
    }

    // OZ-DS-03 StartShift
    [Trait("Tab", "OZ-DS-03")]
    public class StartShiftTests : DoctorScheduleTestBase
    {
        // OZ-DS-03 StartShift UTC009
        [Fact]
        public async Task StartShiftAsync_ShouldRecordClockIn()
        {
            var shift = Shift();

            var result = await _service.StartShiftAsync(DoctorUserId, ShiftId);

            result.ActualStartTime.Should().NotBeNull();
            shift.IsPresent.Should().BeTrue();
            _shiftRepo.Verify(r => r.SaveChangesAsync(), Times.Once);
        }

        // OZ-DS-03 StartShift UTC010
        [Fact]
        public async Task StartShiftAsync_ShouldThrow_WhenShiftNotToday()
        {
            Shift(date: Today.AddDays(1));

            var act = () => _service.StartShiftAsync(DoctorUserId, ShiftId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.ShiftNotToday);
        }

        // OZ-DS-03 StartShift UTC011
        [Fact]
        public async Task StartShiftAsync_ShouldThrow_WhenAlreadyStarted()
        {
            Shift(startedAt: TimeOnly.MinValue);

            var act = () => _service.StartShiftAsync(DoctorUserId, ShiftId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.ShiftAlreadyStarted);
        }

        // OZ-DS-03 StartShift UTC012
        [Fact]
        public async Task StartShiftAsync_ShouldThrow_WhenShiftTimeIsOver()
        {
            Shift(end: TimeOnly.MinValue);

            var act = () => _service.StartShiftAsync(DoctorUserId, ShiftId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.ShiftOverCannotStart);
        }

        // OZ-DS-03 StartShift UTC013
        [Fact]
        public async Task StartShiftAsync_ShouldThrow_WhenRoomInUse()
        {
            Shift();
            _roomRepo.Setup(r => r.GetByIdAsync(RoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Room { Id = RoomId, RoomName = "Room", SlotCount = 1, Status = RoomConstants.ActiveStatus });
            _shiftRepo.Setup(r => r.CountRunningShiftsInRoomAsync(It.Is<StaffSchedule>(s => s.Id == ShiftId), It.IsAny<TimeOnly>())).ReturnsAsync(1);

            var act = () => _service.StartShiftAsync(DoctorUserId, ShiftId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.RoomInUse);
        }

        // a room with two seats takes a second doctor while one doctor already works there
        // OZ-DS-03 StartShift UTC018
        [Fact]
        public async Task StartShiftAsync_ShouldStart_WhenRoomHasAFreeSeat()
        {
            var shift = Shift();
            _roomRepo.Setup(r => r.GetByIdAsync(RoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Room { Id = RoomId, RoomName = "Room", SlotCount = 2, Status = RoomConstants.ActiveStatus });
            _shiftRepo.Setup(r => r.CountRunningShiftsInRoomAsync(It.Is<StaffSchedule>(s => s.Id == ShiftId), It.IsAny<TimeOnly>())).ReturnsAsync(1);

            var result = await _service.StartShiftAsync(DoctorUserId, ShiftId);

            result.ActualStartTime.Should().NotBeNull();
            shift.IsPresent.Should().BeTrue();
        }

        // both seats are taken by two other doctors
        // OZ-DS-03 StartShift UTC019
        [Fact]
        public async Task StartShiftAsync_ShouldThrow_WhenEverySeatIsTaken()
        {
            Shift();
            _roomRepo.Setup(r => r.GetByIdAsync(RoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Room { Id = RoomId, RoomName = "Room", SlotCount = 2, Status = RoomConstants.ActiveStatus });
            _shiftRepo.Setup(r => r.CountRunningShiftsInRoomAsync(It.Is<StaffSchedule>(s => s.Id == ShiftId), It.IsAny<TimeOnly>())).ReturnsAsync(2);

            var act = () => _service.StartShiftAsync(DoctorUserId, ShiftId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.RoomInUse);
        }
    }

    // OZ-DS-04 EndShift
    [Trait("Tab", "OZ-DS-04")]
    public class EndShiftTests : DoctorScheduleTestBase
    {
        // OZ-DS-04 EndShift UTC014
        [Fact]
        public async Task EndShiftAsync_ShouldRecordClockOut()
        {
            var shift = Shift(startedAt: TimeOnly.MinValue);

            var result = await _service.EndShiftAsync(DoctorUserId, ShiftId);

            result.ActualEndTime.Should().NotBeNull();
            shift.ActualEndTime.Should().NotBeNull();
        }

        // OZ-DS-04 EndShift UTC015
        [Fact]
        public async Task EndShiftAsync_ShouldMarkLatePatientNoShow()
        {
            Shift(startedAt: TimeOnly.MinValue);
            var late = Booked(1, Today, TimeOnly.MinValue);
            _appointmentRepo.Setup(r => r.GetDoctorOpenAppointmentsAsync(DoctorId, Today, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Appointment> { late });

            var result = await _service.EndShiftAsync(DoctorUserId, ShiftId);

            result.NoShowAppointmentIds.Should().Equal(1);
            late.Status.Should().Be(AppointmentConstants.NoShowStatus);
        }

        // OZ-DS-04 EndShift UTC016
        [Fact]
        public async Task EndShiftAsync_ShouldThrow_WhenShiftNotStarted()
        {
            Shift();

            var act = () => _service.EndShiftAsync(DoctorUserId, ShiftId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.ShiftNotStarted);
        }

        // OZ-DS-04 EndShift UTC017
        [Fact]
        public async Task EndShiftAsync_ShouldThrow_WhenExaminationStillRunning()
        {
            Shift(startedAt: TimeOnly.MinValue);
            _appointmentRepo.Setup(r => r.GetDoctorOpenAppointmentsAsync(DoctorId, Today, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Appointment> { Booked(1, Today, TimeOnly.MinValue, AppointmentConstants.InServiceStatus) });

            var act = () => _service.EndShiftAsync(DoctorUserId, ShiftId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.ExaminationStillRunning);
        }
    }
}
