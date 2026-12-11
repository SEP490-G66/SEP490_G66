using OZE.Domain.Entities;

namespace OZE.Application.Interfaces
{
    public interface ICatalogRepository
    {
        Task<List<Icd10Code>> GetIcd10CodesAsync(bool includeInactive, CancellationToken cancellationToken = default);
        Task<Icd10Code?> GetTrackedIcd10CodeAsync(int id, CancellationToken cancellationToken = default);
        Task<Icd10Code?> FindIcd10CodeAsync(string code, CancellationToken cancellationToken = default);
        Task AddIcd10CodeAsync(Icd10Code code, CancellationToken cancellationToken = default);

        Task<List<ProcedureCatalogItem>> GetProceduresAsync(bool includeInactive, CancellationToken cancellationToken = default);
        Task<ProcedureCatalogItem?> GetTrackedProcedureAsync(int id, CancellationToken cancellationToken = default);
        Task<ProcedureCatalogItem?> FindProcedureByNameAsync(string name, CancellationToken cancellationToken = default);
        Task<List<ProcedureCatalogItem>> GetProceduresByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);
        Task AddProcedureAsync(ProcedureCatalogItem item, CancellationToken cancellationToken = default);

        Task SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
