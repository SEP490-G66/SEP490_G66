using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.TreatmentPlans
{
    // OZ-TP-09 EditAgreedPlan: a plan the patient agreed to is changed during a visit; done, in-progress, booked and
    // invoiced sessions stay as they are
    [Trait("Tab", "OZ-TP-09")]
    public class EditAgreedPlanTests : TreatmentPlanTestBase
    {
        private const int ServiceId = 12;

        public EditAgreedPlanTests()
        {
            _stage1.ServiceId = ServiceId;
            _stage2.ServiceId = ServiceId;
            _planRepo.Setup(r => r.GetInvoicedStageIdsAsync(PlanId, It.IsAny<CancellationToken>())).ReturnsAsync(new List<long>());
            _serviceRepo.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Service> { new() { Id = ServiceId, ServiceName = "Dieu tri tuy", IsActive = true, ReferencePrice = 800000, RequiredRoomType = RoomTypeConstants.GeneralTreatment } });
            Examining(true);
        }

        private void Examining(bool open) =>
            _medicalRecordRepo.Setup(r => r.GetExaminationsAsync(3)).ReturnsAsync(new List<Examination>
            {
                new() { Id = 40, PatientId = 3, DoctorId = 5, ExaminationStatus = open ? ExaminationConstants.InProgress : ExaminationConstants.Completed }
            });

        private static UpdateTreatmentPlanRequest Request(params UpdateTreatmentPlanStageRequest[] stages) => new() { PlanName = "Dieu tri", Stages = stages.ToList() };

        private static UpdateTreatmentPlanStageRequest Stage(long? id, decimal cost) => new() { Id = id, ServiceId = ServiceId, EstimatedCost = cost };

        // UTCID01 (N): during the visit, a session still to come is changed and a new one added; the plan stays agreed
        [Fact]
        public async Task UpdateAsync_ShouldChangeAgreedPlan_WhenExamining()
        {
            await _service.UpdateAsync(PlanId, Request(Stage(301, 1000000), Stage(302, 2500000), Stage(null, 900000)), DoctorUserId);

            _stage2.EstimatedCost.Should().Be(2500000);
            _plan.Stages.Should().HaveCount(3);
            _plan.Status.Should().Be(TreatmentPlanConstants.Approved);
        }

        // UTCID02 (A): outside a visit the agreed plan cannot be changed
        [Fact]
        public async Task UpdateAsync_ShouldThrow_WhenNotExamining()
        {
            Examining(false);

            var act = () => _service.UpdateAsync(PlanId, Request(Stage(301, 1000000), Stage(302, 2000000)), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.PlanEditOnlyInExamination);
        }

        // UTCID03 (A): a session already done cannot be taken out
        [Fact]
        public async Task UpdateAsync_ShouldThrow_WhenDoneSessionRemoved()
        {
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Completed;

            var act = () => _service.UpdateAsync(PlanId, Request(Stage(302, 2000000)), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.LockedStageChanged);
        }

        // UTCID04 (B): an invoiced session keeps its cost even when the request sends another one
        [Fact]
        public async Task UpdateAsync_ShouldKeepInvoicedSession()
        {
            _planRepo.Setup(r => r.GetInvoicedStageIdsAsync(PlanId, It.IsAny<CancellationToken>())).ReturnsAsync(new List<long> { 301 });

            var result = await _service.UpdateAsync(PlanId, Request(Stage(301, 5000000), Stage(302, 2000000)), DoctorUserId);

            _stage1.EstimatedCost.Should().Be(1000000);
            result.Stages.Single(s => s.Id == 301).Invoiced.Should().BeTrue();
        }
    }
}
