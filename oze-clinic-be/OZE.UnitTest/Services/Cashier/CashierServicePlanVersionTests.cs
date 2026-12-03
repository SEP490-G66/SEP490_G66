using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Cashier
{
    // A new version of a plan takes over the plan invoice: the line of a session done in the old version stays,
    // the lines of the sessions still to come follow the new version
    [Trait("Tab", "Cashier-PlanVersion")]
    public class CashierServicePlanVersionTests
    {
        private readonly Mock<ICashierRepository> _repo = new();
        private readonly CashierService _service;
        private readonly TreatmentPlan _newPlan;
        private readonly Invoice _invoice;

        public CashierServicePlanVersionTests()
        {
            _service = new CashierService(_repo.Object, new Mock<ICashSessionRepository>().Object, new Mock<IAuditLogService>().Object);
            var done = new TreatmentPlanStage { Id = 1, TreatmentPlanId = 10, StageNumber = 1, EstimatedCost = 1000000, StageStatus = TreatmentPlanConstants.StageStatus.Completed };
            var dropped = new TreatmentPlanStage { Id = 2, TreatmentPlanId = 10, StageNumber = 2, EstimatedCost = 500000, StageStatus = TreatmentPlanConstants.StageStatus.Cancelled };
            var moved = new TreatmentPlanStage { Id = 3, TreatmentPlanId = 11, StageNumber = 3, StageName = "Boc su", EstimatedCost = 2500000, StageStatus = TreatmentPlanConstants.StageStatus.Scheduled };
            _newPlan = new TreatmentPlan { Id = 11, PaymentOption = CashierConstants.Option.Periods };
            _newPlan.Stages.Add(moved);
            _invoice = new Invoice { Id = 70, TreatmentPlanId = 11, PaymentStatus = InvoiceConstants.Unpaid };
            _invoice.Items.Add(new InvoiceItem { TreatmentPlanStageId = 1, TreatmentPlanStage = done, Amount = 1000000, SortOrder = 0 });
            _invoice.Items.Add(new InvoiceItem { TreatmentPlanStageId = 2, TreatmentPlanStage = dropped, Amount = 500000, SortOrder = 1 });
            _invoice.Items.Add(new InvoiceItem { TreatmentPlanStageId = 3, TreatmentPlanStage = moved, Amount = 2000000, SortOrder = 2 });
            _repo.Setup(r => r.GetTrackedPlanAsync(11, It.IsAny<CancellationToken>())).ReturnsAsync(_newPlan);
            _repo.Setup(r => r.GetTrackedPlanInvoiceAsync(11, It.IsAny<CancellationToken>())).ReturnsAsync(_invoice);
        }

        [Fact]
        public async Task OnPlanChangedAsync_ShouldKeepDoneSessionLineAndFollowNewVersion()
        {
            await _service.OnPlanChangedAsync(11);

            _invoice.Items.Select(i => i.TreatmentPlanStageId).Should().Equal(1L, 3L);
            _invoice.Items.Single(i => i.TreatmentPlanStageId == 3).Amount.Should().Be(2500000);
            _invoice.TotalAmount.Should().Be(3500000);
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
