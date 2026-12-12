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

        // UTCID01 (N): the search ignores case and Vietnamese accents
        [Fact]
        public async Task GetIcd10CodesAsync_ShouldFindByNameWithoutAccents()
        {
            var result = await _service.GetIcd10CodesAsync(new CatalogQueryRequest { Search = "sau nga" });

            result.Should().ContainSingle().Which.Code.Should().Be("K02.1");
        }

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

        // UTCID03 (A): the same code twice is refused
        [Fact]
        public async Task CreateIcd10CodeAsync_ShouldThrow_WhenCodeExists()
        {
            _repo.Setup(r => r.FindIcd10CodeAsync("K02.1", It.IsAny<CancellationToken>())).ReturnsAsync(new Icd10Code { Id = 1, Code = "K02.1" });

            var act = () => _service.CreateIcd10CodeAsync(new SaveIcd10CodeRequest { Code = "K02.1", Name = "Sâu ngà" });

            (await act.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.CatalogMessage.Icd10CodeExists);
        }

        // UTCID04 (A): a procedure unit outside the list is refused
        [Fact]
        public async Task CreateProcedureAsync_ShouldThrow_WhenUnitInvalid()
        {
            var act = () => _service.CreateProcedureAsync(new SaveProcedureCatalogItemRequest { Name = "Trám composite", Unit = "Viên" });

            (await act.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.CatalogMessage.ProcedureUnitInvalid);
        }

        // UTCID05 (N): a procedure can be turned off
        [Fact]
        public async Task UpdateProcedureAsync_ShouldTurnOff()
        {
            var item = new ProcedureCatalogItem { Id = 3, Name = "Trám composite", Unit = "Răng", IsActive = true };
            _repo.Setup(r => r.GetTrackedProcedureAsync(3, It.IsAny<CancellationToken>())).ReturnsAsync(item);

            await _service.UpdateProcedureAsync(3, new SaveProcedureCatalogItemRequest { Name = "Trám composite", Unit = "Răng", IsActive = false });

            item.IsActive.Should().BeFalse();
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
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

        // UTCID01 (N): the name comes from the list, not from the request
        [Fact]
        public async Task AddDiagnosisAsync_ShouldTakeNameFromCatalog()
        {
            await _withCatalog.AddDiagnosisAsync(DoctorUserId, ExaminationId, new SaveDiagnosisRequest { DiagnosisCode = "k05.1", DiagnosisName = "khác" });

            _exam.Diagnoses.Single().DiagnosisName.Should().Be("Viêm lợi mạn");
        }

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
            _catalog.Setup(r => r.GetProceduresByIdsAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<ProcedureCatalogItem>
                {
                    new() { Id = 1, Name = "Trám composite", Unit = "Răng", IsActive = true },
                    new() { Id = 2, Name = "Lấy tủy", Unit = "Răng", IsActive = false }
                });
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.InProgress;
        }

        // UTCID01 (N): name and unit come from the list
        [Fact]
        public async Task UpdateStageAsync_ShouldCopyNameAndUnitFromCatalog()
        {
            await _withCatalog.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { ProcedureId = 1, Name = "gõ tay", Unit = "Lần", Quantity = 2 } }
            }, DoctorUserId);

            var procedure = _stage1.Procedures.Single();
            (procedure.ProcedureCatalogItemId, procedure.Name, procedure.Unit, procedure.Quantity).Should().Be((1, "Trám composite", "Răng", 2));
        }

        // UTCID02 (A): a procedure turned off is refused
        [Fact]
        public async Task UpdateStageAsync_ShouldThrow_WhenProcedureTurnedOff()
        {
            var act = () => _withCatalog.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { ProcedureId = 2, Name = "Cạo vôi", Unit = "Lần", Quantity = 1 } }
            }, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.CatalogMessage.ProcedureUnknown);
        }

        // UTCID03 (B): a procedure typed before the list existed is kept when sent back unchanged
        [Fact]
        public async Task UpdateStageAsync_ShouldKeepOldTypedProcedure()
        {
            _stage1.Procedures.Add(new TreatmentStageProcedure { Name = "Cạo vôi", Unit = "Lần", Quantity = 1 });

            await _withCatalog.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { Name = "Cạo vôi", Unit = "Lần", Quantity = 1 } }
            }, DoctorUserId);

            _stage1.Procedures.Single().Name.Should().Be("Cạo vôi");
        }

        // UTCID04 (N): a procedure the list lacks is typed by the doctor, with no unit
        [Fact]
        public async Task UpdateStageAsync_ShouldSaveTypedProcedure_WhenNotInCatalog()
        {
            await _withCatalog.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { Name = " Nắn chỉnh khớp cắn ", Quantity = 2 } }
            }, DoctorUserId);

            var saved = _stage1.Procedures.Single();
            saved.ProcedureCatalogItemId.Should().BeNull();
            saved.Name.Should().Be("Nắn chỉnh khớp cắn");
            saved.Unit.Should().BeEmpty();
            saved.Quantity.Should().Be(2);
        }
    }
}
