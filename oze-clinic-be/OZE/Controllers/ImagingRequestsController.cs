using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Controllers
{
    [ApiController]
    [Authorize]
    [Route("api")]
    public class ImagingRequestsController : BaseApiController
    {
        private readonly IImagingRequestService _imagingRequestService;

        public ImagingRequestsController(IImagingRequestService imagingRequestService)
        {
            _imagingRequestService = imagingRequestService;
        }

        /// <summary>
        /// Returns Pending and In Progress imaging requests for the technician queue (UC-55, BR-081).
        /// </summary>
        [Authorize(Roles = RoleConstants.DentalImagingTechnicianRole)]
        [HttpGet("imaging-requests/queue")]
        public async Task<ActionResult<ApiResponse<List<ImagingRequestQueueResponse>>>> GetQueueAsync(
            CancellationToken cancellationToken)
        {
            var queue = await _imagingRequestService.GetQueueAsync(cancellationToken);
            var message = queue.Count == 0
                ? ErrorConstants.ImagingRequestMessage.QueueEmpty
                : "Success";

            return Ok(ApiResponse<List<ImagingRequestQueueResponse>>.SuccessResult(queue, message));
        }

        /// <summary>
        /// Returns the imaging services the doctor can order (UC-82); the technician filters the history by them.
        /// </summary>
        [Authorize(Roles = RoleConstants.DoctorRole + "," + RoleConstants.DentalImagingTechnicianRole)]
        [HttpGet("imaging-requests/services")]
        public async Task<ActionResult<ApiResponse<List<ImagingServiceResponse>>>> GetImagingServicesAsync(
            CancellationToken cancellationToken)
        {
            var services = await _imagingRequestService.GetImagingServicesAsync(cancellationToken);
            return Ok(ApiResponse<List<ImagingServiceResponse>>.SuccessResult(services));
        }

        /// <summary>
        /// Returns the imaging requests of one examination for the examining doctor (UC-82).
        /// </summary>
        [Authorize(Roles = RoleConstants.DoctorRole)]
        [HttpGet("examinations/{examinationId:long}/imaging-requests")]
        public async Task<ActionResult<ApiResponse<List<ImagingRequestResponse>>>> GetByExaminationAsync(
            long examinationId,
            CancellationToken cancellationToken)
        {
            var requests = await _imagingRequestService.GetByExaminationAsync(
                CurrentUserId ?? string.Empty,
                examinationId,
                cancellationToken);

            return Ok(ApiResponse<List<ImagingRequestResponse>>.SuccessResult(requests));
        }

        /// <summary>
        /// Returns one imaging request for the doctor who created it (UC-82).
        /// </summary>
        [Authorize(Roles = RoleConstants.DoctorRole)]
        [HttpGet("imaging-requests/{id:long}")]
        public async Task<ActionResult<ApiResponse<ImagingRequestResponse>>> GetByIdAsync(
            long id,
            CancellationToken cancellationToken)
        {
            var request = await _imagingRequestService.GetByIdAsync(
                CurrentUserId ?? string.Empty,
                id,
                cancellationToken);

            return Ok(ApiResponse<ImagingRequestResponse>.SuccessResult(request));
        }

        /// <summary>
        /// Cancels a Pending imaging request and stores the doctor's reason (UC-82).
        /// </summary>
        [Authorize(Roles = RoleConstants.DoctorRole)]
        [HttpPost("imaging-requests/{id:long}/cancel")]
        public async Task<ActionResult<ApiResponse<ImagingRequestResponse>>> CancelAsync(
            long id,
            [FromBody] CancelImagingRequest request,
            CancellationToken cancellationToken)
        {
            var cancelled = await _imagingRequestService.CancelAsync(
                CurrentUserId ?? string.Empty,
                id,
                request,
                cancellationToken);

            return Ok(ApiResponse<ImagingRequestResponse>.SuccessResult(
                cancelled,
                ErrorConstants.ImagingRequestMessage.RequestCancelled));
        }

        /// <summary>
        /// Creates a Pending imaging request for an in-progress examination and notifies active imaging technicians (UC-82).
        /// </summary>
        [Authorize(Roles = RoleConstants.DoctorRole)]
        [HttpPost("examinations/{examinationId:long}/imaging-requests")]
        public async Task<ActionResult<ApiResponse<ImagingRequestResponse>>> CreateAsync(
            long examinationId,
            [FromBody] CreateImagingRequest request,
            CancellationToken cancellationToken)
        {
            var created = await _imagingRequestService.CreateAsync(
                CurrentUserId ?? string.Empty,
                examinationId,
                request,
                cancellationToken);

            return Ok(ApiResponse<ImagingRequestResponse>.SuccessResult(
                created,
                ErrorConstants.ImagingRequestMessage.RequestSubmitted));
        }

        /// <summary>
        /// The technician takes the patient in: every given request (all of one patient) is received at once.
        /// </summary>
        [Authorize(Roles = RoleConstants.DentalImagingTechnicianRole)]
        [HttpPost("imaging-requests/receive")]
        public async Task<ActionResult<ApiResponse<List<ImagingRequestQueueResponse>>>> ReceiveAsync(
            [FromBody] ReceiveImagingRequests request,
            CancellationToken cancellationToken)
        {
            var received = await _imagingRequestService.ReceiveAsync(CurrentUserId ?? string.Empty, request, cancellationToken);
            return Ok(ApiResponse<List<ImagingRequestQueueResponse>>.SuccessResult(received, ErrorConstants.ImagingCaptureMessage.RequestsReceived));
        }

        /// <summary>
        /// "Gọi vào chụp": calls the patient of this request into the imaging room (all open orders of the visit at once).
        /// </summary>
        [Authorize(Roles = RoleConstants.DentalImagingTechnicianRole)]
        [HttpPost("imaging-requests/{id:long}/call")]
        public async Task<ActionResult<ApiResponse<List<ImagingRequestQueueResponse>>>> CallAsync(
            long id,
            [FromQuery] bool force,
            CancellationToken cancellationToken)
        {
            // force: the technician confirmed calling this patient although others wait ahead (409 QUEUE_CALL_OUT_OF_ORDER without it)
            var rows = await _imagingRequestService.CallPatientAsync(id, CurrentUserId, force, cancellationToken);
            return Ok(ApiResponse<List<ImagingRequestQueueResponse>>.SuccessResult(rows, "Patient called to the imaging room."));
        }

        /// <summary>
        /// "Có mặt": the called patient is in the imaging room (all open orders of the visit at once). The technician then
        /// checks the patient's identity and starts ("Tiếp nhận", receive).
        /// </summary>
        [Authorize(Roles = RoleConstants.DentalImagingTechnicianRole)]
        [HttpPost("imaging-requests/{id:long}/attend")]
        public async Task<ActionResult<ApiResponse<List<ImagingRequestQueueResponse>>>> AttendAsync(
            long id,
            CancellationToken cancellationToken)
        {
            var rows = await _imagingRequestService.MarkPresentAsync(id, cancellationToken);
            return Ok(ApiResponse<List<ImagingRequestQueueResponse>>.SuccessResult(rows, "Patient is in the imaging room."));
        }

        /// <summary>
        /// "Vắng mặt": the called patient is not there and waits again behind the others (all open orders of the visit at once).
        /// </summary>
        [Authorize(Roles = RoleConstants.DentalImagingTechnicianRole)]
        [HttpPost("imaging-requests/{id:long}/absent")]
        public async Task<ActionResult<ApiResponse<List<ImagingRequestQueueResponse>>>> MarkAbsentAsync(
            long id,
            CancellationToken cancellationToken)
        {
            var rows = await _imagingRequestService.MarkAbsentAsync(id, cancellationToken);
            return Ok(ApiResponse<List<ImagingRequestQueueResponse>>.SuccessResult(rows, "Patient was not there and has moved back in the imaging queue."));
        }

        /// <summary>
        /// Marks an imaging request as Completed by the technician and sends the results to the doctor who ordered them; the patient goes back to that doctor's queue in the place they held (UC-55).
        /// </summary>
        [Authorize(Roles = RoleConstants.DentalImagingTechnicianRole)]
        [HttpPost("imaging-requests/{id:long}/complete")]
        public async Task<ActionResult<ApiResponse<ImagingRequestResponse>>> CompleteAsync(
            long id,
            CancellationToken cancellationToken)
        {
            var result = await _imagingRequestService.CompleteAsync(id, CurrentUserId, null, cancellationToken);
            return Ok(ApiResponse<ImagingRequestResponse>.SuccessResult(result, "Imaging completed. The results have been sent to the doctor and the patient is back in the doctor's queue."));
        }
    }
}
