using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.TreatmentPlans
{
    // OZ-TP-10 RejectTreatmentPlan: the patient does not agree to the plan made in the visit
    [Trait("Tab", "OZ-TP-10")]
    public class RejectTreatmentPlanTests : TreatmentPlanTestBase
    {
        private const long ExaminationId = 40;
        private readonly Examination _examination = new() { Id = ExaminationId, PatientId = 3, DoctorId = 5, ExaminationStatus = ExaminationConstants.InProgress };

        public RejectTreatmentPlanTests()
        {
            _plan.Status = TreatmentPlanConstants.Proposed;
            _plan.ExaminationId = ExaminationId;
            _planRepo.Setup(r => r.GetExaminationAsync(ExaminationId, It.IsAny<CancellationToken>())).ReturnsAsync(_examination);
        }

        private static CancelTreatmentPlanRequest Reason(string? reason) => new() { Reason = reason! };

        // UTCID01 (N): a draft or proposed plan becomes Rejected with the reason; it is kept, not deleted
        [Theory]
        [InlineData(TreatmentPlanConstants.Draft)]
        [InlineData(TreatmentPlanConstants.Proposed)]
        public async Task RejectAsync_ShouldRejectUndecidedPlan(string status)
        {
            _plan.Status = status;

            var result = await _service.RejectAsync(PlanId, Reason("  Chi phi cao  "), DoctorUserId);

            result.Status.Should().Be(TreatmentPlanConstants.Rejected);
            _plan.CancellationReason.Should().Be("Chi phi cao");
            _plan.CancelledAt.Should().NotBeNull();
            _plan.CancelledByUserId.Should().Be(DoctorUserId);
            _plan.Stages.Should().HaveCount(2);
            _planRepo.Verify(r => r.Remove(It.IsAny<TreatmentPlan>()), Times.Never);
            _planRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (A): a plan the patient already agreed to is not rejected (it is cancelled instead)
        [Theory]
        [InlineData(TreatmentPlanConstants.Approved)]
        [InlineData(TreatmentPlanConstants.InProgress)]
        [InlineData(TreatmentPlanConstants.Rejected)]
        public async Task RejectAsync_ShouldThrow_WhenAlreadyDecided(string status)
        {
            _plan.Status = status;

            var act = () => _service.RejectAsync(PlanId, Reason("x"), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.PlanNotRejectable);
        }

        // UTCID03 (B): a reason is required
        [Theory]
        [InlineData(null)]
        [InlineData("   ")]
        public async Task RejectAsync_ShouldThrow_WhenNoReason(string? reason)
        {
            var act = () => _service.RejectAsync(PlanId, Reason(reason), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.RejectReasonRequired);
            _plan.Status.Should().Be(TreatmentPlanConstants.Proposed);
        }

        // UTCID04 (A): once the visit has ended the decision can no longer be recorded
        [Fact]
        public async Task RejectAsync_ShouldThrow_WhenExaminationLocked()
        {
            _examination.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.RejectAsync(PlanId, Reason("x"), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
        }

        // UTCID05 (A): doctor without access
        [Fact]
        public async Task RejectAsync_ShouldThrow_WhenNoAccess()
        {
            _plan.CreatedByDoctorId = 9;
            _medicalRecordRepo.Setup(r => r.HasDoctorAccessAsync(5, _plan.PatientId)).ReturnsAsync(false);

            var act = () => _service.RejectAsync(PlanId, Reason("x"), DoctorUserId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.NoAccess);
        }
    }
}
