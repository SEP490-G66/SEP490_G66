using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Domain.Entities;

namespace OZE.Application.Interfaces
{
    public interface IServiceRepository
    {
        Task<Service?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<Service?> GetByIdAsync(int id, bool asNoTracking, CancellationToken cancellationToken = default);
        Task<List<Service>> GetByIdsAsync(IEnumerable<int> ids, CancellationToken cancellationToken = default);
        Task<Service?> GetByCodeAsync(string serviceCode, CancellationToken cancellationToken = default);
        // The service is in an appointment of the given day or later that is not finished yet
        Task<bool> HasOpenAppointmentsAsync(int serviceId, DateOnly today, CancellationToken cancellationToken = default);
        // Booked (pending / confirmed) appointments of the given day or later using the service. Appointments already
        // checked in or in service keep their services, so they are not listed
        Task<List<ServiceUpcomingAppointment>> GetUpcomingAppointmentsAsync(int serviceId, DateOnly today, CancellationToken cancellationToken = default);
        Task<bool> ExistsByCodeAsync(string serviceCode, int? excludeId = null, CancellationToken cancellationToken = default);
        Task<bool> ExistsByNameAsync(string serviceName, int? excludeId = null, CancellationToken cancellationToken = default);
        Task<bool> ExistsBySlugAsync(string slug, int? excludeId = null, CancellationToken cancellationToken = default);
        // Active services shown on the public website, in menu order, with their variants
        Task<List<Service>> GetWebsiteServicesAsync(CancellationToken cancellationToken = default);
        Task<PagedResult<Service>> GetAllAsync(ServiceQueryParameters parameters, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<Service>> GetActiveServicesAsync(CancellationToken cancellationToken = default);
        Task<bool> IsServiceInUseAsync(int serviceId, CancellationToken cancellationToken = default);
        Task AddAsync(Service service, CancellationToken cancellationToken = default);
        Task UpdateAsync(Service service, CancellationToken cancellationToken = default);
        Task DeleteAsync(Service service, CancellationToken cancellationToken = default);

        // Service variants
        Task<List<ServiceVariant>> GetVariantsByServiceIdAsync(int serviceId, CancellationToken cancellationToken = default);
        // Tracked, so they can be switched on or off together with their service
        Task<List<ServiceVariant>> GetTrackedVariantsByServiceIdAsync(int serviceId, CancellationToken cancellationToken = default);
        // Every service code, to find the next free one
        Task<List<string>> GetServiceCodesAsync(CancellationToken cancellationToken = default);
        Task<ServiceVariant?> GetVariantByIdAsync(int serviceId, int variantId, CancellationToken cancellationToken = default);
        Task<bool> VariantCodeExistsAsync(string variantCode, int? excludeId = null, CancellationToken cancellationToken = default);
        // The variant is in an appointment of the given day or later that is not finished yet
        Task<bool> VariantHasOpenAppointmentsAsync(int variantId, DateOnly today, CancellationToken cancellationToken = default);
        Task<bool> IsVariantInUseAsync(int variantId, CancellationToken cancellationToken = default);
        Task AddVariantAsync(ServiceVariant variant, CancellationToken cancellationToken = default);
        Task DeleteVariantAsync(ServiceVariant variant, CancellationToken cancellationToken = default);
        Task SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
