using OZE.Common.Models;

namespace OZE.Application.Interfaces
{
    // DICOM files uploaded by the technician: each file goes to the request named by its Accession Number
    public interface IImagingDicomService
    {
        // Reads every file and matches it with its request (of this patient); stores nothing
        Task<List<DicomInspectResponse>> InspectAsync(
            int patientId,
            List<UploadedImagingFile> files,
            CancellationToken cancellationToken = default);

        // Checks the file again and keeps it in the store (Kho ảnh) of the request
        Task<ImagingStoredImageResponse> AcceptAsync(
            string technicianUserId,
            long imagingRequestId,
            UploadedImagingFile file,
            CancellationToken cancellationToken = default);

        // Pictures uploaded by hand (no DICOM file OZE can read): kept when the details read on the source match the request
        Task<List<ImagingStoredImageResponse>> UploadManualAsync(
            string technicianUserId,
            long imagingRequestId,
            List<UploadedImagingFile> files,
            ManualImagingUpload form,
            CancellationToken cancellationToken = default);

        // Removes a picture from the store (Kho ảnh) before the request is sent to the doctor: a wrong or blurred picture
        // is taken out and another one uploaded in its place
        Task DeleteImageAsync(
            string technicianUserId,
            long imagingRequestId,
            long resultId,
            CancellationToken cancellationToken = default);
    }
}
