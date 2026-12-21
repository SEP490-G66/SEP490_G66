using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using OZE.UnitTest.Services.Examinations;
using OZE.UnitTest.Services.TreatmentPlans;
using Xunit;

namespace OZE.UnitTest.Services.Catalogs
{
    // ICD-10 codes and procedure names kept by the clinic manager
    [Trait("Tab", "OZ-CAT-01")]
    public class CatalogServiceTests
    {
        private readonly Mock<ICatalogRepository> _repo = new();
        private readonly CatalogService _service;

        public CatalogServiceTests()
        {
            _service = new CatalogService(_repo.Object);
            _repo.Setup(r => r.GetIcd10CodesAsync(It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<Icd10Code>
            {
                new() { Id = 1, Code = "K02.1", Name = "Sâu ngà răng", GroupName = "Sâu răng", IsActive = true },
                new() { Id = 2, Code = "K05.1", Name = "Viêm lợi mạn", GroupName = "Viêm lợi và bệnh quanh răng", IsActive = true }
            });
        }

#if !REPORT_TESTS
        // UTCID01 (N): the search ignores case and Vietnamese accents
        [Fact]
        public async Task GetIcd10CodesAsync_ShouldFindByNameWithoutAccents()
        {
            var result = await _service.GetIcd10CodesAsync(new CatalogQueryRequest { Search = "sau nga" });

            result.Should().ContainSingle().Which.Code.Should().Be("K02.1");
        }
#endif

#if !REPORT_TESTS
        // UTCID02 (N): a new code is upper-cased
        [Fact]
        public async Task CreateIcd10CodeAsync_ShouldSaveUpperCasedCode()
        {
            Icd10Code? saved = null;
            _repo.Setup(r => r.AddIcd10CodeAsync(It.IsAny<Icd10Code>(), It.IsAny<CancellationToken>())).Callback<Icd10Code, CancellationToken>((c, _) => saved = c);

            var result = await _service.CreateIcd10CodeAsync(new SaveIcd10CodeRequest { Code = " k03.1 ", Name = " Mòn cổ răng " });

            saved!.Code.Should().Be("K03.1");
            result.Name.Should().Be("Mòn cổ răng");
        }
#endif

#if !REPORT_TESTS
        // UTCID03 (A): the same code twice is refused
        [Fact]
        public async Task CreateIcd10CodeAsync_ShouldThrow_WhenCodeExists()
        {
            _repo.Setup(r => r.FindIcd10CodeAsync("K02.1", It.IsAny<CancellationToken>())).ReturnsAsync(new Icd10Code { Id = 1, Code = "K02.1" });

            var act = () => _service.CreateIcd10CodeAsync(new SaveIcd10CodeRequest { Code = "K02.1", Name = "Sâu ngà" });

            (await act.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.CatalogMessage.Icd10CodeExists);
        }
#endif

#if !REPORT_TESTS
        // UTCID04 (A): a procedure unit outside the list is refused
        [Fact]
        public async Task CreateProcedureAsync_ShouldThrow_WhenUnitInvalid()
        {
            var act = () => _service.CreateProcedureAsync(new SaveProcedureCatalogItemRequest { Name = "Trám composite", Price = 400000, Unit = "Viên" });

            (await act.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.CatalogMessage.ProcedureUnitInvalid);
        }
#endif

#if !REPORT_TESTS
        // UTCID06 (N): a procedure is saved with its price; the unit may be left out
        [Fact]
        public async Task CreateProcedureAsync_ShouldSavePrice()
        {
            ProcedureCatalogItem? saved = null;
            _repo.Setup(r => r.AddProcedureAsync(It.IsAny<ProcedureCatalogItem>(), It.IsAny<CancellationToken>()))
                .Callback<ProcedureCatalogItem, CancellationToken>((x, _) => saved = x);

            var result = await _service.CreateProcedureAsync(new SaveProcedureCatalogItemRequest { Name = " Lấy cao răng ", Price = 300000 });

            (saved!.Name, saved.Price, saved.Unit).Should().Be(("Lấy cao răng", 300000m, ""));
            result.Price.Should().Be(300000);
        }
#endif

#if !REPORT_TESTS
        // UTCID07 (B): a free procedure (price 0) is allowed
        [Fact]
        public async Task CreateProcedureAsync_ShouldAllowZeroPrice()
        {
            var result = await _service.CreateProcedureAsync(new SaveProcedureCatalogItemRequest { Name = "Khám tư vấn", Price = 0 });

            result.Price.Should().Be(0);
        }
#endif

#if !REPORT_TESTS
        // UTCID08 (A): no price, a negative one, a fraction of a dong or one too large is refused
        [Theory]
        [InlineData(null)]
        [InlineData(-1d)]
        [InlineData(1500.5)]
        [InlineData(1000000001d)]
        public async Task CreateProcedureAsync_ShouldThrow_WhenPriceInvalid(double? price)
        {
            var act = () => _service.CreateProcedureAsync(new SaveProcedureCatalogItemRequest { Name = "Trám răng", Price = (decimal?)price });

            (await act.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.CatalogMessage.ProcedurePriceInvalid);
        }
#endif

#if !REPORT_TESTS
        // UTCID09 (N): a change of price is saved
        [Fact]
        public async Task UpdateProcedureAsync_ShouldChangePrice()
        {
            var item = new ProcedureCatalogItem { Id = 3, Name = "Trám răng", Price = 400000, IsActive = true };
            _repo.Setup(r => r.GetTrackedProcedureAsync(3, It.IsAny<CancellationToken>())).ReturnsAsync(item);

            await _service.UpdateProcedureAsync(3, new SaveProcedureCatalogItemRequest { Name = "Trám răng", Price = 450000 });

            item.Price.Should().Be(450000);
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        // UTCID05 (N): a procedure can be turned off
        [Fact]
        public async Task UpdateProcedureAsync_ShouldTurnOff()
        {
            var item = new ProcedureCatalogItem { Id = 3, Name = "Trám composite", Unit = "Răng", IsActive = true };
            _repo.Setup(r => r.GetTrackedProcedureAsync(3, It.IsAny<CancellationToken>())).ReturnsAsync(item);

            await _service.UpdateProcedureAsync(3, new SaveProcedureCatalogItemRequest { Name = "Trám composite", Price = 400000, Unit = "Răng", IsActive = false });

            item.IsActive.Should().BeFalse();
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
#endif
    }

    // The final diagnosis is a code of the clinic's ICD-10 list
    [Trait("Tab", "OZ-CAT-02")]
    public class DiagnosisFromCatalogTests : ExaminationWorkTestBase
    {
        private readonly Mock<ICatalogRepository> _catalog = new();
        private readonly ExaminationService _withCatalog;

        public DiagnosisFromCatalogTests()
        {
            _withCatalog = new ExaminationService(_examinationRepoMock.Object, _staffRepoMock.Object, _appointmentServiceMock.Object,
                _auditLogMock.Object, notifications: _notificationsMock.Object, catalog: _catalog.Object);
            _catalog.Setup(r => r.FindIcd10CodeAsync("K05.1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Icd10Code { Id = 2, Code = "K05.1", Name = "Viêm lợi mạn", IsActive = true });
            _catalog.Setup(r => r.FindIcd10CodeAsync("K00.0", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Icd10Code { Id = 9, Code = "K00.0", Name = "Thiếu răng", IsActive = false });
        }

#if !REPORT_TESTS
        // UTCID01 (N): the name comes from the list, not from the request
        [Fact]
        public async Task AddDiagnosisAsync_ShouldTakeNameFromCatalog()
        {
            _exam.ClinicalNotes = "Chảy máu chân răng";
            _exam.ToothFindings.Add(new ExaminationToothFinding { Id = 31, ExaminationId = ExaminationId, ToothNumber = "36", Condition = "Viêm nướu" });
            await _withCatalog.AddDiagnosisAsync(DoctorUserId, ExaminationId,
                new SaveDiagnosisRequest { DiagnosisCode = "k05.1", DiagnosisName = "khác", Teeth = new List<string> { "36" } });

            _exam.Diagnoses.Single().DiagnosisName.Should().Be("Viêm lợi mạn");
        }
#endif

#if !REPORT_TESTS
        // UTCID02 (A): a code not in the list, or turned off, is refused
        [Theory]
        [InlineData("Z99.9")]
        [InlineData("K00.0")]
        [InlineData(null)]
        public async Task AddDiagnosisAsync_ShouldThrow_WhenCodeNotUsable(string? code)
        {
            var act = () => _withCatalog.AddDiagnosisAsync(DoctorUserId, ExaminationId, new SaveDiagnosisRequest { DiagnosisCode = code });

            (await act.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.CatalogMessage.Icd10CodeUnknown);
        }
#endif
    }

    // The procedures of a treatment session are picked from the clinic's list
    [Trait("Tab", "OZ-CAT-03")]
    public class ProceduresFromCatalogTests : TreatmentPlanTestBase
    {
        private readonly Mock<ICatalogRepository> _catalog = new();
        private readonly TreatmentPlanService _withCatalog;

        public ProceduresFromCatalogTests()
        {
            _withCatalog = new TreatmentPlanService(_planRepo.Object, _staffRepo.Object, _medicalRecordRepo.Object, _serviceRepo.Object, catalog: _catalog.Object);
            _catalog.Setup(r => r.GetProceduresAsync(true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<ProcedureCatalogItem>
                {
                    new() { Id = 1, Name = "Trám composite", Price = 400000, Unit = "Răng", IsActive = true },
                    new() { Id = 2, Name = "Lấy tủy", Price = 800000, Unit = "Răng", IsActive = false },
                    new() { Id = 3, Name = "Lấy cao răng", Price = 300000, IsActive = true }
                });
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.InProgress;
        }

#if !REPORT_TESTS
        // UTCID01 (N): name and unit come from the list
        [Fact]
        public async Task UpdateStageAsync_ShouldCopyNameAndUnitFromCatalog()
        {
            await _withCatalog.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { IsExtra = true, ProcedureId = 1, Name = "gõ tay", Unit = "Lần", Quantity = 2 } }
            }, DoctorUserId);

            var procedure = _stage1.Procedures.Single();
            (procedure.ProcedureCatalogItemId, procedure.Name, procedure.Unit, procedure.Quantity).Should().Be((1, "Trám composite", "Răng", 2));
        }
#endif

#if !REPORT_TESTS
        // UTCID02 (A): a procedure turned off is refused
        [Fact]
        public async Task UpdateStageAsync_ShouldThrow_WhenProcedureTurnedOff()
        {
            var act = () => _withCatalog.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { IsExtra = true, ProcedureId = 2, Name = "Cạo vôi", Unit = "Lần", Quantity = 1 } }
            }, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.CatalogMessage.ProcedureUnknown);
        }
#endif

#if !REPORT_TESTS
        // UTCID03 (B): a procedure typed before the list existed is kept when sent back unchanged
        [Fact]
        public async Task UpdateStageAsync_ShouldKeepOldTypedProcedure()
        {
            _stage1.Procedures.Add(new TreatmentStageProcedure { Name = "Cạo vôi", Unit = "Lần", Quantity = 1 });

            await _withCatalog.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { IsExtra = true, Name = "Cạo vôi", Unit = "Lần", Quantity = 1, UnitPrice = 0 } }
            }, DoctorUserId);

