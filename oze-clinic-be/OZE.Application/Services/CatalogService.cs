using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    public class CatalogService : ICatalogService
    {
        private readonly ICatalogRepository _catalogRepository;

        public CatalogService(ICatalogRepository catalogRepository)
        {
            _catalogRepository = catalogRepository;
        }

        public async Task<List<Icd10CodeResponse>> GetIcd10CodesAsync(CatalogQueryRequest query, CancellationToken cancellationToken = default)
        {
            var codes = await _catalogRepository.GetIcd10CodesAsync(query?.IncludeInactive == true, cancellationToken);
            var search = Fold(query?.Search);
            return codes
                .Where(x => search.Length == 0 || Fold(x.Code).Contains(search) || Fold(x.Name).Contains(search) || Fold(x.GroupName).Contains(search))
                .Select(ToResponse)
                .ToList();
        }

        public async Task<Icd10CodeResponse> CreateIcd10CodeAsync(SaveIcd10CodeRequest request, CancellationToken cancellationToken = default)
        {
            var (code, name, groupName) = ValidateIcd10(request);
            ConditionGuard.ThrowIf(await _catalogRepository.FindIcd10CodeAsync(code, cancellationToken) != null, ErrorConstants.CatalogMessage.Icd10CodeExists);

            var entity = new Icd10Code { Code = code, Name = name, GroupName = groupName, IsActive = request.IsActive };
            await _catalogRepository.AddIcd10CodeAsync(entity, cancellationToken);
            return ToResponse(entity);
        }

        public async Task<Icd10CodeResponse> UpdateIcd10CodeAsync(int id, SaveIcd10CodeRequest request, CancellationToken cancellationToken = default)
        {
            var entity = await _catalogRepository.GetTrackedIcd10CodeAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(entity != null, ErrorConstants.CatalogMessage.Icd10CodeNotFound);
            var (code, name, groupName) = ValidateIcd10(request);
            var other = await _catalogRepository.FindIcd10CodeAsync(code, cancellationToken);
            ConditionGuard.ThrowIf(other != null && other.Id != id, ErrorConstants.CatalogMessage.Icd10CodeExists);

            entity!.Code = code;
            entity.Name = name;
            entity.GroupName = groupName;
            entity.IsActive = request.IsActive;
            await _catalogRepository.SaveChangesAsync(cancellationToken);
            return ToResponse(entity);
        }

        public async Task<List<ProcedureCatalogItemResponse>> GetProceduresAsync(CatalogQueryRequest query, CancellationToken cancellationToken = default)
        {
            var items = await _catalogRepository.GetProceduresAsync(query?.IncludeInactive == true, cancellationToken);
            var search = Fold(query?.Search);
            return items
                .Where(x => search.Length == 0 || Fold(x.Name).Contains(search))
                .Select(ToResponse)
                .ToList();
        }

        public async Task<ProcedureCatalogItemResponse> CreateProcedureAsync(SaveProcedureCatalogItemRequest request, CancellationToken cancellationToken = default)
        {
            var (name, price, unit) = ValidateProcedure(request);
            ConditionGuard.ThrowIf(await _catalogRepository.FindProcedureByNameAsync(name, cancellationToken) != null, ErrorConstants.CatalogMessage.ProcedureExists);

            var entity = new ProcedureCatalogItem { Name = name, Price = price, Unit = unit, IsActive = request.IsActive };
            await _catalogRepository.AddProcedureAsync(entity, cancellationToken);
            return ToResponse(entity);
        }

        public async Task<ProcedureCatalogItemResponse> UpdateProcedureAsync(int id, SaveProcedureCatalogItemRequest request, CancellationToken cancellationToken = default)
        {
            var entity = await _catalogRepository.GetTrackedProcedureAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(entity != null, ErrorConstants.CatalogMessage.ProcedureNotFound);
            var (name, price, unit) = ValidateProcedure(request);
            var other = await _catalogRepository.FindProcedureByNameAsync(name, cancellationToken);
            ConditionGuard.ThrowIf(other != null && other.Id != id, ErrorConstants.CatalogMessage.ProcedureExists);

            entity!.Name = name;
            entity.Price = price;
            entity.Unit = unit;
            entity.IsActive = request.IsActive;
            await _catalogRepository.SaveChangesAsync(cancellationToken);
            return ToResponse(entity);
        }

        private static (string Code, string Name, string? GroupName) ValidateIcd10(SaveIcd10CodeRequest request)
        {
            var code = request?.Code?.Trim().ToUpperInvariant() ?? string.Empty;
            var name = request?.Name?.Trim() ?? string.Empty;
            var groupName = string.IsNullOrWhiteSpace(request?.GroupName) ? null : request!.GroupName!.Trim();
            ConditionGuard.Ensure(code.Length > 0 && code.Length <= ExaminationConstants.DiagnosisCodeMaxLength, ErrorConstants.CatalogMessage.Icd10CodeInvalid);
            ConditionGuard.Ensure(name.Length > 0 && name.Length <= ExaminationConstants.DiagnosisNameMaxLength, ErrorConstants.CatalogMessage.Icd10NameInvalid);
            ConditionGuard.Ensure(groupName == null || groupName.Length <= CatalogConstants.GroupNameMaxLength, ErrorConstants.CatalogMessage.Icd10GroupInvalid);
            return (code, name, groupName);
        }

        // The price is required (0 = free); the unit is optional
        private static (string Name, decimal Price, string Unit) ValidateProcedure(SaveProcedureCatalogItemRequest request)
        {
            var name = request?.Name?.Trim() ?? string.Empty;
            var unit = request?.Unit?.Trim() ?? string.Empty;
            var price = request?.Price;
            ConditionGuard.Ensure(name.Length > 0 && name.Length <= TreatmentPlanConstants.ProcedureNameMaxLength, ErrorConstants.CatalogMessage.ProcedureNameInvalid);
            ConditionGuard.Ensure(
                price.HasValue && price.Value >= 0 && price.Value <= TreatmentPlanConstants.ProcedureMaxUnitPrice && price.Value == decimal.Truncate(price.Value),
                ErrorConstants.CatalogMessage.ProcedurePriceInvalid);
            ConditionGuard.Ensure(unit.Length == 0 || TreatmentPlanConstants.ProcedureUnits.Contains(unit), ErrorConstants.CatalogMessage.ProcedureUnitInvalid);
            return (name, price!.Value, unit);
        }

        // Case- and diacritic-insensitive search text
        private static string Fold(string? text) => StringHelper.RemoveDiacritics(text?.Trim() ?? string.Empty).ToLowerInvariant();

        private static Icd10CodeResponse ToResponse(Icd10Code x) => new()
        {
            Id = x.Id, Code = x.Code, Name = x.Name, GroupName = x.GroupName, IsActive = x.IsActive
        };

        private static ProcedureCatalogItemResponse ToResponse(ProcedureCatalogItem x) => new()
        {
            Id = x.Id, Name = x.Name, Price = x.Price, Unit = x.Unit, IsActive = x.IsActive
        };
    }
}
