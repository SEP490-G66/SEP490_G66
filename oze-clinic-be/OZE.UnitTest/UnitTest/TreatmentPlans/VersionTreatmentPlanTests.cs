using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.TreatmentPlans
{
    // in the old version, the sessions still to come move to the new one (agreed at once) with the plan invoice.
    [Trait("Tab", "OZ-TP-07")]
    public class VersionTreatmentPlanTests : TreatmentPlanTestBase
    {
        private const int ServiceId = 4;
        private const long NewPlanId = 31;
        private TreatmentPlan? _added;
        private readonly List<Invoice> _invoices = new();
        private readonly List<Appointment> _booked = new();

        public VersionTreatmentPlanTests()
        {
            _plan.PlanVersion = 1;
            _stage1.ServiceId = ServiceId;
            _stage2.ServiceId = ServiceId;
            _serviceRepo.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Service>
                {
                    new() { Id = ServiceId, ServiceName = "Cao voi", ReferencePrice = 300000m, IsActive = true }
                });
            _planRepo.Setup(r => r.AddAsync(It.IsAny<TreatmentPlan>(), It.IsAny<CancellationToken>()))
                .Callback<TreatmentPlan, CancellationToken>((p, _) =>
                {
                    p.Id = NewPlanId;
                    _added = p;
                })
                .Returns(Task.CompletedTask);
            _planRepo.Setup(r => r.GetByIdWithStagesAsync(NewPlanId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _added);
            _planRepo.Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _planRepo.Setup(r => r.GetInvoicedStageIdsAsync(It.IsAny<long>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<long>());
            _planRepo.Setup(r => r.GetTrackedPlanInvoicesAsync(PlanId, It.IsAny<CancellationToken>())).ReturnsAsync(_invoices);
            _planRepo.Setup(r => r.GetOpenSessionAppointmentsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(_booked);
            Examining(true);
        }

        private void Examining(bool open) =>
            _medicalRecordRepo.Setup(r => r.GetExaminationsAsync(3)).ReturnsAsync(new List<Examination>
            {
                new() { Id = 40, PatientId = 3, DoctorId = 5, ExaminationStatus = open ? ExaminationConstants.InProgress : ExaminationConstants.Completed }
            });

        private static UpdateTreatmentPlanRequest Request(params UpdateTreatmentPlanStageRequest[] stages) => new()
        {
            PlanName = " Dieu tri nha chu v2 ",
            Description = "  cap nhat ",
            Stages = stages.ToList()
        };

        private static UpdateTreatmentPlanStageRequest Stage(long? id, decimal cost) => new() { Id = id, ServiceId = ServiceId };

        // the done session stays in the old version, the next one moves and changes, a new one is added
        // OZ-TP-07 VersionTreatmentPlan UTC030
        // [UTC030] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining patient 3
        //   Plan 30 of this doctor is approved
        //   Stage 301 is done, stage 302 has not started
        // Input: TreatmentPlanId=30
        //   PlanName=" Dieu tri nha chu v2 "
        //   Description="  cap nhat "
        //   Stage 302: ServiceId=4
        //   New stage: ServiceId=4
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateNewVersionAsync_ShouldKeepDoneSessionsAndMoveTheRest()
        {
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Completed;

            var result = await _service.CreateNewVersionAsync(PlanId, Request(Stage(302, 2500000m), Stage(null, 900000m)), DoctorUserId);

            _plan.Status.Should().Be(TreatmentPlanConstants.Superseded);
            _plan.Stages.Should().ContainSingle().Which.Id.Should().Be(301);
            result.Status.Should().Be(TreatmentPlanConstants.Approved);
            result.PlanName.Should().Be("Dieu tri nha chu v2");
            _added!.PlanVersion.Should().Be(2);
            _added.ApprovedAt.Should().NotBeNull();
            _added.Stages.Should().HaveCount(2);
            _added.Stages.Should().Contain(_stage2);
            // The line keeps the money agreed for the session still to do (2.000.000), not today's price (300.000):
            // the moved session keeps its share and the added one gets what is left
            _stage2.EstimatedCost.Should().Be(2000000m);
            _added.Stages.Select(s => s.StageNumber).Should().Equal(2, 3);
            _added.EstimatedTotalCost.Should().Be(2000000m);
            _planRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

#if !REPORT_TESTS
        // both sessions still to do move, at the old price; a session left out gives its money to the last one
        [Fact]
        public async Task CreateNewVersionAsync_ShouldKeepAgreedPrice_WhenPriceListChanged()
        {
            var result = await _service.CreateNewVersionAsync(PlanId, Request(Stage(301, 0m)), DoctorUserId);

            // 1.000.000 + 2.000.000 agreed; the price list now says 300.000
            _stage1.EstimatedCost.Should().Be(3000000m);
            _added!.EstimatedTotalCost.Should().Be(3000000m);
            _stage2.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Cancelled);
        }
#endif

#if !REPORT_TESTS
        // more units of the service: the agreed money plus the added units at today's price
        [Fact]
        public async Task CreateNewVersionAsync_ShouldPriceAddedUnitsAtTodayPrice()
        {
            var stage = Stage(301, 0m);
            stage.Quantity = 2;

            await _service.CreateNewVersionAsync(PlanId, Request(stage, Stage(302, 0m)), DoctorUserId);

            _added!.EstimatedTotalCost.Should().Be(3300000m);
        }
#endif

        // a draft or proposed plan is edited directly, not versioned
        // OZ-TP-07 VersionTreatmentPlan UTC031, UTC033
        // [UTC031] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining patient 3
        //   Plan 30 of this doctor is a draft
        // Input: TreatmentPlanId=30
        //   PlanName=" Dieu tri nha chu v2 "
        //   Description="  cap nhat "
        //   Stage 301: ServiceId=4
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Only an approved or in-progress treatment plan can be changed with a new version."
        // [UTC033] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining patient 3
        //   Plan 30 of this doctor is completed
        // Input: TreatmentPlanId=30
        //   PlanName=" Dieu tri nha chu v2 "
        //   Description="  cap nhat "
        //   Stage 301: ServiceId=4
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Only an approved or in-progress treatment plan can be changed with a new version."
        [Theory]
        // UTC031
        [InlineData(TreatmentPlanConstants.Draft)]
        // UTC033
        [InlineData(TreatmentPlanConstants.Completed)]
        public async Task CreateNewVersionAsync_ShouldThrow_WhenNotAgreed(string status)
        {
            _plan.Status = status;

            var act = () => _service.CreateNewVersionAsync(PlanId, Request(Stage(301, 1000000m)), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.CannotCreateNewVersion);
        }

        // plan not found
        // OZ-TP-07 VersionTreatmentPlan UTC032
        // [UTC032] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 99 does not exist
        // Input: TreatmentPlanId=99
        //   PlanName=" Dieu tri nha chu v2 "
        //   Description="  cap nhat "
        //   New stage: ServiceId=4
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Treatment plan not found."
        [Fact]
        public async Task CreateNewVersionAsync_ShouldThrow_WhenPlanNotFound()
        {
            var act = () => _service.CreateNewVersionAsync(99, Request(Stage(null, 1000000m)), DoctorUserId);

            (await act.Should().ThrowAsync<NotFoundException>())
                .Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.PlanNotFound);
        }
    }
}