            _stage1.Procedures.Single().Name.Should().Be("Cạo vôi");
        }
#endif

#if !REPORT_TESTS
        // UTCID04 (N): a procedure the list lacks is typed by the doctor, with no unit
        [Fact]
        public async Task UpdateStageAsync_ShouldSaveTypedProcedure_WhenNotInCatalog()
        {
            await _withCatalog.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { IsExtra = true, Name = " Nắn chỉnh khớp cắn ", Quantity = 2, UnitPrice = 250000 } }
            }, DoctorUserId);

            var saved = _stage1.Procedures.Single();
            saved.ProcedureCatalogItemId.Should().BeNull();
            saved.Name.Should().Be("Nắn chỉnh khớp cắn");
            saved.Unit.Should().BeEmpty();
            saved.Quantity.Should().Be(2);
            saved.UnitPrice.Should().Be(250000);
        }
#endif

#if !REPORT_TESTS
        // UTCID05 (N): a typed name equal to an active entry (case and spaces ignored) is that entry, at the list's price
        // when no other price was sent (an extra at another price needs the reason)
        [Theory]
        [InlineData("Lấy cao răng", null)]
        [InlineData("  lấy CAO răng ", 300000d)]
        [InlineData("LẤY CAO RĂNG", null)]
        public async Task UpdateStageAsync_ShouldUseCatalogPrice_WhenTypedNameMatches(string name, double? sentPrice)
        {
            await _withCatalog.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { IsExtra = true, Name = name, Quantity = 1, UnitPrice = (decimal?)sentPrice } }
            }, DoctorUserId);

            var saved = _stage1.Procedures.Single();
            (saved.ProcedureCatalogItemId, saved.Name, saved.UnitPrice).Should().Be((3, "Lấy cao răng", 300000m));
            // The session's share plus its extra
            _stage1.ActualCost.Should().Be(_stage1.EstimatedCost + 300000);
        }
