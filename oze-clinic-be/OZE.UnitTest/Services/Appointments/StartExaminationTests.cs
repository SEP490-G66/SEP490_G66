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
    // OZ-APPT-18 StartExamination
    [Trait("Tab", "OZ-APPT-18")]
    public class StartExaminationResumeTests : AppointmentQueueTestBase
    {
        // The appointment stays IN_SERVICE while the patient is at imaging (older visits may still be CHECKED_IN)
        [Theory]
        [InlineData(AppointmentConstants.InServiceStatus)]
        [InlineData(AppointmentConstants.CheckedInStatus)]
        public async Task StartExaminationAsync_ShouldResumeExistingExamination_WhenReturningFromImaging(string status)
        {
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

        private Appointment CheckedInWithEntry(string entryStatus)
        {
            var appointment = new Appointment
            {
                Id = 201, PatientId = 55, DoctorId = DoctorId, Status = AppointmentConstants.CheckedInStatus, AppointmentDate = Today
            };
            _appointmentRepoMock.Setup(r => r.GetByIdWithExaminationAsync(201, It.IsAny<CancellationToken>())).ReturnsAsync(appointment);
            _appointmentRepoMock.Setup(r => r.HasAppointmentInServiceAsync(DoctorId, Today, It.IsAny<long>())).ReturnsAsync(false);
            _queueServiceMock.Setup(q => q.GetActiveEntryAsync(201, QueueConstants.ExaminationType, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new QueueEntry { Id = 5, AppointmentId = 201, QueueType = QueueConstants.ExaminationType, Status = entryStatus });
            return appointment;
        }

        // "Gọi" -> "Có mặt" -> "Bắt đầu khám": a patient only waiting or called is not started yet
        [Theory]
        [InlineData(QueueConstants.Waiting)]
        [InlineData(QueueConstants.Called)]
        [InlineData(QueueConstants.Skipped)]
        [InlineData(QueueConstants.Paused)]
        public async Task StartExaminationAsync_ShouldThrow_WhenPatientNotMarkedPresent(string entryStatus)
        {
            var appointment = CheckedInWithEntry(entryStatus);

            var act = () => _service.StartExaminationAsync(201, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.AttendBeforeStart);
            appointment.Status.Should().Be(AppointmentConstants.CheckedInStatus);
            _appointmentRepoMock.Verify(r => r.SaveStartedExaminationAsync(It.IsAny<Appointment>(), It.IsAny<Examination>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // The patient marked present (ATTENDED) is started: the entry is IN_PROGRESS
        [Fact]
        public async Task StartExaminationAsync_ShouldStart_WhenPatientMarkedPresent()
        {
            var appointment = CheckedInWithEntry(QueueConstants.Attended);

            await _service.StartExaminationAsync(201, DoctorUserId);

            appointment.Status.Should().Be(AppointmentConstants.InServiceStatus);
            _queueServiceMock.Verify(q => q.UpdateStatusAsync(201, QueueConstants.ExaminationType, QueueConstants.InProgress, It.IsAny<CancellationToken>()), Times.Once);
        }

        // An examination finished before minor surgery (visit still IN_SERVICE) is not reopened from the doctor's queue
        [Fact]
        public async Task StartExaminationAsync_ShouldThrow_WhenExaminationFinishedBeforeSurgery()
        {
            var appointment = new Appointment
            {
                Id = 202, PatientId = 55, DoctorId = DoctorId, Status = AppointmentConstants.InServiceStatus, AppointmentDate = Today,
                Examination = new Examination { Id = 78, AppointmentId = 202, DoctorId = DoctorId, ExaminationStatus = "Locked" }
            };
            _appointmentRepoMock.Setup(r => r.GetByIdWithExaminationAsync(202, It.IsAny<CancellationToken>())).ReturnsAsync(appointment);

            var act = () => _service.StartExaminationAsync(202, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.OnlyCheckedInCanBeStarted);
        }
    }

    // OZ-APPT-18 StartExamination
    [Trait("Tab", "OZ-APPT-18")]
    public class StartExaminationTests : StartExaminationTestBase
    {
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

        [Theory]
        [InlineData(AppointmentConstants.PendingStatus)]
        [InlineData(AppointmentConstants.ConfirmedStatus)]
        [InlineData(AppointmentConstants.InServiceStatus)]
        [InlineData(AppointmentConstants.CompletedStatus)]
        [InlineData(AppointmentConstants.CancelledStatus)]
        [InlineData(AppointmentConstants.NoShowStatus)]
        public async Task StartExaminationAsync_ShouldReject_WhenNotCheckedIn(string status)
        {
            ArrangeAppointment(status);

            var act = () => _service.StartExaminationAsync(100, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>())
                .WithMessage(ErrorConstants.AppointmentMessage.OnlyCheckedInCanBeStarted);
            _appointmentRepositoryMock.Verify(
                r => r.SaveStartedExaminationAsync(It.IsAny<Appointment>(), It.IsAny<Examination>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task StartExaminationAsync_ShouldReject_WhenTheAppointmentIsNotToday()
        {
            ArrangeAppointment(AppointmentConstants.CheckedInStatus, date: DateOnly.FromDateTime(ClinicClock.Today).AddDays(1));

            var act = () => _service.StartExaminationAsync(100, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>())
                .WithMessage(ErrorConstants.AppointmentMessage.ExaminationWrongDay);
            _appointmentRepositoryMock.Verify(
                r => r.SaveStartedExaminationAsync(It.IsAny<Appointment>(), It.IsAny<Examination>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task StartExaminationAsync_ShouldReject_WhenTheDoctorIsAlreadyExamining()
        {
            ArrangeAppointment(AppointmentConstants.CheckedInStatus);
            _appointmentRepositoryMock
                .Setup(r => r.HasAppointmentInServiceAsync(DoctorId, DateOnly.FromDateTime(ClinicClock.Today), It.IsAny<long>()))
                .ReturnsAsync(true);

            var act = () => _service.StartExaminationAsync(100, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>())
                .WithMessage(ErrorConstants.AppointmentMessage.DoctorAlreadyExamining);
            _appointmentRepositoryMock.Verify(
                r => r.SaveStartedExaminationAsync(It.IsAny<Appointment>(), It.IsAny<Examination>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task StartExaminationAsync_ShouldCopyTheBookingNoteToTheChiefComplaint()
        {
            ArrangeAppointment(AppointmentConstants.CheckedInStatus, notes: "Dau rang ham duoi");
            Examination? saved = null;
            _appointmentRepositoryMock
                .Setup(r => r.SaveStartedExaminationAsync(It.IsAny<Appointment>(), It.IsAny<Examination>(), It.IsAny<CancellationToken>()))
                .Callback<Appointment, Examination, CancellationToken>((_, examination, _) => saved = examination)
                .Returns(Task.CompletedTask);

            var result = await _service.StartExaminationAsync(100, DoctorUserId);

            saved!.ChiefComplaint.Should().Be("Dau rang ham duoi");
            result.ChiefComplaint.Should().Be("Dau rang ham duoi");
        }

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

        [Fact]
        public async Task StartExaminationAsync_ShouldReturnNotFound_WhenAppointmentDoesNotExist()
        {
            _appointmentRepositoryMock
                .Setup(r => r.GetByIdWithDetailsAsync(100, It.IsAny<CancellationToken>()))
                .ReturnsAsync((Appointment?)null);

            var act = () => _service.StartExaminationAsync(100, DoctorUserId);

            await act.Should().ThrowAsync<NotFoundException>();
        }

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
