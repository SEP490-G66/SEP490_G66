using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // ScheduleFollowUp
    [Trait("Tab", "OZ-APPT-21")]
    public class ScheduleFollowUpTests : AppointmentFollowUpTestBase
    {
        // OZ-APPT-21 ScheduleFollowUp UTC091
        // [UTC091] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-user-1"
        //   Appointment 100 has an examination
        // Input: AppointmentId=100
        //   Date=13/11/2026
        //   SlotStart=09:00
        //   Notes="Tái khám theo hẹn"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ScheduleFollowUpAsync_ShouldCreateAppointmentAndLinkToExamination()
        {
            var original = CreateOriginalAppointment();
            var followUpDate = DateOnly.FromDateTime(ClinicClock.Today.AddDays(7));
            var slotStart = new TimeOnly(9, 0);

            _appointmentRepoMock
                .Setup(r => r.GetByIdWithExaminationAsync(OriginalAppointmentId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(original);

            SetupDoctorShift(followUpDate, new TimeOnly(8, 0), new TimeOnly(12, 0));

            Appointment? createdAppointment = null;
            _appointmentRepoMock
                .Setup(r => r.AddAsync(It.IsAny<Appointment>()))
                .Callback<Appointment>(a =>
                {
                    a.Id = 500;
                    createdAppointment = a;
                })
                .Returns(Task.CompletedTask);

            var request = new ScheduleFollowUpRequest
            {
                Date = followUpDate,
                SlotStart = slotStart,
                Notes = "Tái khám theo hẹn"
            };

            var result = await _service.ScheduleFollowUpAsync(OriginalAppointmentId, request, "receptionist-user-1");

            result.Should().NotBeNull();
            createdAppointment.Should().NotBeNull();
            createdAppointment!.ParentAppointmentId.Should().Be(OriginalAppointmentId);
            createdAppointment.AppointmentDate.Should().Be(followUpDate);
            createdAppointment.TimeSlotStart.Should().Be(slotStart);
            createdAppointment.Status.Should().Be(AppointmentConstants.ConfirmedStatus);

            original.Examination!.FollowUpAppointmentId.Should().Be(500);
            original.Examination.FollowUpDate.Should().Be(followUpDate);
            original.Examination.FollowUpNotes.Should().Be("Tái khám theo hẹn");

            _notificationsMock.Verify(n => n.NotifyPatientAsync(original.PatientId,
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.AppointmentConfirmedTitle && c.ReferenceId == "500"),
                It.IsAny<CancellationToken>()), Times.Once);

            _auditLogMock.Verify(a => a.LogAsync(
                AuditConstants.AppointmentFollowUpScheduled,
                AuditConstants.AppointmentEntity,
                "500",
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()), Times.Once);
        }

        // OZ-APPT-21 ScheduleFollowUp UTC092
        // [UTC092] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "staff-1"
        //   Appointment 100 is today
        // Input: AppointmentId=100
        //   Date=06/11/2026
        //   SlotStart=14:00
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Follow-up date must be in the future"
        [Fact]
        public async Task ScheduleFollowUpAsync_ShouldThrowBadRequest_WhenDateIsNotAfterOriginal()
        {
            var original = CreateOriginalAppointment();
            _appointmentRepoMock
                .Setup(r => r.GetByIdWithExaminationAsync(OriginalAppointmentId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(original);

            var request = new ScheduleFollowUpRequest
            {
                Date = original.AppointmentDate, // Same day
                SlotStart = new TimeOnly(14, 0)
            };

            var act = () => _service.ScheduleFollowUpAsync(OriginalAppointmentId, request, "staff-1");

            (await act.Should().ThrowAsync<BadRequestException>())
                .WithMessage(ErrorConstants.ExaminationMessage.FollowUpDateMustBeFuture);
        }

        // OZ-APPT-21 ScheduleFollowUp UTC093
        // [UTC093] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 100 already has follow-up 999
        // Input: AppointmentId=100
        //   Date=13/11/2026
        //   SlotStart=09:00
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "A follow-up appointment has already been scheduled for this visit"
        [Fact]
        public async Task ScheduleFollowUpAsync_ShouldThrowBadRequest_WhenAlreadyScheduled()
        {
            var original = CreateOriginalAppointment();
            original.Examination!.FollowUpAppointmentId = 999;

            _appointmentRepoMock
                .Setup(r => r.GetByIdWithExaminationAsync(OriginalAppointmentId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(original);

            var request = new ScheduleFollowUpRequest
            {
                Date = DateOnly.FromDateTime(ClinicClock.Today.AddDays(7)),
                SlotStart = new TimeOnly(9, 0)
            };

            var act = () => _service.ScheduleFollowUpAsync(OriginalAppointmentId, request, "staff-1");

            (await act.Should().ThrowAsync<BadRequestException>())
                .WithMessage(ErrorConstants.AppointmentMessage.FollowUpAlreadyScheduled);
        }

        // OZ-APPT-21 ScheduleFollowUp UTC094
        // [UTC094] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Appointment 100 is IN_SERVICE
        // Input: AppointmentId=100
        //   Date=11/11/2026
        //   SlotStart=10:00
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ScheduleFollowUpAsync_ShouldAllowScheduling_WhenCurrentAppointmentIsInService()
        {
            // The appointment is currently IN_SERVICE today (doctor is examining the patient right now)
            var original = CreateOriginalAppointment(status: AppointmentConstants.InServiceStatus);
            var followUpDate = DateOnly.FromDateTime(ClinicClock.Today.AddDays(5));
            var slotStart = new TimeOnly(10, 0);

            _appointmentRepoMock
                .Setup(r => r.GetByIdWithExaminationAsync(OriginalAppointmentId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(original);

            SetupDoctorShift(followUpDate, new TimeOnly(8, 0), new TimeOnly(12, 0));

            // HasUnfinishedAppointmentAsync passes excludeAppointmentId = original.Id, returning false
            _appointmentRepoMock
                .Setup(r => r.HasUnfinishedAppointmentAsync(_patient.Id, OriginalAppointmentId))
                .ReturnsAsync(false);

            Appointment? createdAppointment = null;
            _appointmentRepoMock
                .Setup(r => r.AddAsync(It.IsAny<Appointment>()))
                .Callback<Appointment>(a =>
                {
                    a.Id = 501;
                    createdAppointment = a;
                })
                .Returns(Task.CompletedTask);

            var request = new ScheduleFollowUpRequest
            {
                Date = followUpDate,
                SlotStart = slotStart,
                Notes = "Tái khám sau trám tủy"
            };

            var result = await _service.ScheduleFollowUpAsync(OriginalAppointmentId, request, "doctor-user-1");

            result.Should().NotBeNull();
            createdAppointment.Should().NotBeNull();
            createdAppointment!.ParentAppointmentId.Should().Be(OriginalAppointmentId);
        }

        // the signed-in account is not linked to a doctor profile
        // OZ-APPT-21 ScheduleFollowUp UTC095
        // [UTC095] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "not-a-doctor"
        // Input: AppointmentId=100
        //   Date=13/11/2026
        // Expected: Return: F
        //   Exception: ForbiddenException
        //   Log Message: "No doctor profile is linked to this account"
        [Fact]
        public async Task ScheduleFollowUpByDoctorAsync_ShouldThrow_WhenDoctorProfileNotFound()
        {
            var original = CreateOriginalAppointment();
            _appointmentRepoMock
                .Setup(r => r.GetByIdWithExaminationAsync(OriginalAppointmentId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(original);
            _appointmentRepoMock
                .Setup(r => r.GetStaffProfileIdByUserIdAsync("not-a-doctor"))
                .ReturnsAsync((int?)null);

            var request = new ScheduleFollowUpRequest
            {
                Date = DateOnly.FromDateTime(ClinicClock.Today.AddDays(7)),
                SlotStart = new TimeOnly(9, 0)
            };

            var act = () => _service.ScheduleFollowUpByDoctorAsync(OriginalAppointmentId, request, "not-a-doctor");

            (await act.Should().ThrowAsync<ForbiddenException>())
                .WithMessage(ErrorConstants.AppointmentMessage.DoctorProfileNotFound);
        }
    }
}
