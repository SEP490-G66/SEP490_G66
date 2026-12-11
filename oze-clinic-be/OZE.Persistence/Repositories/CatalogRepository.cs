using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;

namespace OZE.Persistence.Repositories
{
    // The ICD-10 and procedure catalogs are JSON lists in SystemConfigurations (no table of their own). Each list is read
    // once per request; items returned by GetTracked* belong to that list, and SaveChangesAsync writes the lists back.
    public class CatalogRepository : ICatalogRepository
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private readonly AppIdentityDbContext _context;
        private List<Icd10Code>? _icd10Codes;
        private List<ProcedureCatalogItem>? _procedures;

        public CatalogRepository(AppIdentityDbContext context)
        {
            _context = context;
        }

        public async Task<List<Icd10Code>> GetIcd10CodesAsync(bool includeInactive, CancellationToken cancellationToken = default) =>
            (await LoadIcd10Async(cancellationToken))
                .Where(x => includeInactive || x.IsActive)
                .OrderBy(x => x.Code)
                .ToList();

        public async Task<Icd10Code?> GetTrackedIcd10CodeAsync(int id, CancellationToken cancellationToken = default) =>
            (await LoadIcd10Async(cancellationToken)).FirstOrDefault(x => x.Id == id);

        public async Task<Icd10Code?> FindIcd10CodeAsync(string code, CancellationToken cancellationToken = default) =>
            (await LoadIcd10Async(cancellationToken)).FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));

        public async Task AddIcd10CodeAsync(Icd10Code code, CancellationToken cancellationToken = default)
        {
            var codes = await LoadIcd10Async(cancellationToken);
            code.Id = codes.Count == 0 ? 1 : codes.Max(x => x.Id) + 1;
            codes.Add(code);
            await SaveChangesAsync(cancellationToken);
        }

        public async Task<List<ProcedureCatalogItem>> GetProceduresAsync(bool includeInactive, CancellationToken cancellationToken = default) =>
            (await LoadProceduresAsync(cancellationToken))
                .Where(x => includeInactive || x.IsActive)
                .OrderBy(x => x.Name)
                .ToList();

        public async Task<ProcedureCatalogItem?> GetTrackedProcedureAsync(int id, CancellationToken cancellationToken = default) =>
            (await LoadProceduresAsync(cancellationToken)).FirstOrDefault(x => x.Id == id);

        public async Task<ProcedureCatalogItem?> FindProcedureByNameAsync(string name, CancellationToken cancellationToken = default) =>
            (await LoadProceduresAsync(cancellationToken)).FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));

        public async Task<List<ProcedureCatalogItem>> GetProceduresByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default) =>
            (await LoadProceduresAsync(cancellationToken)).Where(x => ids.Contains(x.Id)).ToList();

        public async Task AddProcedureAsync(ProcedureCatalogItem item, CancellationToken cancellationToken = default)
        {
            var items = await LoadProceduresAsync(cancellationToken);
            item.Id = items.Count == 0 ? 1 : items.Max(x => x.Id) + 1;
            items.Add(item);
            await SaveChangesAsync(cancellationToken);
        }

        public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (_icd10Codes != null)
            {
                await WriteAsync(ConfigKeyConstants.Icd10Catalog, _icd10Codes, cancellationToken);
            }
            if (_procedures != null)
            {
                await WriteAsync(ConfigKeyConstants.ProcedureCatalog, _procedures, cancellationToken);
            }
            await _context.SaveChangesAsync(cancellationToken);
        }

        private async Task<List<Icd10Code>> LoadIcd10Async(CancellationToken cancellationToken) =>
            _icd10Codes ??= await ReadAsync<Icd10Code>(ConfigKeyConstants.Icd10Catalog, cancellationToken);

        private async Task<List<ProcedureCatalogItem>> LoadProceduresAsync(CancellationToken cancellationToken) =>
            _procedures ??= await ReadAsync<ProcedureCatalogItem>(ConfigKeyConstants.ProcedureCatalog, cancellationToken);

        private async Task<List<T>> ReadAsync<T>(string key, CancellationToken cancellationToken)
        {
            var value = await _context.SystemConfigurations.AsNoTracking()
                .Where(x => x.ConfigKey == key)
                .Select(x => x.ConfigValue)
                .FirstOrDefaultAsync(cancellationToken);
            return string.IsNullOrWhiteSpace(value) ? new List<T>() : JsonSerializer.Deserialize<List<T>>(value, Json) ?? new List<T>();
        }

        // The row is made when missing, so a catalog works even if its row was removed
        private async Task WriteAsync<T>(string key, List<T> items, CancellationToken cancellationToken)
        {
            var row = await _context.SystemConfigurations.FirstOrDefaultAsync(x => x.ConfigKey == key, cancellationToken);
            if (row == null)
            {
                row = new SystemConfiguration { ConfigKey = key, DataType = "Json" };
                _context.SystemConfigurations.Add(row);
            }
            row.ConfigValue = JsonSerializer.Serialize(items, Json);
            row.UpdatedAt = ClinicClock.UtcNow;
        }
    }
}
