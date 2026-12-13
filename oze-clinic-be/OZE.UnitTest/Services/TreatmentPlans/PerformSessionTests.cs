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
    // OZ-TP-11 PerformSession: the doctor marks one treatment session as done
    [Trait("Tab", "OZ-TP-11")]
    public class PerformSessionTests : TreatmentPlanTestBase
    {
        private readonly Mock<ICashierService> _cashier = new();
        private readonly TreatmentPlanService _withCashier;

        public PerformSessionTests()
        {
            _withCashier = new TreatmentPlanService(_planRepo.Object, _staffRepo.Object, _medicalRecordRepo.Object, _serviceRepo.Object, cashier: _cashier.Object);
            _planRepo.Setup(r => r.GetByStageIdWithStagesAsync(301, It.IsAny<CancellationToken>())).ReturnsAsync(_plan);
            _planRepo.Setup(r => r.GetByStageIdWithStagesAsync(302, It.IsAny<CancellationToken>())).ReturnsAsync(_plan);
        }

        // UTCID01 (N): the first session done starts the plan, takes the estimated cost, and records who did it and when
        [Fact]
        public async Task PerformSessionAsync_ShouldCompleteStage_AndStartPlan()
        {
            var result = await _service.PerformSessionAsync(301, new PerformSessionRequest { Notes = " Da lay tuy " }, DoctorUserId);

            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Completed);
            _stage1.ActualCost.Should().Be(1_000_000m);
            _stage1.Notes.Should().Be("Da lay tuy");
            _stage1.PerformedByDoctorId.Should().Be(5);
            _stage1.ActualDate.Should().NotBeNull();
            _stage1.CompletedAt.Should().NotBeNull();
            _plan.Status.Should().Be(TreatmentPlanConstants.InProgress);
            result.CompletedStages.Should().Be(1);
            _planRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (N): the last open session done completes the plan
        [Fact]
        public async Task PerformSessionAsync_ShouldCompletePlan_WhenNoStageIsOpen()
        {
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Completed;
            _plan.Status = TreatmentPlanConstants.InProgress;

            await _service.PerformSessionAsync(302, new PerformSessionRequest(), DoctorUserId);

            _plan.Status.Should().Be(TreatmentPlanConstants.Completed);
        }

        // UTCID03 (B): a cancelled stage does not keep the plan open
        [Fact]
        public async Task PerformSessionAsync_ShouldCompletePlan_WhenOtherStageIsCancelled()
        {
            _stage2.StageStatus = TreatmentPlanConstants.StageStatus.Cancelled;

            await _service.PerformSessionAsync(301, new PerformSessionRequest(), DoctorUserId);

            _plan.Status.Should().Be(TreatmentPlanConstants.Completed);
        }

        // UTCID04 (N): a different cost with a note is accepted
        [Fact]
        public async Task PerformSessionAsync_ShouldAcceptDifferentCost_WithNote()
        {
            await _service.PerformSessionAsync(301, new PerformSessionRequest { ActualCost = 1_200_000m, Notes = "Them 1 ong tuy" }, DoctorUserId);

            _stage1.ActualCost.Should().Be(1_200_000m);
        }

        // UTCID05 (B): a cost of zero is allowed when the note says why
        [Fact]
        public async Task PerformSessionAsync_ShouldAcceptZeroCost_WithNote()
        {
            await _service.PerformSessionAsync(301, new PerformSessionRequest { ActualCost = 0m, Notes = "Mien phi" }, DoctorUserId);

            _stage1.ActualCost.Should().Be(0m);
        }

        // UTCID06 (A): a different cost without a note
        [Theory]
        [InlineData(null)]
        [InlineData("   ")]
        public async Task PerformSessionAsync_ShouldThrow_WhenCostDiffersWithoutNote(string? notes)
        {
            var act = () => _service.PerformSessionAsync(301, new PerformSessionRequest { ActualCost = 1_200_000m, Notes = notes }, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.NotesRequiredWhenCostDiffers);
            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Scheduled);
            _planRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID07 (A): a negative cost
        [Fact]
        public async Task PerformSessionAsync_ShouldThrow_WhenCostNegative()
        {
            var act = () => _service.PerformSessionAsync(301, new PerformSessionRequest { ActualCost = -1m, Notes = "Sai" }, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.InvalidActualCost);
        }

        // UTCID08 (A): the stage does not exist
        [Fact]
        public async Task PerformSessionAsync_ShouldThrow_WhenPlanOfStageNotFound()
        {
            var act = () => _service.PerformSessionAsync(999, new PerformSessionRequest(), DoctorUserId);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.PlanNotFound);
        }

        // UTCID09 (A): the plan has not been approved yet
        [Theory]
        [InlineData(TreatmentPlanConstants.Completed)]
        [InlineData("Draft")]
        public async Task PerformSessionAsync_ShouldThrow_WhenPlanNotApproved(string status)
        {
            _plan.Status = status;

            var act = () => _service.PerformSessionAsync(301, new PerformSessionRequest(), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.PlanNotApproved);
        }

        // UTCID10 (A): the session is already done
        [Fact]
        public async Task PerformSessionAsync_ShouldThrow_WhenStageAlreadyCompleted()
        {
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Completed;

            var act = () => _service.PerformSessionAsync(301, new PerformSessionRequest(), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.StageAlreadyCompleted);
        }

        // UTCID11 (A): the user has no doctor profile
        [Fact]
        public async Task PerformSessionAsync_ShouldThrow_WhenDoctorNotFound()
        {
            var act = () => _service.PerformSessionAsync(301, new PerformSessionRequest(), "unknown-user");

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.DoctorNotFound);
        }

        // UTCID12 (A): a doctor who did not make the plan and never treated the patient
        [Fact]
        public async Task PerformSessionAsync_ShouldThrow_WhenNoAccess()
        {
            _plan.CreatedByDoctorId = 8;

            var act = () => _service.PerformSessionAsync(301, new PerformSessionRequest(), DoctorUserId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.NoAccess);
        }

        // UTCID13 (A): a scheduled session whose service is paid first cannot be done before it is paid
        [Fact]
        public async Task PerformSessionAsync_ShouldThrow_WhenSessionNotPaid()
        {
            _cashier.Setup(c => c.CanDoSessionAsync(3, PlanId, 301, It.IsAny<CancellationToken>())).ReturnsAsync(false);

            var act = () => _withCashier.PerformSessionAsync(301, new PerformSessionRequest(), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.SessionNotPaid);
            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Scheduled);
        }

        // UTCID14 (N): a session the cashier lets the doctor do is done and the cashier is told it changed
        [Fact]
        public async Task PerformSessionAsync_ShouldComplete_WhenSessionPaid_AndTellTheCashier()
        {
            _cashier.Setup(c => c.CanDoSessionAsync(3, PlanId, 301, It.IsAny<CancellationToken>())).ReturnsAsync(true);

            await _withCashier.PerformSessionAsync(301, new PerformSessionRequest(), DoctorUserId);

            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Completed);
            _cashier.Verify(c => c.OnSessionChangedAsync(PlanId, 301, 5, It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID15 (B): a session already started (InProgress) was paid when it started, so it is not checked again
        [Fact]
        public async Task PerformSessionAsync_ShouldNotCheckPayment_WhenStageAlreadyInProgress()
        {
            InProgress(_stage1);

            await _withCashier.PerformSessionAsync(301, new PerformSessionRequest(), DoctorUserId);

            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Completed);
            _cashier.Verify(c => c.CanDoSessionAsync(It.IsAny<int>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
