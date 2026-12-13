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

    // OZ-APPT-12 CancelAppointment (UTCID01 is in CancelAppointmentTests)
    [Trait("Tab", "OZ-APPT-12")]
    public class CancelAppointmentRuleTests : AppointmentActionTestBase
    {
        private static CancelAppointmentRequest Reason(string reason = " Ban viec ") => new() { Reason = reason };

        // UTCID02 (N): staff cancel a confirmed appointment; the reason is kept and logged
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

        // UTCID03 (N): a patient cancels their own PENDING booking well before the time
        [Fact]
        public async Task CancelAppointmentAsync_ShouldCancel_WhenPatientCancelsOwnPendingInTime()
        {
            Existing(AppointmentConstants.PendingStatus, Today.AddDays(5));

            var result = await _service.CancelAppointmentAsync(Id, Reason(), _patient.UserId, _patient.UserId);

            result.Status.Should().Be(AppointmentConstants.CancelledStatus);
        }

        // UTCID04 (A): no reason
        [Fact]
        public async Task CancelAppointmentAsync_ShouldThrow_WhenReasonEmpty()
        {
            var act = () => _service.CancelAppointmentAsync(Id, Reason("  "), "receptionist-1", null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ReasonRequired);
        }

        // UTCID05 (A): a finished appointment cannot be cancelled
        [Fact]
        public async Task CancelAppointmentAsync_ShouldThrow_WhenNotOpen()
        {
            Existing(AppointmentConstants.CompletedStatus, Today);

            var act = () => _service.CancelAppointmentAsync(Id, Reason(), "receptionist-1", null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.OnlyOpenCanBeCancelled);
        }

        // UTCID06 (N): a patient can cancel a confirmed appointment online before the cutoff
        [Fact]
        public async Task CancelAppointmentAsync_ShouldCancel_WhenPatientCancelsConfirmed()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today.AddDays(5));

            var result = await _service.CancelAppointmentAsync(Id, Reason(), _patient.UserId, _patient.UserId);

            result.Status.Should().Be(AppointmentConstants.CancelledStatus);
            appointment.CancellationReason.Should().Be("Ban viec");
            _notificationsMock.Verify(n => n.NotifyRolesAsync(
                It.Is<IReadOnlyCollection<string>>(roles => roles.Contains(RoleConstants.ReceptionistRole)),
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.PatientCancelledTitle),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            // The doctor is never told about a cancelled appointment
            _notificationsMock.Verify(n => n.NotifyStaffAsync(It.IsAny<int?>(), It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID07 (B): less than 24 hours before the visit, a patient cannot cancel online
        [Fact]
        public async Task CancelAppointmentAsync_ShouldThrow_WhenPatientCancelsInsideCutoff()
        {
            Existing(AppointmentConstants.PendingStatus, Today.AddDays(1), TimeOnly.MinValue);

            var act = () => _service.CancelAppointmentAsync(Id, Reason(), _patient.UserId, _patient.UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.CancelDeadlinePassed);
        }

        // UTCID08 (B): cutoff 0 means no limit — patient can cancel even when the visit is only 1 hour away
        [Fact]
        public async Task CancelAppointmentAsync_ShouldCancel_WhenCutoffZeroAndVisitInOneHour()
        {
            _appointmentRepoMock.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.BookingCancelCutoffHours)).ReturnsAsync("0");
            var startsAt = ClinicClock.Now.AddHours(1);
            Existing(AppointmentConstants.PendingStatus, DateOnly.FromDateTime(startsAt), TimeOnly.FromDateTime(startsAt));

            var result = await _service.CancelAppointmentAsync(Id, Reason(), _patient.UserId, _patient.UserId);

            result.Status.Should().Be(AppointmentConstants.CancelledStatus);
        }

        // UTCID09 (A): after check-in a patient cannot cancel online
        [Fact]
        public async Task CancelAppointmentAsync_ShouldThrow_WhenPatientCancelsCheckedIn()
        {
            Existing(AppointmentConstants.CheckedInStatus, Today);

            var act = () => _service.CancelAppointmentAsync(Id, Reason(), _patient.UserId, _patient.UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.OnlyOpenCanBeCancelled);
        }
    }

    // OZ-APPT-13 RescheduleAppointment (UTCID01 is in RescheduleAppointmentTests)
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

        // UTCID02 (N): the patient moves their own booking; it goes back to PENDING for the desk to confirm
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldMoveAndKeepPending_WhenPatientReschedules()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today.AddDays(5));

            await _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(9, 0)), _patient.UserId);

            appointment.AppointmentDate.Should().Be(NewDate);
            appointment.TimeSlotStart.Should().Be(new TimeOnly(9, 0));
            appointment.Status.Should().Be(AppointmentConstants.PendingStatus);
        }

        // UTCID02b (N): a patient who has been seen before moves a confirmed booking: back to PENDING too (no returning-patient
        // shortcut). The desk is asked to call with a text naming nobody; the doctor is told nothing (no new visit, no visit moved away)
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldGoBackToPending_AndNotTellTheDoctor_WhenPatientReschedules()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today.AddDays(5));

            await _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(9, 0)), _patient.UserId);

            appointment.AppointmentDate.Should().Be(NewDate);
            appointment.Status.Should().Be(AppointmentConstants.PendingStatus);
            _notificationsMock.Verify(n => n.NotifyStaffAsync(It.IsAny<int?>(), It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Never);
            _notificationsMock.Verify(n => n.NotifyRolesAsync(It.IsAny<IReadOnlyCollection<string>>(),
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.PatientRescheduledTitle
                    && !c.Message.Contains(_patient.FullName) && !c.Message.Contains(_patient.PatientCode)
                    && c.ReferenceType == NotificationConstants.Reference.Appointment && c.ReferenceId == Id.ToString()),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02c (N): the receptionist moves the booking for the patient: CONFIRMED at once; the patient's text names no doctor
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldConfirmAndTellPatientWithoutDoctorName_WhenStaffReschedules()
        {
            var appointment = Existing(AppointmentConstants.PendingStatus, Today.AddDays(5));

            await _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(9, 0)), null);

            appointment.Status.Should().Be(AppointmentConstants.ConfirmedStatus);
            _notificationsMock.Verify(n => n.NotifyPatientAsync(_patient.Id,
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.AppointmentRescheduledTitle && !c.Message.Contains("Le Thu Ha")),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID09 (A): the new time overlaps another appointment of the same patient (a plan session, say)
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldThrow_WhenPatientBusyAtNewTime()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today.AddDays(5));
            _appointmentRepoMock.Setup(r => r.HasPatientOverlapAsync(_patient.Id, NewDate, new TimeOnly(10, 0), new TimeOnly(10, 30), Id)).ReturnsAsync(true);

            var act = () => _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(10, 0)), null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientTimeOverlap);
            appointment.AppointmentDate.Should().Be(Today.AddDays(5));
        }

        // UTCID03 (N): staff move a booking; it is CONFIRMED at once
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldConfirm_WhenStaffReschedules()
        {
            var appointment = Existing(AppointmentConstants.PendingStatus, Today.AddDays(5));

            await _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(10, 0)), null);

            appointment.Status.Should().Be(AppointmentConstants.ConfirmedStatus);
        }

        // UTCID08 (A): a patient cannot change the services of a confirmed appointment; only its time
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldThrow_WhenPatientChangesServicesOfConfirmed()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today.AddDays(5));
            var request = To(new TimeOnly(9, 0));
            request.ServiceId = new List<int>();

            var act = () => _service.RescheduleAppointmentAsync(Id, request, _patient.UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ServicesLockedAfterConfirm);
            appointment.Status.Should().Be(AppointmentConstants.ConfirmedStatus);
        }

        // UTCID09 (N): a patient changes the services of a booking still waiting for confirmation
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldChangeServices_WhenPatientReschedulesPending()
        {
            Existing(AppointmentConstants.PendingStatus, Today.AddDays(5));
            var request = To(new TimeOnly(9, 0));
            request.ServiceId = new List<int>();

            await _service.RescheduleAppointmentAsync(Id, request, _patient.UserId);

            _appointmentRepoMock.Verify(r => r.ReplaceServiceItems(It.IsAny<Appointment>(), It.IsAny<IEnumerable<AppointmentServiceItem>>()), Times.Once);
        }

        // UTCID04 (N): a patient can move a confirmed appointment online before the cutoff; it goes back to PENDING. The desk
        // is told; the doctor is not (a visit the patient moves is never announced to the doctor)
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldMoveToPending_WhenPatientReschedulesConfirmed()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today.AddDays(5));

            await _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(9, 0)), _patient.UserId);

            appointment.AppointmentDate.Should().Be(NewDate);
            appointment.TimeSlotStart.Should().Be(new TimeOnly(9, 0));
            appointment.Status.Should().Be(AppointmentConstants.PendingStatus);
            _notificationsMock.Verify(n => n.NotifyRolesAsync(
                It.Is<IReadOnlyCollection<string>>(roles => roles.Contains(RoleConstants.ReceptionistRole)),
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.PatientRescheduledTitle),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            _notificationsMock.Verify(n => n.NotifyStaffAsync(It.IsAny<int?>(), It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID05 (A): a cancelled appointment cannot be moved
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldThrow_WhenNotOpen()
        {
            Existing(AppointmentConstants.CancelledStatus, Today.AddDays(5));

            var act = () => _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(9, 0)), null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.OnlyOpenCanBeRescheduled);
        }

        // UTCID06 (A): the new time is not a free slot
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldThrow_WhenNewSlotNotAvailable()
        {
            Existing(AppointmentConstants.PendingStatus, Today.AddDays(5));

            var act = () => _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(13, 0)), null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.SlotNotAvailable);
        }

        // UTCID07 (B): less than 24 hours before the visit, a patient cannot move it online
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldThrow_WhenPatientReschedulesInsideCutoff()
        {
            Existing(AppointmentConstants.PendingStatus, Today.AddDays(1), TimeOnly.MinValue);

            var act = () => _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(9, 0)), _patient.UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.RescheduleDeadlinePassed);
        }

        // UTCID08 (B): cutoff 0 — patient can move a confirmed visit that already started (not checked in)
        [Fact]
        public async Task RescheduleAppointmentAsync_ShouldMoveToPending_WhenCutoffZeroAndConfirmedPastStart()
        {
            _appointmentRepoMock.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.BookingCancelCutoffHours)).ReturnsAsync("0");
            var startedAt = ClinicClock.Now.AddMinutes(-30);
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, DateOnly.FromDateTime(startedAt), TimeOnly.FromDateTime(startedAt));

            await _service.RescheduleAppointmentAsync(Id, To(new TimeOnly(9, 0)), _patient.UserId);

            appointment.AppointmentDate.Should().Be(NewDate);
            appointment.TimeSlotStart.Should().Be(new TimeOnly(9, 0));
            appointment.Status.Should().Be(AppointmentConstants.PendingStatus);
        }
    }

    // OZ-APPT-14 CheckInAppointment
    [Trait("Tab", "OZ-APPT-14")]
    public class CheckInAppointmentTests : AppointmentActionTestBase
    {
        // 00:00 has always passed today, so the patient is never too early (a late arrival is checked in any time that day)
        private static readonly TimeOnly Passed = TimeOnly.MinValue;

        public CheckInAppointmentTests()
        {
            SetupDoctorShift(Today, TimeOnly.MinValue, TimeOnly.MaxValue);
            _appointmentRepoMock.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.CheckInEarlyMinutes)).ReturnsAsync("30");
        }

        // UTCID10 (A): TC20 - more than CheckIn.EarlyMinutes before the time (23:59 with no early window) is too early
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldThrow_WhenTooEarly()
        {
            // At 10:00 clinic time, so 23:59 is still ahead even when the suite runs in the last minute of the day
            using var clock = ClinicClock.Use(Today.ToDateTime(new TimeOnly(10, 0)));
            _appointmentRepoMock.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.CheckInEarlyMinutes)).ReturnsAsync("0");
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today, new TimeOnly(23, 59));

            var act = () => _service.CheckInAppointmentAsync(Id, null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(string.Format(ErrorConstants.AppointmentMessage.CheckInTooEarly, 0));
            appointment.Status.Should().Be(AppointmentConstants.ConfirmedStatus);
        }

        // UTCID01 (N): a confirmed patient of today is checked in and sent to the doctor's room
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

        // UTCID11 (N): a booking without an account, nothing picked: the provisional record becomes a real one with a real code
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldMakeProvisionalRecordReal_WhenNoLinkGiven()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today, Passed);
            _patient.IsProvisional = true;
            _patient.PatientCode = "TAM-261129-000001";
            _registrationRepoMock.Setup(r => r.NextPatientCodeAsync(It.IsAny<CancellationToken>())).ReturnsAsync("BN000321");

            var result = await _service.CheckInAppointmentAsync(Id, null);

            _patient.IsProvisional.Should().BeFalse();
            _patient.PatientCode.Should().Be("BN000321");
            appointment.PatientId.Should().Be(_patient.Id);
            result.PatientProvisional.Should().BeFalse();
        }

        // UTCID12 (N): the receptionist links the visit to the existing record; the provisional one is removed
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldLinkToExistingRecord_AndRemoveProvisional()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today, Passed);
            _patient.IsProvisional = true;
            var real = new Patient { Id = 900, PatientCode = "BN-200101-000900", FullName = "Nguyen Van A" };
            _appointmentRepoMock.Setup(r => r.GetPatientByIdAsync(900)).ReturnsAsync(real);

            await _service.CheckInAppointmentAsync(Id, new CheckInRequest { LinkPatientId = 900 });

            appointment.PatientId.Should().Be(900);
            appointment.Patient.Should().BeSameAs(real);
            _patient.DeletedAt.Should().NotBeNull();
            appointment.Status.Should().Be(AppointmentConstants.CheckedInStatus);
        }

        // UTCID13 (A): the existing record already has another open visit
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldThrow_WhenLinkedRecordHasOpenVisit()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today, Passed);
            _patient.IsProvisional = true;
            _appointmentRepoMock.Setup(r => r.GetPatientByIdAsync(900)).ReturnsAsync(new Patient { Id = 900, PatientCode = "BN-1" });
            _appointmentRepoMock.Setup(r => r.HasUnfinishedAppointmentAsync(900, Id)).ReturnsAsync(true);

            var act = () => _service.CheckInAppointmentAsync(Id, new CheckInRequest { LinkPatientId = 900 });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientHasUnfinishedAppointment);
            appointment.Status.Should().Be(AppointmentConstants.ConfirmedStatus);
            _patient.IsProvisional.Should().BeTrue();
        }

        // UTCID14 (A): a visit of a real record cannot be moved to another record at check-in
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldThrow_WhenLinkingRealRecord()
        {
            Existing(AppointmentConstants.ConfirmedStatus, Today, Passed);

            var act = () => _service.CheckInAppointmentAsync(Id, new CheckInRequest { LinkPatientId = 900 });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientNotProvisional);
        }

        // UTCID02 (N): an urgent patient with a reason
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldSetPriority_WhenUrgentWithReason()
        {
            var appointment = Existing(AppointmentConstants.ConfirmedStatus, Today, Passed);

            await _service.CheckInAppointmentAsync(Id, new CheckInRequest { Priority = PriorityConstants.Urgent, Reason = "Dau nhieu" });

            appointment.Priority.Should().Be(PriorityConstants.Urgent);
        }

        // UTCID03 (A): a PENDING booking must be confirmed first
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldThrow_WhenPending()
        {
            Existing(AppointmentConstants.PendingStatus, Today);

            var act = () => _service.CheckInAppointmentAsync(Id, null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.CheckInNeedsConfirmation);
        }

        // UTCID04 (A): only on the day of the appointment
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldThrow_WhenNotToday()
        {
            Existing(AppointmentConstants.ConfirmedStatus, Today.AddDays(1));

            var act = () => _service.CheckInAppointmentAsync(Id, null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.CheckInWrongDay);
        }

        // UTCID05 (A): a priority above normal needs a reason
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldThrow_WhenHighPriorityWithoutReason()
        {
            Existing(AppointmentConstants.ConfirmedStatus, Today, Passed);

            var act = () => _service.CheckInAppointmentAsync(Id, new CheckInRequest { Priority = PriorityConstants.High });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PriorityReasonRequired);
        }

        // UTCID06 (A): the appointment does not exist
        [Fact]
        public async Task CheckInAppointmentAsync_ShouldThrow_WhenNotFound()
        {
            var act = () => _service.CheckInAppointmentAsync(999, null);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.AppointmentNotFound);
        }
    }

    // OZ-APPT-15 SetPriority
    [Trait("Tab", "OZ-APPT-15")]
    public class SetPriorityTests : AppointmentActionTestBase
    {
        // UTCID01 (N): a waiting patient is moved up with a reason
        [Fact]
        public async Task SetPriorityAsync_ShouldChangePriority_WhenWaiting()
        {
            var appointment = Existing(AppointmentConstants.CheckedInStatus, Today);

            await _service.SetPriorityAsync(Id, new SetPriorityRequest { Priority = PriorityConstants.High, Reason = "Nguoi gia" });

            appointment.Priority.Should().Be(PriorityConstants.High);
        }

        // UTCID02 (A): only a patient who is waiting
        [Fact]
        public async Task SetPriorityAsync_ShouldThrow_WhenNotWaiting()
        {
            Existing(AppointmentConstants.ConfirmedStatus, Today);

            var act = () => _service.SetPriorityAsync(Id, new SetPriorityRequest { Priority = PriorityConstants.High, Reason = "Nguoi gia" });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PriorityOnlyForWaiting);
        }

        // UTCID03 (A): a level that does not exist
        [Fact]
        public async Task SetPriorityAsync_ShouldThrow_WhenPriorityInvalid()
        {
            Existing(AppointmentConstants.CheckedInStatus, Today);

            var act = () => _service.SetPriorityAsync(Id, new SetPriorityRequest { Priority = 5, Reason = "x" });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PriorityInvalid);
        }
    }

    // OZ-APPT-16 MarkNoShow
    [Trait("Tab", "OZ-APPT-16")]
    public class MarkNoShowTests : AppointmentActionTestBase
    {
        // UTCID01 (N): a checked-in patient who left is marked NO_SHOW
        [Fact]
        public async Task MarkNoShowAsync_ShouldMarkNoShow_WhenWaitingAndNotExamined()
        {
            var appointment = Existing(AppointmentConstants.CheckedInStatus, Today);

            var result = await _service.MarkNoShowAsync(Id, new MarkNoShowRequest { Reason = "Bo ve" });

            result.Status.Should().Be(AppointmentConstants.NoShowStatus);
            appointment.Status.Should().Be(AppointmentConstants.NoShowStatus);
        }

        // UTCID02 (A): only a patient who is checked in and waiting
        [Fact]
        public async Task MarkNoShowAsync_ShouldThrow_WhenNotWaiting()
        {
            Existing(AppointmentConstants.ConfirmedStatus, Today);

            var act = () => _service.MarkNoShowAsync(Id, null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.NoShowOnlyWaiting);
        }

        // UTCID03 (A): the doctor has already started on the patient
        [Fact]
        public async Task MarkNoShowAsync_ShouldThrow_WhenAlreadyExamined()
        {
            Existing(AppointmentConstants.CheckedInStatus, Today, examination: new Examination { Id = 50 });

            var act = () => _service.MarkNoShowAsync(Id, null);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.NoShowAlreadyExamined);
        }
    }
}
