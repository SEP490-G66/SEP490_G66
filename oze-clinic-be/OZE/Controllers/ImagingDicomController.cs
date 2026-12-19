using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Controllers
{
    // DICOM files exported by the capture software, uploaded by the technician
    [ApiController]
    [Authorize(Roles = RoleConstants.DentalImagingTechnicianRole)]
    [Route("api")]
    public class ImagingDicomController : BaseApiController
    {
        private readonly IImagingDicomService _dicomService;

        public ImagingDicomController(IImagingDicomService dicomService)
        {
            _dicomService = dicomService;
        }

        /// <summary>
        /// Reads the files and matches each one with the request named by its Accession Number. Nothing is stored.
        /// </summary>
        [HttpPost("patients/{patientId:int}/imaging-dicom/inspect")]
        [RequestSizeLimit(ImagingRequestConstants.UploadMaxRequestBytes * 2)]
        [RequestFormLimits(MultipartBodyLengthLimit = ImagingRequestConstants.UploadMaxRequestBytes * 2)]
        public async Task<ActionResult<ApiResponse<List<DicomInspectResponse>>>> InspectAsync(
            int patientId,
            [FromForm] List<IFormFile> files,
            CancellationToken cancellationToken)
        {
            var uploaded = await ReadAsync(files, cancellationToken);
            var answers = await _dicomService.InspectAsync(patientId, uploaded, cancellationToken);
            return Ok(ApiResponse<List<DicomInspectResponse>>.SuccessResult(answers));
        }

        /// <summary>
        /// Keeps one checked DICOM file in the store (Kho ảnh) of its request.
        /// </summary>
        [HttpPost("imaging-requests/{id:long}/dicom")]
        [RequestSizeLimit(ImagingRequestConstants.UploadMaxFileBytes + 1024 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = ImagingRequestConstants.UploadMaxFileBytes + 1024 * 1024)]
        public async Task<ActionResult<ApiResponse<ImagingStoredImageResponse>>> AcceptAsync(
            long id,
            IFormFile file,
            CancellationToken cancellationToken)
        {
            var uploaded = (await ReadAsync(file == null ? new List<IFormFile>() : new List<IFormFile> { file }, cancellationToken)).FirstOrDefault();
            var stored = await _dicomService.AcceptAsync(CurrentUserId ?? string.Empty, id, uploaded!, cancellationToken);
            return Ok(ApiResponse<ImagingStoredImageResponse>.SuccessResult(stored, ErrorConstants.ImagingCaptureMessage.DicomAccepted));
        }

        /// <summary>
        /// Pictures uploaded by hand ("files": .jpg, .jpeg, .png, or a .dcm OZE cannot read) with the reason, the source,
        /// and the details read on the source record.
        /// </summary>
        [HttpPost("imaging-requests/{id:long}/manual-images")]
        [RequestSizeLimit(ImagingRequestConstants.UploadMaxRequestBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = ImagingRequestConstants.UploadMaxRequestBytes)]
        public async Task<ActionResult<ApiResponse<List<ImagingStoredImageResponse>>>> UploadManualAsync(
            long id,
            [FromForm] List<IFormFile> files,
            [FromForm] ManualImagingUpload form,
            CancellationToken cancellationToken)
        {
            var uploaded = await ReadAsync(files, cancellationToken);
            var stored = await _dicomService.UploadManualAsync(CurrentUserId ?? string.Empty, id, uploaded, form, cancellationToken);
            return Ok(ApiResponse<List<ImagingStoredImageResponse>>.SuccessResult(stored, ErrorConstants.ImagingCaptureMessage.ManualImagesAccepted));
        }

        /// <summary>
        /// Removes a picture from the store (Kho ảnh) of a request not sent to the doctor yet.
        /// </summary>
        [HttpDelete("imaging-requests/{id:long}/images/{resultId:long}")]
        public async Task<ActionResult<ApiResponse>> DeleteImageAsync(long id, long resultId, CancellationToken cancellationToken)
        {
            await _dicomService.DeleteImageAsync(CurrentUserId ?? string.Empty, id, resultId, cancellationToken);
            return Ok(ApiResponse.SuccessResult(ErrorConstants.ImagingCaptureMessage.ImageRemoved));
        }

        private static async Task<List<UploadedImagingFile>> ReadAsync(List<IFormFile>? files, CancellationToken cancellationToken)
        {
            var uploaded = new List<UploadedImagingFile>();
            foreach (var file in files ?? new List<IFormFile>())
            {
                using var stream = new MemoryStream();
                await file.CopyToAsync(stream, cancellationToken);
                uploaded.Add(new UploadedImagingFile(file.FileName, file.ContentType, stream.ToArray()));
            }

            return uploaded;
        }
    }
}
