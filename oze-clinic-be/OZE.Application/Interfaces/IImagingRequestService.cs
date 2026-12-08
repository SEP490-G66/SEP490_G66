using OZE.Common.Models;

namespace OZE.Application.Interfaces
{
    public interface IImagingRequestService
    {
        Task<ImagingRequestResponse> CreateAsync(
            string userId,
            long examinationId,
            CreateImagingRequest request,
            CancellationToken cancellationToken = default);

        // isRetake: a retake asked after reviewing the film, free and sent straight to the technician
        Task<ImagingRequestResponse> CreateAsync(
            string userId,
            long examinationId,
            CreateImagingRequest request,
            bool isRetake,
            CancellationToken cancellationToken = default);

        // A paid order (or a free retake) reaches the technician: notification and imaging queue entry
        Task SendToTechnicianAsync(OZE.Domain.Entities.ImagingRequest imagingRequest, OZE.Domain.Entities.Examination examination, CancellationToken cancellationToken = default);

        // Active imaging services (X-ray room) with their price, for the doctor's order form
        Task<List<ImagingServiceResponse>> GetServicesAsync(CancellationToken cancellationToken = default);

        Task<List<ImagingRequestResponse>> GetByExaminationAsync(
            string userId,
            long examinationId,
            CancellationToken cancellationToken = default);

        Task<ImagingRequestResponse> GetByIdAsync(
            string userId,
            long id,
            CancellationToken cancellationToken = default);

        Task<ImagingRequestResponse> CancelAsync(
            string userId,
            long id,
            CancelImagingRequest request,
            CancellationToken cancellationToken = default);

        Task<List<ImagingRequestQueueResponse>> GetQueueAsync(CancellationToken cancellationToken = default);

        // Imaging services the doctor can order
        Task<List<ImagingServiceResponse>> GetImagingServicesAsync(CancellationToken cancellationToken = default);

        Task<ImagingRequestResponse> CompleteAsync(
            long id,
            string? technicianUserId = null,
            string? notes = null,
            CancellationToken cancellationToken = default);

        // The technician takes the patient in: every given request (all of one patient) becomes InProgress
        Task<List<ImagingRequestQueueResponse>> ReceiveAsync(
            string technicianUserId,
            ReceiveImagingRequests request,
            CancellationToken cancellationToken = default);

        Task<bool> ProcessSimulatorWebhookAsync(
            ImagingSimulatorWebhookPayload payload,
            CancellationToken cancellationToken = default);
    }
}
