using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Application.Interfaces
{
    public interface IClinicServiceService
    {
        Task<ApiResponse<PagedResult<ServiceDto>>> GetServicesAsync(ServiceQueryParameters parameters, CancellationToken cancellationToken = default);
        Task<ApiResponse<IReadOnlyList<ServiceDto>>> GetActiveServicesAsync(CancellationToken cancellationToken = default);
        Task<ApiResponse<List<WebsiteServiceResponse>>> GetWebsiteServicesAsync(CancellationToken cancellationToken = default);
        // Next free "DVnnn" code for a new service
        Task<ApiResponse<string>> GetNextServiceCodeAsync(CancellationToken cancellationToken = default);
        Task<ApiResponse<ServiceDto>> GetServiceByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<ApiResponse<ServiceDto>> GetServiceByCodeAsync(string code, CancellationToken cancellationToken = default);
        Task<ApiResponse<ServiceDto>> CreateServiceAsync(CreateServiceRequest request, CancellationToken cancellationToken = default);
        Task<ApiResponse<ServiceDto>> UpdateServiceAsync(int id, UpdateServiceRequest request, CancellationToken cancellationToken = default);
        Task<ApiResponse<ServiceDto>> ToggleServiceStatusAsync(int id, bool isActive, CancellationToken cancellationToken = default);
        Task<ApiResponse<ServiceDto>> DeactivateServiceAsync(int id, CancellationToken cancellationToken = default);
        // How many booked appointments of today or later use the service, for the warning before turning it off
        Task<ApiResponse<ServiceDeactivationImpactDto>> GetDeactivationImpactAsync(int id, CancellationToken cancellationToken = default);
        Task<ApiResponse<ServiceDto>> ActivateServiceAsync(int id, CancellationToken cancellationToken = default);
        Task<ApiResponse<bool>> DeleteServiceAsync(int id, CancellationToken cancellationToken = default);
        // Sets the sessions filled in when the doctor plans the service (an empty list removes the template)
        Task<ApiResponse<ServiceDto>> SaveSessionTemplateAsync(int id, SaveServiceSessionTemplateRequest request, CancellationToken cancellationToken = default);
        // Same, for one variant of a service that has several variants
        Task<ApiResponse<ServiceVariantDto>> SaveVariantSessionTemplateAsync(int serviceId, int variantId, SaveServiceSessionTemplateRequest request, CancellationToken cancellationToken = default);

        // Service variants (clinic manager)
        Task<ApiResponse<IReadOnlyList<ServiceVariantDto>>> GetVariantsAsync(int serviceId, CancellationToken cancellationToken = default);
        Task<ApiResponse<ServiceVariantDto>> CreateVariantAsync(int serviceId, SaveServiceVariantRequest request, CancellationToken cancellationToken = default);
        Task<ApiResponse<ServiceVariantDto>> UpdateVariantAsync(int serviceId, int variantId, SaveServiceVariantRequest request, CancellationToken cancellationToken = default);
        Task<ApiResponse<ServiceVariantDto>> ToggleVariantStatusAsync(int serviceId, int variantId, bool isActive, CancellationToken cancellationToken = default);
        Task<ApiResponse<bool>> DeleteVariantAsync(int serviceId, int variantId, CancellationToken cancellationToken = default);
    }
}
