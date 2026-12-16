using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.TreatmentPlans
{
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

        // a draft or proposed plan becomes Rejected with the reason; it is kept, not deleted
        // OZ-TP-10 RejectTreatmentPlan UTC044
        [Fact]
        public async Task RejectAsync_ShouldRejectUndecidedPlan()
        {
            foreach (var status in new[] { TreatmentPlanConstants.Draft, TreatmentPlanConstants.Proposed })
            {
                _plan.Status = status;

                var result = await _service.RejectAsync(PlanId, Reason("  Chi phi cao  "), DoctorUserId);

                result.Status.Should().Be(TreatmentPlanConstants.Rejected);
                _plan.CancellationReason.Should().Be("Chi phi cao");
                _plan.CancelledAt.Should().NotBeNull();
                _plan.CancelledByUserId.Should().Be(DoctorUserId);
                _plan.Stages.Should().HaveCount(2);
            }
            _planRepo.Verify(r => r.Remove(It.IsAny<TreatmentPlan>()), Times.Never);
            _planRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        // a plan the patient already agreed to is not rejected (it is cancelled instead)
        // OZ-TP-10 RejectTreatmentPlan UTC045
        [Fact]
        public async Task RejectAsync_ShouldThrow_WhenAlreadyDecided()
        {
            foreach (var status in new[] { TreatmentPlanConstants.Approved, TreatmentPlanConstants.InProgress, TreatmentPlanConstants.Rejected })
            {
                _plan.Status = status;

                var act = () => _service.RejectAsync(PlanId, Reason("x"), DoctorUserId);

                (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.PlanNotRejectable);
            }
        }

        // a reason is required
        // OZ-TP-10 RejectTreatmentPlan UTC046
        [Fact]
        public async Task RejectAsync_ShouldThrow_WhenNoReason()
        {
            foreach (var reason in new[] { null, "   " })
            {
                var act = () => _service.RejectAsync(PlanId, Reason(reason), DoctorUserId);

                (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.RejectReasonRequired);
                _plan.Status.Should().Be(TreatmentPlanConstants.Proposed);
            }
        }

        // once the visit has ended the decision can no longer be recorded
        // OZ-TP-10 RejectTreatmentPlan UTC047
        [Fact]
        public async Task RejectAsync_ShouldThrow_WhenExaminationLocked()
        {
            _examination.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.RejectAsync(PlanId, Reason("x"), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
        }

        // doctor without access
        // OZ-TP-10 RejectTreatmentPlan UTC048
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
