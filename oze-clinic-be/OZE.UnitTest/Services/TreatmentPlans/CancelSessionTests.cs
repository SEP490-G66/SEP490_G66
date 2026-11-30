using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.TreatmentPlans
{
    // The doctor cancels one session the patient will not do (request to stop a treatment session)
    public class CancelSessionTests : TreatmentPlanTestBase
    {
        public CancelSessionTests()
        {
            _plan.Status = TreatmentPlanConstants.InProgress;
            _planRepo.Setup(r => r.GetByStageIdWithStagesAsync(It.IsAny<long>(), It.IsAny<CancellationToken>())).ReturnsAsync(_plan);
            _planRepo.Setup(r => r.GetOpenSessionAppointmentsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<Appointment>());
        }

        // Session 1 cancelled, session 2 still to do: the plan goes on
        [Fact]
        public async Task CancelSessionAsync_ShouldCancelOnlyThatSession()
        {
            var visit = new Appointment { Id = 70, Status = AppointmentConstants.ConfirmedStatus, TreatmentPlanStageId = 301 };
            _planRepo.Setup(r => r.GetOpenSessionAppointmentsAsync(It.Is<IReadOnlyCollection<long>>(ids => ids.Contains(301)), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Appointment> { visit });

            await _service.CancelSessionAsync(301, "Benh nhan khong lam", null, DoctorUserId);

            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Cancelled);
            _stage2.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Scheduled);
            _plan.Status.Should().Be(TreatmentPlanConstants.InProgress);
            visit.Status.Should().Be(AppointmentConstants.CancelledStatus);
        }

        // Session 1 done, session 2 is the last one: the doctor says the plan reached its goal
        [Fact]
        public async Task CancelSessionAsync_ShouldCloseThePlanAsChosen_WhenNoSessionIsLeft()
        {
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Completed;

            var noChoice = () => _service.CancelSessionAsync(302, "Khong can boc su", null, DoctorUserId);
            (await noChoice.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.TreatmentPlanMessage.PlanOutcomeRequired);

            await _service.CancelSessionAsync(302, "Khong can boc su", TreatmentPlanConstants.Completed, DoctorUserId);

            _stage2.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Cancelled);
            _plan.Status.Should().Be(TreatmentPlanConstants.Completed);
        }

        // A session with a deposit is refunded first; a session already done cannot be cancelled
        [Fact]
        public async Task CancelSessionAsync_ShouldRefuse_WhenDepositOrAlreadyDone()
        {
            _planRepo.Setup(r => r.GetSessionDepositAsync(302, It.IsAny<CancellationToken>())).ReturnsAsync(500000m);
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Completed;

            var deposit = () => _service.CancelSessionAsync(302, "Ly do", TreatmentPlanConstants.Cancelled, DoctorUserId);
            var done = () => _service.CancelSessionAsync(301, "Ly do", null, DoctorUserId);

            (await deposit.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.TreatmentPlanMessage.StageHasDeposit);
            (await done.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.TreatmentPlanMessage.StageNotCancellable);
            _stage2.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Scheduled);
        }
    }
}
