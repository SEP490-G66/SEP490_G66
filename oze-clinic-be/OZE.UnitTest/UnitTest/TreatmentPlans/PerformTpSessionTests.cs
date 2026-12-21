using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using Xunit;

namespace OZE.UnitTest.Services.TreatmentPlans
{
    [Trait("Tab", "OZ-TP-09")]
    public class PerformTpSessionTests : TreatmentPlanTestBase
    {
        private readonly Mock<ICashierService> _cashier = new();
        private readonly TreatmentPlanService _withCashier;

        public PerformTpSessionTests()
        {
            _withCashier = new TreatmentPlanService(_planRepo.Object, _staffRepo.Object, _medicalRecordRepo.Object, _serviceRepo.Object,
                cashier: _cashier.Object);
            _planRepo.Setup(r => r.GetByStageIdWithStagesAsync(301, It.IsAny<CancellationToken>())).ReturnsAsync(_plan);
            _planRepo.Setup(r => r.GetByStageIdWithStagesAsync(302, It.IsAny<CancellationToken>())).ReturnsAsync(_plan);
            _planRepo.Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        }

        private static PerformSessionRequest Request(decimal? cost = null, string? notes = null) => new() { ActualCost = cost, Notes = notes };

        private void VerifyNotSaved() => _planRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);

        // the first session is done at the planned cost and the plan is in progress
        // OZ-TP-09 PerformTpSession UTC039
        // [UTC039] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is approved
        //   Stage 301 has not started, estimated cost 1,000,000
        // Input: StageId=301
        //   Notes=" Da lay tuy "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task PerformSessionAsync_ShouldCompleteFirstSession()
        {
            var result = await _service.PerformSessionAsync(301, Request(notes: " Da lay tuy "), DoctorUserId);

            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Completed);
            _stage1.ActualCost.Should().Be(1000000);
            _stage1.Notes.Should().Be("Da lay tuy");
            _stage1.PerformedByDoctorId.Should().Be(5);
            _stage1.ActualDate.Should().Be(Today);
            _plan.Status.Should().Be(TreatmentPlanConstants.InProgress);
            result.ProgressPercent.Should().Be(50m);
            _planRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // doing the last session completes the plan
        // OZ-TP-09 PerformTpSession UTC040
        // [UTC040] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is in progress
        //   Stage 301 is done, stage 302 has not started
        // Input: StageId=302
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task PerformSessionAsync_ShouldCompletePlan_WhenLastSession()
        {
            _plan.Status = TreatmentPlanConstants.InProgress;
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Completed;

            await _service.PerformSessionAsync(302, Request(), DoctorUserId);

            _stage2.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Completed);
            _plan.Status.Should().Be(TreatmentPlanConstants.Completed);
        }

        // a free session (cost 0) with a note
        // OZ-TP-09 PerformTpSession UTC041
        // [UTC041] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is approved
        //   Stage 301 has not started, estimated cost 1,000,000
        // Input: StageId=301
        //   ActualCost=0
        //   Notes="Mien phi"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task PerformSessionAsync_ShouldAcceptZeroCost()
        {
            await _service.PerformSessionAsync(301, Request(0, "Mien phi"), DoctorUserId);

            _stage1.ActualCost.Should().Be(0);
            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Completed);
        }

        // a different cost without a note
        // OZ-TP-09 PerformTpSession UTC042
        // [UTC042] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is approved
        //   Stage 301 has not started, estimated cost 1,000,000
        // Input: StageId=301
        //   ActualCost=1200000
        //   Notes=null / "   "
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please enter a note when the actual cost differs from the estimated cost."
        [Fact]
        public async Task PerformSessionAsync_ShouldThrow_WhenCostDiffersWithoutNote()
        {
            foreach (var notes in new[] { null, "   " })
            {
                var act = () => _service.PerformSessionAsync(301, Request(1200000, notes), DoctorUserId);

                (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.NotesRequiredWhenCostDiffers);
                _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Scheduled);
            }
            VerifyNotSaved();
        }

        // a session is done before it is paid; the cashier is told so the plan invoice follows its cost
        // OZ-TP-09 PerformTpSession UTC043
        // [UTC043] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is approved
        //   Stage 301 has not started and is not paid yet
        // Input: StageId=301
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task PerformSessionAsync_ShouldCompleteAndTellCashier_WhenNotPaidYet()
        {
            await _withCashier.PerformSessionAsync(301, Request(), DoctorUserId);

            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Completed);
            _cashier.Verify(c => c.OnSessionChangedAsync(PlanId, 301, 5, It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
