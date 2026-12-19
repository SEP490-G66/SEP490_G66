using OZE.Domain.Entities;

namespace OZE.Application.Interfaces
{
    public interface IImagingCaptureRepository
    {
        Task AddAsync(ImagingCapture capture, CancellationToken cancellationToken = default);
        // Tracked, so the capture can be updated
        Task<ImagingCapture?> GetBySimulationIdAsync(string simulationId, CancellationToken cancellationToken = default);
        Task<bool> HasRunningCaptureAsync(long imagingRequestId, CancellationToken cancellationToken = default);
        // Completed captures of these requests, newest first
        Task<List<ImagingCapture>> GetCompletedByRequestIdsAsync(IReadOnlyCollection<long> imagingRequestIds, CancellationToken cancellationToken = default);
        Task<List<ImagingResult>> GetResultsAsync(long imagingRequestId, CancellationToken cancellationToken = default);
        // A kept picture (not rejected) with this DICOM instance UID or this file content already exists
        Task<bool> HasResultAsync(string? sopInstanceUid, string contentHash, CancellationToken cancellationToken = default);
        void AddResults(IEnumerable<ImagingResult> results);
        void RemoveResult(ImagingResult result);
        // With its request, examination and patient, to check who may see it
        Task<ImagingResult?> GetResultWithOwnerAsync(long resultId, CancellationToken cancellationToken = default);
        Task SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
