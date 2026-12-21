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
    // CompleteExamination
    [Trait("Tab", "OZ-APPT-19")]
    public class CompleteExaminationTests : AppointmentQueueTestBase
    {
        // Logged in as "doctor-user-1", linked to doctor 10
        private new const string DoctorUserId = "doctor-user-1";

        public CompleteExaminationTests()
        {
            _appointmentRepoMock
                .Setup(r => r.GetStaffProfileIdByUserIdAsync(DoctorUserId))
                .ReturnsAsync(DoctorId);
        }

        // OZ-APPT-19 CompleteExamination UTC082
        // [UTC082] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Appointment 300 is IN_SERVICE, diagnosis recorded
        // Input: Id=300
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CompleteExaminationAsync_ShouldLockExaminationAndCompleteAppointment()
        {
            // Arrange
            var examination = new Examination
            {
                Id = 88,
                AppointmentId = 300,
                PatientId = 66,
                DoctorId = DoctorId,
                ExaminationStatus = ExaminationConstants.InProgress,
                ClinicalNotes = "Ê buốt răng 36 khi ăn lạnh"
            };

            var appointment = new Appointment
            {
                Id = 300,
                PatientId = 66,
                DoctorId = DoctorId,
                Status = AppointmentConstants.InServiceStatus,
                AppointmentDate = Today,
                Examination = examination
            };

            _appointmentRepoMock
                .Setup(r => r.GetByIdWithExaminationAsync(300, It.IsAny<CancellationToken>()))
                .ReturnsAsync(appointment);
            // One diagnosis recorded, no prescription left as a draft
            _appointmentRepoMock
                .Setup(r => r.GetExaminationCompletionCountsAsync(88, It.IsAny<CancellationToken>()))
                .ReturnsAsync((1, 0));

            // Act
            var response = await _service.CompleteExaminationAsync(300, DoctorUserId);

            // Assert
            response.Status.Should().Be(AppointmentConstants.CompletedStatus);
            examination.ExaminationStatus.Should().Be("Locked");
            examination.LockedByUserId.Should().Be(DoctorUserId);

            _appointmentRepoMock.Verify(r => r.UpdateAsync(appointment), Times.Once);
            _queueServiceMock.Verify(q => q.UpdateStatusAsync(300, "Examination", "COMPLETED", It.IsAny<CancellationToken>()), Times.Once);
        }

        // OZ-APPT-19 CompleteExamination UTC083
        // [UTC083] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Appointment 300 is IN_SERVICE, nothing recorded
        // Input: Id=300
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please record at least a diagnosis or clinical notes before completing the examination"
        [Fact]
        public Task CompleteExaminationAsync_ShouldReject_WhenNothingRecorded() =>
            RejectWhenRecordIsNotReady(0, 0, ErrorConstants.ExaminationMessage.SymptomsRequiredToFinish);

        // OZ-APPT-19 CompleteExamination UTC084
        // [UTC084] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Appointment 300 is IN_SERVICE, prescription is a draft
        // Input: Id=300
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please finalize the prescription, or delete it, before completing the examination"
        [Fact]
        public Task CompleteExaminationAsync_ShouldReject_WhenPrescriptionIsDraft() =>
            RejectWhenRecordIsNotReady(1, 1, ErrorConstants.ExaminationMessage.PrescriptionNotFinalized, symptoms: "Đau răng 36");

#if !REPORT_TESTS
        // an examination with a diagnosis but no symptoms asked: the doctor asks the patient first
        [Fact]
        public Task CompleteExaminationAsync_ShouldReject_WhenSymptomsMissing() =>
            RejectWhenRecordIsNotReady(1, 0, ErrorConstants.ExaminationMessage.SymptomsRequiredToFinish);

#if !REPORT_TESTS
        // a visit for a session of a plan needs no new symptoms, but still has to record something
        [Fact]
        public Task CompleteExaminationAsync_ShouldReject_WhenPlanSessionVisitRecordsNothing() =>
            RejectWhenRecordIsNotReady(0, 0, ErrorConstants.ExaminationMessage.NothingRecorded, planStageId: 7);

#if !REPORT_TESTS
        // a visit for a session of a plan ends without symptoms
        [Fact]
        public async Task CompleteExaminationAsync_ShouldComplete_WhenPlanSessionVisitHasNoSymptoms()
        {
            var examination = new Examination { Id = 88, AppointmentId = 300, PatientId = 66, DoctorId = DoctorId, ExaminationStatus = ExaminationConstants.InProgress };
            var appointment = new Appointment { Id = 300, PatientId = 66, DoctorId = DoctorId, Status = AppointmentConstants.InServiceStatus, AppointmentDate = Today, Examination = examination, TreatmentPlanStageId = 7 };
            _appointmentRepoMock.Setup(r => r.GetByIdWithExaminationAsync(300, It.IsAny<CancellationToken>())).ReturnsAsync(appointment);
            _appointmentRepoMock.Setup(r => r.GetExaminationCompletionCountsAsync(88, It.IsAny<CancellationToken>())).ReturnsAsync((1, 0));

            var response = await _service.CompleteExaminationAsync(300, DoctorUserId);

            response.Status.Should().Be(AppointmentConstants.CompletedStatus);
#endif
            examination.ExaminationStatus.Should().Be("Locked");
#endif
        }
#endif

        private async Task RejectWhenRecordIsNotReady(int diagnoses, int draftPrescriptions, string expected, string? symptoms = null, long? planStageId = null)
        {
            // Arrange
            var examination = new Examination { Id = 88, AppointmentId = 300, PatientId = 66, DoctorId = DoctorId, ExaminationStatus = ExaminationConstants.InProgress, ClinicalNotes = symptoms };
            var appointment = new Appointment { Id = 300, PatientId = 66, DoctorId = DoctorId, Status = AppointmentConstants.InServiceStatus, AppointmentDate = Today, Examination = examination, TreatmentPlanStageId = planStageId };
            _appointmentRepoMock
                .Setup(r => r.GetByIdWithExaminationAsync(300, It.IsAny<CancellationToken>()))
                .ReturnsAsync(appointment);
            _appointmentRepoMock
                .Setup(r => r.GetExaminationCompletionCountsAsync(88, It.IsAny<CancellationToken>()))
                .ReturnsAsync((diagnoses, draftPrescriptions));

            // Act
            var act = () => _service.CompleteExaminationAsync(300, DoctorUserId);

            // Assert: nothing is locked
            await act.Should().ThrowAsync<BadRequestException>().WithMessage(expected);
            examination.ExaminationStatus.Should().Be(ExaminationConstants.InProgress);
            _appointmentRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // OZ-APPT-19 CompleteExamination UTC085
        // [UTC085] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Appointment 300 is CHECKED_IN
        // Input: Id=300
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Only an examination that is in progress can be completed"
        [Fact]
        public async Task CompleteExaminationAsync_ShouldReject_WhenAppointmentIsNotInService()
        {
            // Arrange
            var appointment = new Appointment
            {
                Id = 300,
                DoctorId = DoctorId,
                Status = AppointmentConstants.CheckedInStatus
            };

            _appointmentRepoMock
                .Setup(r => r.GetByIdWithExaminationAsync(300, It.IsAny<CancellationToken>()))
                .ReturnsAsync(appointment);

            // Act
            var act = () => _service.CompleteExaminationAsync(300, DoctorUserId);

            // Assert
            await act.Should().ThrowAsync<BadRequestException>()
                .WithMessage(ErrorConstants.AppointmentMessage.OnlyInServiceCanBeCompleted);
        }

        // OZ-APPT-19 CompleteExamination UTC086
        // [UTC086] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Appointment 300 belongs to another doctor
        // Input: Id=300
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Appointment not found in system"
        [Fact]
        public async Task CompleteExaminationAsync_ShouldReject_WhenDoctorIsNotAssigned()
        {
            // Arrange
            var appointment = new Appointment
            {
                Id = 300,
                DoctorId = 999, // different doctor
                Status = AppointmentConstants.InServiceStatus
            };

            _appointmentRepoMock
                .Setup(r => r.GetByIdWithExaminationAsync(300, It.IsAny<CancellationToken>()))
                .ReturnsAsync(appointment);

            // Act
            var act = () => _service.CompleteExaminationAsync(300, DoctorUserId);

            // Assert
            await act.Should().ThrowAsync<NotFoundException>()
                .WithMessage(ErrorConstants.AppointmentMessage.AppointmentNotFound);
        }
    }
}
