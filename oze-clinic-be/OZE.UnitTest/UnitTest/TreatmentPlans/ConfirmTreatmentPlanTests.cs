using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using Xunit;

namespace OZE.UnitTest.Services.TreatmentPlans
{
    [Trait("Tab", "OZ-TP-06")]
    public class ConfirmTreatmentPlanTests : TreatmentPlanTestBase
    {
        public ConfirmTreatmentPlanTests() => _plan.Status = TreatmentPlanConstants.Draft;

        // the doctor proposes a draft plan to the patient
        // OZ-TP-06 ConfirmTreatmentPlan UTC025
        // [UTC025] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is a draft with 2 stages
        // Input: Action=Propose
        //   TreatmentPlanId=30
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ProposeAsync_ShouldProposeDraft()
        {
            var result = await _service.ProposeAsync(PlanId, DoctorUserId);

            result.Status.Should().Be(TreatmentPlanConstants.Proposed);
        }

        // the patient agrees and the staff approve the proposed plan
        // OZ-TP-06 ConfirmTreatmentPlan UTC026
        // [UTC026] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is proposed to the patient
        // Input: Action=Approve
        //   TreatmentPlanId=30
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ApproveAsync_ShouldApproveProposed()
        {
            _plan.Status = TreatmentPlanConstants.Proposed;

            var result = await _service.ApproveAsync(PlanId, DoctorUserId, canViewAll: false);

            result.Status.Should().Be(TreatmentPlanConstants.Approved);
            _plan.ApprovedAt.Should().NotBeNull();
        }

        // only a draft can be proposed
        // OZ-TP-06 ConfirmTreatmentPlan UTC027
        // [UTC027] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is already approved
        // Input: Action=Propose
        //   TreatmentPlanId=30
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Only a draft treatment plan can be proposed to the patient."
        [Fact]
        public async Task ProposeAsync_ShouldThrow_WhenNotDraft()
        {
            _plan.Status = TreatmentPlanConstants.Approved;

            var act = () => _service.ProposeAsync(PlanId, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.OnlyDraftCanBeProposed);
        }

        // a draft with no stage cannot be proposed
        // OZ-TP-06 ConfirmTreatmentPlan UTC028
        // [UTC028] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is a draft with no stage
        // Input: Action=Propose
        //   TreatmentPlanId=30
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please add at least one treatment stage."
        [Fact]
        public async Task ProposeAsync_ShouldThrow_WhenNoStage()
        {
            _plan.Stages.Clear();

            var act = () => _service.ProposeAsync(PlanId, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.StagesRequired);
        }

        // a doctor with no access to the patient
        // OZ-TP-06 ConfirmTreatmentPlan UTC029
        // [UTC029] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 is a draft of another doctor
        //   This doctor never examined patient 3
        // Input: Action=Propose
        //   TreatmentPlanId=30
        // Expected: Return: F
        //   Exception: ForbiddenException
        //   Log Message: "You do not have access to this patient's treatment plan"
        [Fact]
        public async Task ProposeAsync_ShouldThrow_WhenNoAccess()
        {
            _plan.CreatedByDoctorId = 8;
            _medicalRecordRepo.Setup(r => r.HasDoctorAccessAsync(5, _plan.PatientId)).ReturnsAsync(false);

            var act = () => _service.ProposeAsync(PlanId, DoctorUserId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.NoAccess);
        }
    }
}
