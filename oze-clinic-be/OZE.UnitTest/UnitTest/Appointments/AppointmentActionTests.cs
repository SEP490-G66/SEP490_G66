using FluentAssertions;
using Moq;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // Shared data for the actions on one appointment (cancel, reschedule, check-in, priority, no-show)
    public abstract class AppointmentActionTestBase : AppointmentFollowUpTestBase
    {
        protected const long Id = 500;
        protected static DateOnly Today => DateOnly.FromDateTime(ClinicClock.Today);

        protected AppointmentActionTestBase()
        {
            _appointmentRepoMock.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.BookingCancelCutoffHours)).ReturnsAsync("24");
        }

        protected Appointment Existing(string status, DateOnly date, TimeOnly? time = null, Examination? examination = null)
        {
            var appointment = new Appointment
            {
                Id = Id,
                PatientId = _patient.Id,
                Patient = _patient,
                DoctorId = DoctorId,
                AppointmentType = AppointmentConstants.BookedType,
                AppointmentDate = date,
                TimeSlotStart = time ?? new TimeOnly(9, 0),
                TimeSlotEnd = (time ?? new TimeOnly(9, 0)).AddMinutes(30),
                Status = status,
                Examination = examination,
                ServiceItems = new List<AppointmentServiceItem> { new() { ServiceId = _generalExamService.Id, Service = _generalExamService } }
            };
            _appointmentRepoMock.Setup(r => r.GetByIdWithDetailsAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync(appointment);
            _appointmentRepoMock.Setup(r => r.GetByIdWithExaminationAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync(appointment);
            return appointment;
        }
    }

    // CancelAppointment
    [Trait("Tab", "OZ-APPT-12")]
    public class CancelAppointmentRuleTests : AppointmentActionTestBase
    {
        private static CancelAppointmentRequest Reason(string reason = " Ban viec ") => new() { Reason = reason };

        // staff cancel a confirmed appointment; the reason is kept and logged
        // OZ-APPT-12 CancelAppointment UTC045
        // [UTC045] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-1"
        //   Appointment 500 is CONFIRMED, 2 days ahead
        // Input: Id=500
        //   Reason=" Ban viec "
        //   OwnerUserId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CancelAppointmentAsync_ShouldCancel_WhenStaffCancelsConfirmed()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today.AddDays(2));

            var result = await _service.CancelAppointmentAsync(Id, Reason(), "receptionist-1", null);

            result.Status.Should().Be(AppointmentConstants.CancelledStatus);
            appointment.CancellationReason.Should().Be("Ban viec");
            appointment.CancelledByUserId.Should().Be("receptionist-1");
            _auditLogMock.Verify(a => a.LogAsync(AuditConstants.AppointmentCancelled, AuditConstants.AppointmentEntity, "500",
                It.IsAny<object?>(), It.IsAny<object?>(), "Ban viec"), Times.Once);
        }

        // a patient cancels their own PENDING booking well before the time
        // OZ-APPT-12 CancelAppointment UTC046
        // [UTC046] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Own appointment 500 is PENDING, 5 days ahead
        // Input: Id=500
        //   Reason=" Ban viec "
        //   OwnerUserId="user-patient-15"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CancelAppointmentAsync_ShouldCancel_WhenPatientCancelsOwnPendingInTime()
        {
            Existing(AppointmentConstants.PendingStatus, Today.AddDays(5));

            var result = await _service.CancelAppointmentAsync(Id, Reason(), _patient.UserId, _patient.UserId);

            result.Status.Should().Be(AppointmentConstants.CancelledStatus);
        }

        // less than 24 hours before the visit, a patient cannot cancel online
        // OZ-APPT-12 CancelAppointment UTC047
        // [UTC047] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Own appointment 500 is PENDING, less than 24 hours ahead
        // Input: Id=500
        //   Reason=" Ban viec "
        //   OwnerUserId="user-patient-15"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "It is too close to the appointment time to cancel online. Please call the clinic"
        [Fact]
        public async Task CancelAppointmentAsync_ShouldThrow_WhenPatientCancelsInsideCutoff()
        {
            Existing(AppointmentConstants.PendingStatus, Today.AddDays(1), TimeOnly.MinValue);

            var act = () => _service.CancelAppointmentAsync(Id, Reason(), _patient.UserId, _patient.UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.CancelDeadlinePassed);
        }

        // cutoff 0 means no limit — patient can cancel even when the visit is only 1 hour away
        // OZ-APPT-12 CancelAppointment UTC048
        // [UTC048] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Own appointment 500 starts in 1 hour
        //   Cancel cutoff is 0 (no limit)
        // Input: Id=500
        //   Reason=" Ban viec "
        //   OwnerUserId="user-patient-15"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CancelAppointmentAsync_ShouldCancel_WhenCutoffZeroAndVisitInOneHour()
        {
            _appointmentRepoMock.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.BookingCancelCutoffHours)).ReturnsAsync("0");
            var startsAt = ClinicClock.Now.AddHours(1);
            Existing(AppointmentConstants.PendingStatus, DateOnly.FromDateTime(startsAt), TimeOnly.FromDateTime(startsAt));

            var result = await _service.CancelAppointmentAsync(Id, Reason(), _patient.UserId, _patient.UserId);

            result.Status.Should().Be(AppointmentConstants.CancelledStatus);
        }

        // after check-in a patient cannot cancel online
        // OZ-APPT-12 CancelAppointment UTC049
        // [UTC049] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Own appointment 500 is CHECKED_IN
        // Input: Id=500
        //   Reason=" Ban viec "
        //   OwnerUserId="user-patient-15"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Only an appointment that is pending or confirmed can be cancelled"
        [Fact]
        public async Task CancelAppointmentAsync_ShouldThrow_WhenPatientCancelsCheckedIn()
        {
            Existing(AppointmentConstants.CheckedInStatus, Today);

            var act = () => _service.CancelAppointmentAsync(Id, Reason(), _patient.UserId, _patient.UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.OnlyOpenCanBeCancelled);
        }
    }

    // RescheduleAppointment
    [Trait("Tab", "OZ-APPT-13")]
    public class RescheduleAppointmentRuleTests : AppointmentActionTestBase
    {
        private static DateOnly NewDate => Today.AddDays(10);

        public RescheduleAppointmentRuleTests()
        {
            SetupDoctorShift(NewDate, new TimeOnly(8, 0), new TimeOnly(12, 0));
            _appointmentRepoMock.Setup(r => r.ExecuteSerializableAsync(It.IsAny<Func<Task<AvailableSlotResponse>>>()))
                .Returns<Func<Task<AvailableSlotResponse>>>(action => action());
        }

        private static RescheduleAppointmentRequest To(TimeOnly slot) => new() { Date = NewDate, SlotStart = slot, DoctorId = DoctorId };

        // a patient moves their own booking that waits for confirmation; it stays PENDING for the desk to confirm
        // OZ-APPT-13 RescheduleAppointment UTC051
        // [UTC051] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Own appointment 500 is PENDING
        //   Doctor 5 has a shift on the new date
        // Input: Id=500
        //   Date=14/11/2026
        //   SlotStart=09:00
        //   DoctorId=5
        //   OwnerUserId="user-patient-15"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldMoveAndKeepPending_WhenPatientReschedules()
        {
            var appointment = Existing(AppointmentConstants.PendingStatus, Today.AddDays(5));

            await _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(9, 0)), _patient.UserId);

            appointment.AppointmentDate.Should().Be(NewDate);
            appointment.TimeSlotStart.Should().Be(new TimeOnly(9, 0));
            appointment.Status.Should().Be(AppointmentConstants.PendingStatus);
        }

        // staff move a booking; it is CONFIRMED at once
        // OZ-APPT-13 RescheduleAppointment UTC052
        // [UTC052] Type: Normal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is PENDING
        //   Doctor 5 has a shift on the new date
        // Input: Id=500
        //   Date=14/11/2026
        //   SlotStart=10:00
        //   DoctorId=5
        //   OwnerUserId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldConfirm_WhenStaffReschedules()
        {
            var appointment = Existing(AppointmentConstants.PendingStatus, Today.AddDays(5));

            await _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(10, 0)), null);

            appointment.Status.Should().Be(AppointmentConstants.ConfirmedStatus);
        }

        // once confirmed, a patient cannot move it online; only the front desk can
        // OZ-APPT-13 RescheduleAppointment UTC053
        // [UTC053] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Own appointment 500 is CONFIRMED
        //   Doctor 5 has a shift on the new date
        // Input: Id=500
        //   Date=14/11/2026
        //   SlotStart=09:00
        //   DoctorId=5
        //   OwnerUserId="user-patient-15"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This appointment has been confirmed. Please call the clinic to reschedule or cancel it"
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldThrow_WhenPatientReschedulesConfirmed()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today.AddDays(5));

            var act = () => _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(9, 0)), _patient.UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ConfirmedChangedByClinicOnly);
            appointment.AppointmentDate.Should().Be(Today.AddDays(5));
            appointment.Status.Should().Be(AppointmentConstants.ConfirmedStatus);
        }

        // a cancelled appointment cannot be moved
        // OZ-APPT-13 RescheduleAppointment UTC054
        // [UTC054] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CANCELLED
        // Input: Id=500
        //   Date=14/11/2026
        //   SlotStart=09:00
        //   DoctorId=5
        //   OwnerUserId=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Only an appointment that is pending or confirmed can be rescheduled"
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldThrow_WhenNotOpen()
        {
            Existing(AppointmentConstants.CancelledStatus, Today.AddDays(5));

            var act = () => _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(9, 0)), null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.OnlyOpenCanBeRescheduled);
        }

        // the new time is not a free slot
        // OZ-APPT-13 RescheduleAppointment UTC055
        // [UTC055] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is PENDING
        //   Doctor 5 works 08:00-12:00 on the new date
        // Input: Id=500
        //   Date=14/11/2026
        //   SlotStart=13:00
        //   DoctorId=5
        //   OwnerUserId=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This time slot is no longer available. Please choose another time"
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldThrow_WhenNewSlotNotAvailable()
        {
            Existing(AppointmentConstants.PendingStatus, Today.AddDays(5));

            var act = () => _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(13, 0)), null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.SlotNotAvailable);
        }

        // less than 24 hours before the visit, a patient cannot move it online
        // OZ-APPT-13 RescheduleAppointment UTC056
        // [UTC056] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Own appointment 500 is PENDING, less than 24 hours ahead
        // Input: Id=500
        //   Date=14/11/2026
        //   SlotStart=09:00
        //   DoctorId=5
        //   OwnerUserId="user-patient-15"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "It is too close to the appointment time to reschedule online. Please call the clinic"
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldThrow_WhenPatientReschedulesInsideCutoff()
        {
            Existing(AppointmentConstants.PendingStatus, Today.AddDays(1), TimeOnly.MinValue);

            var act = () => _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(9, 0)), _patient.UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.RescheduleDeadlinePassed);
        }

        // cutoff 0 — patient can move a pending visit that already started (not checked in)
        // OZ-APPT-13 RescheduleAppointment UTC057
        // [UTC057] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Own appointment 500 started 30 minutes ago, not checked in
        //   Cancel cutoff is 0 (no limit)
        // Input: Id=500
        //   Date=14/11/2026
        //   SlotStart=09:00
        //   DoctorId=5
        //   OwnerUserId="user-patient-15"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldMove_WhenCutoffZeroAndPendingPastStart()
        {
            _appointmentRepoMock.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.BookingCancelCutoffHours)).ReturnsAsync("0");
            var startedAt = ClinicClock.Now.AddMinutes(-30);
            var appointment = Existing(AppointmentConstants.PendingStatus, DateOnly.FromDateTime(startedAt), TimeOnly.FromDateTime(startedAt));

            await _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(9, 0)), _patient.UserId);

            appointment.AppointmentDate.Should().Be(NewDate);
            appointment.TimeSlotStart.Should().Be(new TimeOnly(9, 0));
            appointment.Status.Should().Be(AppointmentConstants.PendingStatus);
        }
    }

    // CheckInAppointment
    [Trait("Tab", "OZ-APPT-14")]
    public class CheckInAppointmentTests : AppointmentActionTestBase
    {
        // 00:00 has always passed today (a late arrival is checked in any time that day)
        private static readonly TimeOnly Passed = TimeOnly.MinValue;

        public CheckInAppointmentTests()
        {
            SetupDoctorShift(Today, TimeOnly.MinValue, TimeOnly.MaxValue);
        }

        // a confirmed patient of today is checked in and sent to the doctor's room
        // OZ-APPT-14 CheckInAppointment UTC060
        // [UTC060] Type: Normal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CONFIRMED for today
        // Input: Id=500
        //   Priority=null
        //   Reason=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldCheckIn_WhenConfirmedToday()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today, Passed);

            var result = await _service.CheckInAppointmentAsync(Id, null);

            appointment.Status.Should().Be(AppointmentConstants.CheckedInStatus);
            appointment.Priority.Should().Be(PriorityConstants.Normal);
            appointment.CheckInAt.Should().NotBeNull();
            result.RoomId.Should().Be(RoomId);
        }

