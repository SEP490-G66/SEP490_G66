using OZE.Common.Models;

namespace OZE.Application.Interfaces
{
    // ICD-10 codes and procedure names: doctors pick from them, the clinic manager keeps them
    public interface ICatalogService
    {
        Task<List<Icd10CodeResponse>> GetIcd10CodesAsync(CatalogQueryRequest query, CancellationToken cancellationToken = default);
        Task<Icd10CodeResponse> CreateIcd10CodeAsync(SaveIcd10CodeRequest request, CancellationToken cancellationToken = default);
        Task<Icd10CodeResponse> UpdateIcd10CodeAsync(int id, SaveIcd10CodeRequest request, CancellationToken cancellationToken = default);

        Task<List<ProcedureCatalogItemResponse>> GetProceduresAsync(CatalogQueryRequest query, CancellationToken cancellationToken = default);
        Task<ProcedureCatalogItemResponse> CreateProcedureAsync(SaveProcedureCatalogItemRequest request, CancellationToken cancellationToken = default);
        Task<ProcedureCatalogItemResponse> UpdateProcedureAsync(int id, SaveProcedureCatalogItemRequest request, CancellationToken cancellationToken = default);
    }
}
