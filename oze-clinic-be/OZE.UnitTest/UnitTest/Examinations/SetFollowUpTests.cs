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
    // SetFollowUp
    [Trait("Tab", "OZ-EXAM-21")]
    public class SetFollowUpTests : ExaminationFollowUpTestBase
    {
        // OZ-EXAM-21 SetFollowUp UTC095
        // [UTC095] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Today is 13/12/2026
        // Input: ExaminationId=200
        //   FollowUpDate=20/12/2026
        //   FollowUpNotes="Tai kham kiem tra tuy sau 7 ngay"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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
                FollowUpNotes = "Tai kham kiem tra tuy sau 7 ngay"
            };

            var result = await _service.SetFollowUpAsync(DoctorUserId, ExaminationId, request);

            result.Should().NotBeNull();
            exam.FollowUpDate.Should().Be(futureDate);
            exam.FollowUpNotes.Should().Be("Tai kham kiem tra tuy sau 7 ngay");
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
        // OZ-EXAM-21 SetFollowUp UTC097
        // [UTC097] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   This doctor is fully booked on 20/12/2026
        // Input: ExaminationId=200
        //   FollowUpDate=20/12/2026
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The doctor has no free time left on the follow-up date. Please pick another day"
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

        // OZ-EXAM-21 SetFollowUp UTC096
        // [UTC096] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Today is 13/12/2026
        // Input: ExaminationId=200
        //   FollowUpDate=12/12/2026
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Follow-up date must be in the future"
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
}
}