#endif

#if !REPORT_TESTS
        // UTCID06 (N): one picked from the list by id is charged at the list's price too
        [Fact]
        public async Task UpdateStageAsync_ShouldUseCatalogPrice_WhenPickedById()
        {
            await _withCatalog.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { IsExtra = true, ProcedureId = 1, Name = "Trám composite", Quantity = 1 } }
            }, DoctorUserId);

            _stage1.Procedures.Single().UnitPrice.Should().Be(400000);
        }
#endif

#if !REPORT_TESTS
        // UTCID07 (B): accents must match: "Lay cao rang" is not the list's "Lấy cao răng", so the price sent is used
        [Fact]
        public async Task UpdateStageAsync_ShouldUseSentPrice_WhenNameDiffersInAccents()
        {
            await _withCatalog.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { IsExtra = true, Name = "Lay cao rang", Quantity = 1, UnitPrice = 30000 } }
            }, DoctorUserId);

            var saved = _stage1.Procedures.Single();
            (saved.ProcedureCatalogItemId, saved.UnitPrice).Should().Be(((int?)null, 30000m));
        }
#endif

#if !REPORT_TESTS
        // UTCID08 (A): a procedure the list lacks needs a price
        [Fact]
        public async Task UpdateStageAsync_ShouldThrow_WhenUnlistedProcedureHasNoPrice()
        {
            var act = () => _withCatalog.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { IsExtra = true, Name = "Nắn chỉnh khớp cắn", Quantity = 1 } }
            }, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.TreatmentPlanMessage.ProcedurePriceRequired);
        }
#endif

#if !REPORT_TESTS
        // UTCID09 (A): a negative price is refused
        [Fact]
        public async Task UpdateStageAsync_ShouldThrow_WhenPriceNegative()
        {
            var act = () => _withCatalog.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { IsExtra = true, Name = "Nắn chỉnh khớp cắn", Quantity = 1, UnitPrice = -1 } }
            }, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.TreatmentPlanMessage.InvalidProcedure);
        }
#endif

#if !REPORT_TESTS
        // UTCID10 (B): a name matching only an entry turned off is saved as typed, at the price sent
        [Fact]
        public async Task UpdateStageAsync_ShouldNotMatchTurnedOffEntryByName()
        {
            await _withCatalog.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { IsExtra = true, Name = "Lấy tủy", Quantity = 1, UnitPrice = 700000 } }
            }, DoctorUserId);

            var saved = _stage1.Procedures.Single();
            (saved.ProcedureCatalogItemId, saved.UnitPrice).Should().Be(((int?)null, 700000m));
        }
#endif
    }
}
