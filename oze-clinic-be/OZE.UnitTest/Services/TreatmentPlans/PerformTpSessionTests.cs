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
    // OZ-TP-09 PerformTpSession: the doctor does one session of the plan in one step (start and finish)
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

        // UTCID01 (N): the first session is done at the planned cost and the plan is in progress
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

        // UTCID02 (N): doing the last session completes the plan
        [Fact]
        public async Task PerformSessionAsync_ShouldCompletePlan_WhenLastSession()
        {
            _plan.Status = TreatmentPlanConstants.InProgress;
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Completed;

            await _service.PerformSessionAsync(302, Request(), DoctorUserId);

            _stage2.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Completed);
            _plan.Status.Should().Be(TreatmentPlanConstants.Completed);
        }

        // UTCID03 (B): a free session (cost 0) with a note
        [Fact]
        public async Task PerformSessionAsync_ShouldAcceptZeroCost()
        {
            await _service.PerformSessionAsync(301, Request(0, "Mien phi"), DoctorUserId);

            _stage1.ActualCost.Should().Be(0);
            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Completed);
        }

        // UTCID04 (A): a different cost without a note
        [Theory]
        [InlineData(null)]
        [InlineData("   ")]
        public async Task PerformSessionAsync_ShouldThrow_WhenCostDiffersWithoutNote(string? notes)
        {
            var act = () => _service.PerformSessionAsync(301, Request(1200000, notes), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.NotesRequiredWhenCostDiffers);
            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Scheduled);
            VerifyNotSaved();
        }

        // UTCID05 (A): the cashier says the session is not paid yet
        [Fact]
        public async Task PerformSessionAsync_ShouldThrow_WhenSessionNotPaid()
        {
            _cashier.Setup(c => c.CanDoSessionAsync(3, PlanId, 301, It.IsAny<CancellationToken>())).ReturnsAsync(false);

            var act = () => _withCashier.PerformSessionAsync(301, Request(), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.SessionNotPaid);
            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Scheduled);
            VerifyNotSaved();
        }
    }
}
