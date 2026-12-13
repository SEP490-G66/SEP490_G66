using FluentAssertions;
using Moq;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.TreatmentPlans
{
    // Phương án điều trị: the cost of each session comes from the price list, split over the sessions of its service line
    [Trait("Tab", "OZ-TP-05")]
    public class PlanCostSplitTests
    {
        [Fact]
        public void Split_ShouldShareEvenly_WithTheRemainderOnTheLastSession()
        {
            var slots = Enumerable.Range(0, 3).Select(_ => new PlanCostCalculator.Slot(4, null, 1_000_000m, 1)).ToList();

            PlanCostCalculator.Split(slots).Should().Equal(333_333m, 333_333m, 333_334m);
        }

        [Fact]
        public void Split_ShouldMultiplyTheUnitPriceByTheQuantity()
        {
            var slots = new List<PlanCostCalculator.Slot>
            {
                new(4, 40, 500_000m, 3),
                new(4, 40, 500_000m, 3)
            };

            PlanCostCalculator.Split(slots).Should().Equal(750_000m, 750_000m);
        }

        [Fact]
        public void Split_ShouldStartANewLine_WhenTheServiceOrTypeChanges()
        {
            var slots = new List<PlanCostCalculator.Slot>
            {
                new(4, 40, 600_000m, 1),
                new(4, 41, 900_000m, 1),
                new(4, 41, 900_000m, 1),
                new(5, null, 200_000m, 1)
            };

            PlanCostCalculator.Split(slots).Should().Equal(600_000m, 450_000m, 450_000m, 200_000m);
        }

        // A session kept as it is (being treated) keeps its cost; the rest of the line price is split over the others
        [Fact]
        public void Split_ShouldKeepTheCostOfASessionKeptAsItIs()
        {
            var slots = new List<PlanCostCalculator.Slot>
            {
                new(4, null, 0m, 1, FixedCost: 400_000m),
                new(4, null, 1_000_000m, 1),
                new(4, null, 1_000_000m, 1)
            };

            PlanCostCalculator.Split(slots).Should().Equal(400_000m, 300_000m, 300_000m);
        }
    }

    [Trait("Tab", "OZ-TP-05")]
    public class PlanCostCreateTests : TreatmentPlanTestBase
    {
        private const long ExaminationId = 200;
        private readonly Examination _exam = new() { Id = ExaminationId, DoctorId = 5, PatientId = 3, ExaminationStatus = ExaminationConstants.InProgress };
        private TreatmentPlan? _saved;

        public PlanCostCreateTests()
        {
            var crown = new Service { Id = 4, ServiceName = "Boc rang su", ReferencePrice = 1_000_000m, IsActive = true };
            crown.Variants.Add(new ServiceVariant { Id = 40, ServiceId = 4, VariantName = "Su Zirconia", ReferencePrice = 2_000_000m, IsActive = true });
            crown.Variants.Add(new ServiceVariant { Id = 41, ServiceId = 4, VariantName = "Su kim loai", ReferencePrice = 900_000m, IsActive = true });
            crown.Variants.Add(new ServiceVariant { Id = 42, ServiceId = 4, VariantName = "Ngung ban", ReferencePrice = 500_000m, IsActive = false });
            var scaling = new Service { Id = 5, ServiceName = "Cao voi", ReferencePrice = 300_000m, IsActive = true };
            scaling.Variants.Add(new ServiceVariant { Id = 50, ServiceId = 5, VariantName = "Hai ham", ReferencePrice = 400_000m, IsActive = true });

            _planRepo.Setup(r => r.GetExaminationAsync(ExaminationId, It.IsAny<CancellationToken>())).ReturnsAsync(_exam);
            _serviceRepo.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Service> { crown, scaling });
            _planRepo.Setup(r => r.AddAsync(It.IsAny<TreatmentPlan>(), It.IsAny<CancellationToken>()))
                .Callback<TreatmentPlan, CancellationToken>((p, _) => _saved = p);
            _planRepo.Setup(r => r.GetByIdWithStagesAsync(0, It.IsAny<CancellationToken>())).ReturnsAsync(() => _saved);
        }

        private static CreateTreatmentPlanRequest Plan(params CreateTreatmentPlanStageRequest[] stages) => new()
        {
            PlanName = "Boc su",
            Stages = stages.ToList()
        };

        private static CreateTreatmentPlanStageRequest Stage(int serviceId, int? variantId = null, int? quantity = null) => new()
        {
            ServiceId = serviceId,
            ServiceVariantId = variantId,
            Quantity = quantity
        };

        // Type price × quantity, split evenly over the sessions with the remainder on the last one; stored on each stage
        [Fact]
        public async Task CreateAsync_ShouldPriceTheLine_ByTypePriceTimesQuantity()
        {
            var result = await _service.CreateAsync(ExaminationId, Plan(Stage(4, 40, 2), Stage(4, 40, 2), Stage(4, 40, 2)), DoctorUserId);

            result.Stages.Select(s => s.EstimatedCost).Should().Equal(1_333_333m, 1_333_333m, 1_333_334m);
            result.EstimatedTotalCost.Should().Be(4_000_000m);
            result.Stages.Should().OnlyContain(s => s.ServiceVariantId == 40 && s.Quantity == 2);
        }

        // No type: the service price; any type is priced by its price times the quantity (5 teeth = 5 x 900.000)
        [Fact]
        public async Task CreateAsync_ShouldUseTheServicePrice_AndMultiplyAnyTypeByItsQuantity()
        {
            var result = await _service.CreateAsync(ExaminationId, Plan(Stage(4), Stage(4, 41, 5)), DoctorUserId);

            result.Stages.Select(s => s.EstimatedCost).Should().Equal(1_000_000m, 4_500_000m);
            result.Stages[1].Quantity.Should().Be(5);
        }

        [Fact]
        public async Task CreateAsync_ShouldRefuse_ATypeOfAnotherService()
        {
            var act = () => _service.CreateAsync(ExaminationId, Plan(Stage(4, 50)), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.VariantNotOfService);
        }

        [Fact]
        public async Task CreateAsync_ShouldRefuse_ATypeNoLongerOffered()
        {
            var act = () => _service.CreateAsync(ExaminationId, Plan(Stage(4, 42)), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.VariantNotOfService);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(100)]
        public async Task CreateAsync_ShouldRefuse_AQuantityOutOf1To99(int quantity)
        {
            var act = () => _service.CreateAsync(ExaminationId, Plan(Stage(4, 40, quantity)), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.QuantityInvalid);
        }
    }
}
