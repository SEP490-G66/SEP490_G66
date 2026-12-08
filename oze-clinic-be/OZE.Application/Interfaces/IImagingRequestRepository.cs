using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Domain.Entities;

namespace OZE.Application.Interfaces
{
    public interface IImagingRequestRepository
    {
        Task<Examination?> GetExaminationAsync(long examinationId, CancellationToken cancellationToken = default);
        Task<List<ImagingRequest>> GetByExaminationIdAsync(long examinationId, CancellationToken cancellationToken = default);
        Task<ImagingRequest?> GetByIdAsync(long id, CancellationToken cancellationToken = default);
        Task<ImagingRequest?> GetTrackedByIdAsync(long id, CancellationToken cancellationToken = default);
        // Requests with their patient, service and pictures, tracked for changes
        Task<List<ImagingRequest>> GetTrackedByIdsAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default);
        Task<List<ImagingRequest>> GetQueueAsync(CancellationToken cancellationToken = default);
        // Done or cancelled requests for the history page, newest first. toExclusive is the start of the day after the last day.
        Task<PagedResult<ImagingRequest>> GetHistoryAsync(ImagingHistoryQuery query, long? requestId, DateTimeOffset? from, DateTimeOffset? toExclusive, CancellationToken cancellationToken = default);
        // A request with its patient, doctor and pictures (with the technician who took them)
        Task<ImagingRequest?> GetHistoryDetailAsync(long id, CancellationToken cancellationToken = default);
        // Done or cancelled requests a doctor ordered, with patient, pictures and technician, newest first
        Task<List<ImagingRequest>> GetForReviewAsync(int doctorId, int limit, CancellationToken cancellationToken = default);
        // A request with its examination and pictures, tracked for changes
        Task<ImagingRequest?> GetTrackedWithResultsAsync(long id, CancellationToken cancellationToken = default);
        // Active imaging services the doctor can order (a device modality is set), by name
        Task<List<Service>> GetImagingServicesAsync(CancellationToken cancellationToken = default);
        // One active imaging service by its service code
        Task<Service?> GetImagingServiceAsync(string serviceCode, CancellationToken cancellationToken = default);
        Task SaveChangesAsync(CancellationToken cancellationToken = default);
        Task AddAsync(ImagingRequest request, CancellationToken cancellationToken = default);
        // A service done in the X-ray room; activeOnly: also active and not archived (a retake repeats the service of its order as it was)
        Task<Service?> GetImagingServiceAsync(int serviceId, bool activeOnly, CancellationToken cancellationToken = default);
        // Every active, not archived service done in the X-ray room, by code
        Task<List<Service>> GetImagingServicesAsync(CancellationToken cancellationToken = default);
    }
}
