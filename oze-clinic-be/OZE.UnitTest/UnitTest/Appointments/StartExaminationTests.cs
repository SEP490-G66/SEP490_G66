using OZE.Application.Helpers;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // StartExamination
    [Trait("Tab", "OZ-APPT-18")]
    public class StartExaminationResumeTests : AppointmentQueueTestBase
    {
        // Logged in as "doctor-user-1", linked to doctor 10
        private new const string DoctorUserId = "doctor-user-1";

        public StartExaminationResumeTests()
        {
            _appointmentRepoMock
                .Setup(r => r.GetStaffProfileIdByUserIdAsync(DoctorUserId))
                .ReturnsAsync(DoctorId);
        }

        // The appointment stays IN_SERVICE while the patient is at imaging (older visits may still be CHECKED_IN)
        // OZ-APPT-18 StartExamination UTC076
        // [UTC076] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Appointment 200 is CHECKED_IN, back from X-ray
        // Input: Id=200
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task StartExaminationAsync_ShouldResumeExistingExamination_WhenReturningFromImaging()
        {
            var status = AppointmentConstants.CheckedInStatus;
            // Arrange
            var existingExam = new Examination
            {
                Id = 77,
                AppointmentId = 200,
                PatientId = 55,
                DoctorId = DoctorId,
                ExaminationStatus = ExaminationConstants.InProgress,
                ChiefComplaint = "Toothache"
            };

            var appointment = new Appointment
            {
                Id = 200,
                PatientId = 55,
                DoctorId = DoctorId,
                Status = status,
                AppointmentDate = Today,
                Examination = existingExam
            };

            _appointmentRepoMock
                .Setup(r => r.GetByIdWithExaminationAsync(200, It.IsAny<CancellationToken>()))
                .ReturnsAsync(appointment);

            _appointmentRepoMock
                .Setup(r => r.HasAppointmentInServiceAsync(DoctorId, Today, It.IsAny<long>()))
                .ReturnsAsync(false);

            // Act
            var response = await _service.StartExaminationAsync(200, DoctorUserId);

            // Assert
            response.ExaminationId.Should().Be(77);
            appointment.Status.Should().Be(AppointmentConstants.InServiceStatus);

            _appointmentRepoMock.Verify(r => r.UpdateAsync(appointment), Times.Once);
            _queueServiceMock.Verify(q => q.UpdateStatusAsync(200, "Examination", "IN_PROGRESS", It.IsAny<CancellationToken>()), Times.Once);
        }
    }

    // StartExamination
    [Trait("Tab", "OZ-APPT-18")]
    public class StartExaminationTests : StartExaminationTestBase
    {
        // OZ-APPT-18 StartExamination UTC077
        // [UTC077] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Appointment 100 is CHECKED_IN
        // Input: Id=100
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task StartExaminationAsync_ShouldCreateOneExamination_WhenCheckedInForThisDoctor()
        {
            ArrangeAppointment(AppointmentConstants.CheckedInStatus);
            Examination? saved = null;
            _appointmentRepositoryMock
                .Setup(r => r.SaveStartedExaminationAsync(It.IsAny<Appointment>(), It.IsAny<Examination>(), It.IsAny<CancellationToken>()))
                .Callback<Appointment, Examination, CancellationToken>((appointment, examination, _) =>
                {
                    saved = examination;
                    examination.Id = 55;
                    appointment.Status.Should().Be(AppointmentConstants.InServiceStatus);
                })
                .Returns(Task.CompletedTask);

            var result = await _service.StartExaminationAsync(100, DoctorUserId);

            result.ExaminationId.Should().Be(55);
            result.AppointmentId.Should().Be(100);
            result.PatientId.Should().Be(20);
            result.DoctorId.Should().Be(DoctorId);
            result.ExaminationStatus.Should().Be(ExaminationConstants.InProgress);
            result.AppointmentStatus.Should().Be(AppointmentConstants.InServiceStatus);
            saved.Should().NotBeNull();
            saved!.PatientId.Should().Be(20);
            saved.DoctorId.Should().Be(DoctorId);
            saved.ExaminationStatus.Should().Be(ExaminationConstants.InProgress);
            _appointmentRepositoryMock.Verify(
                r => r.SaveStartedExaminationAsync(It.IsAny<Appointment>(), It.IsAny<Examination>(), It.IsAny<CancellationToken>()),
                Times.Once);
            _auditLogServiceMock.Verify(a => a.LogAsync(AuditConstants.AppointmentExaminationStarted, AuditConstants.AppointmentEntity,
                "100", It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()), Times.Once);
        }

        // Every status other than CHECKED_IN is refused
        // OZ-APPT-18 StartExamination UTC078
        // [UTC078] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Appointment 100 is not CHECKED_IN (any other status)
        // Input: Id=100
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Only a checked-in appointment can be started"
        [Fact]
        public async Task StartExaminationAsync_ShouldReject_WhenNotCheckedIn()
        {
            var statuses = new[]
            {
                AppointmentConstants.PendingStatus, AppointmentConstants.ConfirmedStatus, AppointmentConstants.InServiceStatus,
                AppointmentConstants.CompletedStatus, AppointmentConstants.CancelledStatus, AppointmentConstants.NoShowStatus
            };

            foreach (var status in statuses)
            {
                ArrangeAppointment(status);

                var act = () => _service.StartExaminationAsync(100, DoctorUserId);

                (await act.Should().ThrowAsync<BadRequestException>())
                    .WithMessage(ErrorConstants.AppointmentMessage.OnlyCheckedInCanBeStarted);
            }
            _appointmentRepositoryMock.Verify(
                r => r.SaveStartedExaminationAsync(It.IsAny<Appointment>(), It.IsAny<Examination>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        // OZ-APPT-18 StartExamination UTC079
        // [UTC079] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Appointment 100 belongs to another doctor
        // Input: Id=100
        // Expected: Return: F
        //   Exception: ForbiddenException
        //   Log Message: "You can only examine your own appointments"
        [Fact]
        public async Task StartExaminationAsync_ShouldReject_WhenTheDoctorIsNotAssigned()
        {
            ArrangeAppointment(AppointmentConstants.CheckedInStatus, doctorId: 8);

            var act = () => _service.StartExaminationAsync(100, DoctorUserId);

            (await act.Should().ThrowAsync<ForbiddenException>())
                .WithMessage(ErrorConstants.AppointmentMessage.NotAssignedDoctor);
            _appointmentRepositoryMock.Verify(
                r => r.SaveStartedExaminationAsync(It.IsAny<Appointment>(), It.IsAny<Examination>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        // OZ-APPT-18 StartExamination UTC080
        // [UTC080] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Appointment 100 does not exist
        // Input: Id=100
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Appointment not found in system"
        [Fact]
        public async Task StartExaminationAsync_ShouldReturnNotFound_WhenAppointmentDoesNotExist()
        {
            _appointmentRepositoryMock
                .Setup(r => r.GetByIdWithDetailsAsync(100, It.IsAny<CancellationToken>()))
                .ReturnsAsync((Appointment?)null);

            var act = () => _service.StartExaminationAsync(100, DoctorUserId);

            (await act.Should().ThrowAsync<NotFoundException>())
                .WithMessage(ErrorConstants.AppointmentMessage.AppointmentNotFound);
        }

        // OZ-APPT-18 StartExamination UTC081
        // [UTC081] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Account has no doctor profile
        // Input: Id=100
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "No doctor profile is linked to this account"
        [Fact]
        public async Task StartExaminationAsync_ShouldReturnNotFound_WhenTheAccountHasNoDoctorProfile()
        {
            _appointmentRepositoryMock
                .Setup(r => r.GetStaffProfileIdByUserIdAsync(DoctorUserId))
                .ReturnsAsync((int?)null);

            var act = () => _service.StartExaminationAsync(100, DoctorUserId);

            (await act.Should().ThrowAsync<NotFoundException>())
                .WithMessage(ErrorConstants.AppointmentMessage.DoctorProfileNotFound);
            _appointmentRepositoryMock.Verify(
                r => r.GetByIdWithDetailsAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }
    }
}