#if !REPORT_TESTS
        // a patient who comes hours before the appointment time is checked in at once
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldCheckIn_WhenFarAheadOfTime()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today, new TimeOnly(23, 30));

            await _service.CheckInAppointmentAsync(Id, null);

            appointment.Status.Should().Be(AppointmentConstants.CheckedInStatus);
        }
#endif

        // an urgent patient with a reason
        // OZ-APPT-14 CheckInAppointment UTC061
        // [UTC061] Type: Normal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CONFIRMED for today
        // Input: Id=500
        //   Priority=2
        //   Reason="Dau nhieu"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldSetPriority_WhenUrgentWithReason()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today, Passed);

            await _service.CheckInAppointmentAsync(Id, new CheckInRequest { Priority = PriorityConstants.Urgent, Reason = "Dau nhieu" });

            appointment.Priority.Should().Be(PriorityConstants.Urgent);
        }

        // a PENDING booking must be confirmed first
        // OZ-APPT-14 CheckInAppointment UTC062
        // [UTC062] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is PENDING for today
        // Input: Id=500
        //   Priority=null
        //   Reason=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This appointment is not confirmed yet. Please confirm it before check-in"
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldThrow_WhenPending()
        {
            Existing(AppointmentConstants.PendingStatus, Today);

            var act = () => _service.CheckInAppointmentAsync(Id, null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.CheckInNeedsConfirmation);
        }

        // only on the day of the appointment
        // OZ-APPT-14 CheckInAppointment UTC063
        // [UTC063] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CONFIRMED for tomorrow
        // Input: Id=500
        //   Priority=null
        //   Reason=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Check-in is only possible on the day of the appointment"
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldThrow_WhenNotToday()
        {
            Existing(AppointmentConstants.ConfirmedStatus, Today.AddDays(1));

            var act = () => _service.CheckInAppointmentAsync(Id, null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.CheckInWrongDay);
        }
    }

    // SetPriority
    [Trait("Tab", "OZ-APPT-15")]
    public class SetPriorityTests : AppointmentActionTestBase
    {
        // a waiting patient is moved up with a reason
        // OZ-APPT-15 SetPriority UTC064
        // [UTC064] Type: Normal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CHECKED_IN, not examined
        // Input: Id=500
        //   Priority=1 (High)
        //   Reason="Nguoi gia"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task SetPriorityAsync_ShouldChangePriority_WhenWaiting()
        {
            var appointment = Existing(AppointmentConstants.CheckedInStatus, Today);

            await _service.SetPriorityAsync(Id, new SetPriorityRequest { Priority = PriorityConstants.High, Reason = "Nguoi gia" });

            appointment.Priority.Should().Be(PriorityConstants.High);
        }

        // only a patient who is waiting
        // OZ-APPT-15 SetPriority UTC065
        // [UTC065] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CONFIRMED, not checked in
        // Input: Id=500
        //   Priority=1 (High)
        //   Reason="Nguoi gia"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The priority can only be changed while the patient is checked in and waiting"
        [Fact]
        public async Task SetPriorityAsync_ShouldThrow_WhenNotWaiting()
        {
            Existing(AppointmentConstants.ConfirmedStatus, Today);

            var act = () => _service.SetPriorityAsync(Id, new SetPriorityRequest { Priority = PriorityConstants.High, Reason = "Nguoi gia" });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PriorityOnlyForWaiting);
        }

        // a level that does not exist
        // OZ-APPT-15 SetPriority UTC066
        // [UTC066] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CHECKED_IN, not examined
        // Input: Id=500
        //   Priority=5
        //   Reason="x"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Priority must be 0 (normal), 1 (high) or 2 (urgent)"
        [Fact]
        public async Task SetPriorityAsync_ShouldThrow_WhenPriorityInvalid()
        {
            Existing(AppointmentConstants.CheckedInStatus, Today);

            var act = () => _service.SetPriorityAsync(Id, new SetPriorityRequest { Priority = 5, Reason = "x" });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PriorityInvalid);
        }
    }

    // MarkNoShow
    [Trait("Tab", "OZ-APPT-16")]
    public class MarkNoShowTests : AppointmentActionTestBase
    {
        // a checked-in patient who left is marked NO_SHOW
        // OZ-APPT-16 MarkNoShow UTC068
        // [UTC068] Type: Normal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CHECKED_IN, not examined
        // Input: Id=500
        //   Reason="Bo ve"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task MarkNoShowAsync_ShouldMarkNoShow_WhenWaitingAndNotExamined()
        {
            var appointment = Existing(AppointmentConstants.CheckedInStatus, Today);

            var result = await _service.MarkNoShowAsync(Id, new MarkNoShowRequest { Reason = "Bo ve" });

            result.Status.Should().Be(AppointmentConstants.NoShowStatus);
            appointment.Status.Should().Be(AppointmentConstants.NoShowStatus);
        }

        // only a patient who is checked in and waiting
        // OZ-APPT-16 MarkNoShow UTC069
        // [UTC069] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CONFIRMED
        // Input: Id=500
        //   Reason=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Only a patient who is checked in and waiting can be marked as not there"
        [Fact]
        public async Task MarkNoShowAsync_ShouldThrow_WhenNotWaiting()
        {
            Existing(AppointmentConstants.ConfirmedStatus, Today);

            var act = () => _service.MarkNoShowAsync(Id, null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.NoShowOnlyWaiting);
        }

        // the doctor has already started on the patient
        // OZ-APPT-16 MarkNoShow UTC070
        // [UTC070] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CHECKED_IN, examination started
        // Input: Id=500
        //   Reason=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The doctor has already started on this patient; the doctor completes the examination instead"
        [Fact]
        public async Task MarkNoShowAsync_ShouldThrow_WhenAlreadyExamined()
        {
            Existing(AppointmentConstants.CheckedInStatus, Today, examination: new Examination { Id = 50 });

            var act = () => _service.MarkNoShowAsync(Id, null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.NoShowAlreadyExamined);
        }
    }
}
