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

        // A new order for the same film after the doctor rejected it: not charged again, first in the imaging queue
        Task<ImagingRequestResponse> CreateRetakeAsync(
            string userId,
            long originalRequestId,
            string reason,
            CancellationToken cancellationToken = default);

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

        // "Gọi vào chụp": every open order of the patient's visit is called in the imaging queue and the patient is told
        // Refused with QueueConstants.CallOutOfOrderCode while others wait ahead in the imaging queue, unless force (confirmed)
        Task<List<ImagingRequestQueueResponse>> CallPatientAsync(long requestId, string? technicianUserId = null, bool force = false,
            CancellationToken cancellationToken = default);

        // "Có mặt": the called patient is in the imaging room (every open order of the visit); "Bắt đầu" is ReceiveAsync
        Task<List<ImagingRequestQueueResponse>> MarkPresentAsync(long requestId, CancellationToken cancellationToken = default);

        // "Vắng mặt": called and not there, the patient waits again behind the others and is told
        Task<List<ImagingRequestQueueResponse>> MarkAbsentAsync(long requestId, CancellationToken cancellationToken = default);

        Task<bool> ProcessSimulatorWebhookAsync(
            ImagingSimulatorWebhookPayload payload,
            CancellationToken cancellationToken = default);
    }
}
