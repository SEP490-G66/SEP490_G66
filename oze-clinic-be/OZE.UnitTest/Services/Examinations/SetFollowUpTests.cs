using FluentAssertions;
using Moq;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models.Base;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Examinations
{
    // OZ-EXAM-21 SetFollowUp
    [Trait("Tab", "OZ-EXAM-21")]
    public class SetFollowUpTests : ExaminationFollowUpTestBase
    {
        [Fact]
        public async Task SetFollowUpAsync_ShouldSaveFollowUpDateAndNotes_WhenValid()
        {
            var exam = CreateTestExamination();
            _examinationRepoMock
                .Setup(r => r.GetForWorkAsync(ExaminationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(exam);

            var futureDate = DateOnly.FromDateTime(ClinicClock.Today.AddDays(7));
            var request = new SaveFollowUpRequest
            {
                FollowUpDate = futureDate,
                FollowUpNotes = "Tái khám kiểm tra tủy sau 7 ngày"
            };

            var result = await _service.SetFollowUpAsync(DoctorUserId, ExaminationId, request);

            result.Should().NotBeNull();
            exam.FollowUpDate.Should().Be(futureDate);
            exam.FollowUpNotes.Should().Be("Tái khám kiểm tra tủy sau 7 ngày");
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
            _auditLogMock.Verify(a => a.LogAsync(
                AuditConstants.ExaminationFollowUpSet,
                AuditConstants.ExaminationEntity,
                ExaminationId.ToString(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()), Times.Once);
        }

        // The doctor has no free slot left on the day picked: the date is refused and nothing is saved
        [Fact]
        public async Task SetFollowUpAsync_ShouldThrowBadRequest_WhenDayIsFull()
        {
            var exam = CreateTestExamination();
            _examinationRepoMock
                .Setup(r => r.GetForWorkAsync(ExaminationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(exam);
            _appointmentServiceMock
                .Setup(s => s.GetAvailableSlotsAsync(It.IsAny<AvailableSlotRequest>()))
                .ReturnsAsync(new List<AvailableSlotResponse>());

            var request = new SaveFollowUpRequest { FollowUpDate = DateOnly.FromDateTime(ClinicClock.Today.AddDays(7)) };
            var act = () => _service.SetFollowUpAsync(DoctorUserId, ExaminationId, request);

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.ExaminationMessage.FollowUpDateFull);
            exam.FollowUpDate.Should().BeNull();
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task SetFollowUpAsync_ShouldThrowBadRequest_WhenDateIsInPast()
        {
            var exam = CreateTestExamination();
            _examinationRepoMock
                .Setup(r => r.GetForWorkAsync(ExaminationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(exam);

            var pastDate = DateOnly.FromDateTime(ClinicClock.Today.AddDays(-1));
            var request = new SaveFollowUpRequest { FollowUpDate = pastDate };

            var act = () => _service.SetFollowUpAsync(DoctorUserId, ExaminationId, request);

            (await act.Should().ThrowAsync<BadRequestException>())
                .WithMessage(ErrorConstants.ExaminationMessage.FollowUpDateMustBeFuture);
        }

        [Fact]
        public async Task SetFollowUpAsync_ShouldThrowForbidden_WhenNotAssignedDoctor()
        {
            var exam = CreateTestExamination(doctorId: 999);
            _examinationRepoMock
                .Setup(r => r.GetForWorkAsync(ExaminationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(exam);

            var request = new SaveFollowUpRequest { FollowUpDate = DateOnly.FromDateTime(ClinicClock.Today.AddDays(5)) };

            var act = () => _service.SetFollowUpAsync(DoctorUserId, ExaminationId, request);

            await act.Should().ThrowAsync<ForbiddenException>();
        }

        [Fact]
        public async Task SetFollowUpAsync_ShouldThrowBadRequest_WhenExaminationIsLocked()
        {
            var exam = CreateTestExamination(status: ExaminationConstants.Locked);
            _examinationRepoMock
                .Setup(r => r.GetForWorkAsync(ExaminationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(exam);

            var request = new SaveFollowUpRequest { FollowUpDate = DateOnly.FromDateTime(ClinicClock.Today.AddDays(5)) };

            var act = () => _service.SetFollowUpAsync(DoctorUserId, ExaminationId, request);

            (await act.Should().ThrowAsync<BadRequestException>())
                .WithMessage(ErrorConstants.ExaminationMessage.AlreadyLocked);
        }

        [Fact]
        public async Task SetFollowUpAsync_ShouldSucceed_WhenExaminationIsCompleted()
        {
            var exam = CreateTestExamination(status: ExaminationConstants.Completed);
            _examinationRepoMock
                .Setup(r => r.GetForWorkAsync(ExaminationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(exam);

            var futureDate = DateOnly.FromDateTime(ClinicClock.Today.AddDays(5));
            var request = new SaveFollowUpRequest { FollowUpDate = futureDate, FollowUpNotes = "Tái khám sau điều trị" };

            var result = await _service.SetFollowUpAsync(DoctorUserId, ExaminationId, request);

            result.Should().NotBeNull();
            exam.FollowUpDate.Should().Be(futureDate);
        }
            // A new follow-up day: the receptionists are told to call the patient and book the time, with no names in the text
        [Fact]
        public async Task SetFollowUpAsync_ShouldNotifyReceptionists_WhenNewDayIsSet()
        {
            var exam = CreateTestExamination();
            _examinationRepoMock.Setup(r => r.GetForWorkAsync(ExaminationId, It.IsAny<CancellationToken>())).ReturnsAsync(exam);
            var day = DateOnly.FromDateTime(ClinicClock.Today.AddDays(14));
            NotificationContent? sent = null;
            _notificationsMock
                .Setup(n => n.NotifyRolesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<NotificationContent>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Callback<IReadOnlyCollection<string>, NotificationContent, string?, CancellationToken>((_, c, _, _) => sent = c)
                .Returns(Task.CompletedTask);

            await _service.SetFollowUpAsync(DoctorUserId, ExaminationId, new SaveFollowUpRequest { FollowUpDate = day });

            _notificationsMock.Verify(n => n.NotifyRolesAsync(
                It.Is<IReadOnlyCollection<string>>(r => r.Contains(RoleConstants.ReceptionistRole)),
                It.IsAny<NotificationContent>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            sent!.Title.Should().Be(NotificationConstants.Text.FollowUpToScheduleTitle);
            sent.Message.Should().Contain(day.ToString("dd/MM/yyyy"));
            sent.Message.Should().NotContain(exam.Patient!.FullName).And.NotContain(exam.Doctor!.FullName!);
        }

        // The same day saved again, or the follow-up removed: nobody is notified
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task SetFollowUpAsync_ShouldNotNotify_WhenDayUnchangedOrRemoved(bool sameDay)
        {
            var exam = CreateTestExamination();
            var day = DateOnly.FromDateTime(ClinicClock.Today.AddDays(14));
            exam.FollowUpDate = day;
            _examinationRepoMock.Setup(r => r.GetForWorkAsync(ExaminationId, It.IsAny<CancellationToken>())).ReturnsAsync(exam);

            await _service.SetFollowUpAsync(DoctorUserId, ExaminationId, new SaveFollowUpRequest { FollowUpDate = sameDay ? day : null });

            _notificationsMock.Verify(n => n.NotifyRolesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<NotificationContent>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }
}
}
