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
        // [UTC001] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Doctor has 1 shift this week
        // Input: FromDate=null
        //   ToDate=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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
        // [UTC002] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        // Input: FromDate=01/11/2026
        //   ToDate=07/11/2026
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetMyScheduleAsync_ShouldSucceed_WhenRangeIsSevenDays()
        {
            var from = new DateOnly(2026, 11, 1);
            _shiftRepo.Setup(r => r.GetAllAsync(from, from.AddDays(6), DoctorUserId, null)).ReturnsAsync(new List<StaffSchedule>());

            var result = await _service.GetMyScheduleAsync(DoctorUserId, new DoctorScheduleQueryRequest { FromDate = from, ToDate = from.AddDays(6) });

            result.Should().BeEmpty();
        }

        // OZ-DS-01 GetMySchedule UTC003
        // [UTC003] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        // Input: FromDate=02/11/2026
        //   ToDate=01/11/2026
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "From date must be earlier than or equal to to date"
        [Fact]
        public async Task GetMyScheduleAsync_ShouldThrow_WhenFromDateAfterToDate()
        {
            var act = () => _service.GetMyScheduleAsync(DoctorUserId, new DoctorScheduleQueryRequest { FromDate = new DateOnly(2026, 11, 2), ToDate = new DateOnly(2026, 11, 1) });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.InvalidDateRange);
        }

        // OZ-DS-01 GetMySchedule UTC004
        // [UTC004] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        // Input: FromDate=01/11/2026
        //   ToDate=08/11/2026
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "You can view at most one week at a time"
        [Fact]
        public async Task GetMyScheduleAsync_ShouldThrow_WhenRangeLongerThanOneWeek()
        {
            var act = () => _service.GetMyScheduleAsync(DoctorUserId, new DoctorScheduleQueryRequest { FromDate = new DateOnly(2026, 11, 1), ToDate = new DateOnly(2026, 11, 8) });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.DateRangeTooLong);
        }

        // OZ-DS-01 GetMySchedule UTC005
        // [UTC005] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "unknown-user"
        //   Account has no doctor profile
        // Input: FromDate=null
        //   ToDate=null
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Doctor profile not found"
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
        // [UTC006] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Own shift 70: 08:00-12:00
        //   Appointments at 09:00 and 14:00
        // Input: ShiftId=70
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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
        // [UTC007] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Shift 999 does not exist
        // Input: ShiftId=999
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Work shift not found"
        [Fact]
        public async Task GetMyShiftDetailAsync_ShouldThrow_WhenShiftNotFound()
        {
            _shiftRepo.Setup(r => r.GetByIdAsync(999)).ReturnsAsync((StaffSchedule?)null);

            var act = () => _service.GetMyShiftDetailAsync(DoctorUserId, 999);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.ShiftNotFound);
        }

        // OZ-DS-02 GetMyShiftDetail UTC008
        // [UTC008] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Shift 70 belongs to another doctor
        // Input: ShiftId=70
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Work shift not found"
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
        // [UTC009] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Own shift 70 is today, not started
        // Input: ShiftId=70
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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
        // [UTC010] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Own shift 70 is tomorrow
        // Input: ShiftId=70
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Only a shift of today can be started or ended"
        [Fact]
        public async Task StartShiftAsync_ShouldThrow_WhenShiftNotToday()
        {
            Shift(date: Today.AddDays(1));

            var act = () => _service.StartShiftAsync(DoctorUserId, ShiftId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.ShiftNotToday);
        }

        // OZ-DS-03 StartShift UTC011
        // [UTC011] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Own shift 70 is already started
        // Input: ShiftId=70
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This shift has already been started"
        [Fact]
        public async Task StartShiftAsync_ShouldThrow_WhenAlreadyStarted()
        {
            Shift(startedAt: TimeOnly.MinValue);

            var act = () => _service.StartShiftAsync(DoctorUserId, ShiftId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.ShiftAlreadyStarted);
        }

        // OZ-DS-03 StartShift UTC012
        // [UTC012] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Own shift 70 is today, ends at 00:00, time is over
        // Input: ShiftId=70
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The time of this shift is over, it cannot be started"
        [Fact]
        public async Task StartShiftAsync_ShouldThrow_WhenShiftTimeIsOver()
        {
            Shift(end: TimeOnly.MinValue);

            var act = () => _service.StartShiftAsync(DoctorUserId, ShiftId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.ShiftOverCannotStart);
        }

        // OZ-DS-03 StartShift UTC013
        // [UTC013] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Own shift 70 is today, not started
        //   Another doctor is working in room 3
        // Input: ShiftId=70
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The room is already used by another doctor's shift"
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

#if !REPORT_TESTS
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
#endif

#if !REPORT_TESTS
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
#endif
    }

    // OZ-DS-04 EndShift
    [Trait("Tab", "OZ-DS-04")]
    public class EndShiftTests : DoctorScheduleTestBase
    {
        // OZ-DS-04 EndShift UTC014
        // [UTC014] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Own shift 70 is today, started
        //   No open appointment
        // Input: ShiftId=70
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task EndShiftAsync_ShouldRecordClockOut()
        {
            var shift = Shift(startedAt: TimeOnly.MinValue);

            var result = await _service.EndShiftAsync(DoctorUserId, ShiftId);

            result.ActualEndTime.Should().NotBeNull();
            shift.ActualEndTime.Should().NotBeNull();
        }

        // OZ-DS-04 EndShift UTC015
        // [UTC015] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Own shift 70 is today, started
        //   Confirmed appointment whose time has passed
        // Input: ShiftId=70
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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
        // [UTC016] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Own shift 70 is today, not started
        // Input: ShiftId=70
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Start the shift before ending it"
        [Fact]
        public async Task EndShiftAsync_ShouldThrow_WhenShiftNotStarted()
        {
            Shift();

            var act = () => _service.EndShiftAsync(DoctorUserId, ShiftId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.ShiftNotStarted);
        }

        // OZ-DS-04 EndShift UTC017
        // [UTC017] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Own shift 70 is today, started
        //   A patient is being examined
        // Input: ShiftId=70
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Finish the examination in progress before ending the shift"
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
