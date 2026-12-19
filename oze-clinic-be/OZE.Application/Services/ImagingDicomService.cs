using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    // The technician uploads the DICOM files exported by the capture software. Each file names its request in the
    // Accession Number (IR-{id}); OZE compares the patient, service and area in the file with that request.
    // A file is kept only when nothing differs, it is not a copy of a kept one and the request still needs pictures.
    public class ImagingDicomService : IImagingDicomService
    {
        private readonly IImagingRequestRepository _imagingRequestRepository;
        private readonly IImagingCaptureRepository _captureRepository;
        private readonly IStaffRepository _staffRepository;
        private readonly IDicomReader _dicomReader;
        private readonly IImagingFileStore _fileStore;
        private readonly ILogger<ImagingDicomService> _logger;

        public ImagingDicomService(
            IImagingRequestRepository imagingRequestRepository,
            IImagingCaptureRepository captureRepository,
            IStaffRepository staffRepository,
            IDicomReader dicomReader,
            IImagingFileStore fileStore,
            ILogger<ImagingDicomService> logger)
        {
            _imagingRequestRepository = imagingRequestRepository;
            _captureRepository = captureRepository;
            _staffRepository = staffRepository;
            _dicomReader = dicomReader;
            _fileStore = fileStore;
            _logger = logger;
        }

        public async Task<List<DicomInspectResponse>> InspectAsync(
            int patientId,
            List<UploadedImagingFile> files,
            CancellationToken cancellationToken = default)
        {
            ConditionGuard.Ensure(files != null && files.Count > 0, ErrorConstants.ImagingCaptureMessage.DicomFileRequired);
            ConditionGuard.Ensure(files!.Count <= ImagingDicomConstants.InspectMaxFiles, ErrorConstants.ImagingCaptureMessage.UploadTooManyFiles);
            CheckSizes(files);

            var read = files.Select(f => (File: f, Info: _dicomReader.Read(f.Data))).ToList();
            var ids = read.Select(r => ParseAccession(r.Info?.AccessionNumber)).Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
            var requests = ids.Count == 0
                ? new Dictionary<long, ImagingRequest>()
                : (await _imagingRequestRepository.GetTrackedByIdsAsync(ids, cancellationToken)).ToDictionary(r => r.Id);

            // Files of this upload already counted for a request, and the files seen so far (a file sent twice)
            var planned = new Dictionary<long, int>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var answers = new List<DicomInspectResponse>();
            foreach (var (file, info) in read)
            {
                var answer = new DicomInspectResponse { FileName = Path.GetFileName(file.FileName ?? string.Empty) };
                answers.Add(answer);
                if (info == null)
                {
                    answer.Error = ImagingDicomConstants.ErrorNotDicom;
                    continue;
                }

                answer.Accession = info.AccessionNumber;
                answer.PatientId = info.PatientId;
                answer.SopInstanceUid = info.SopInstanceUid;
                var requestId = ParseAccession(info.AccessionNumber);
                if (info.AccessionNumber == null)
                {
                    answer.Error = ImagingDicomConstants.ErrorNoAccession;
                    continue;
                }

                if (requestId == null || !requests.TryGetValue(requestId.Value, out var request))
                {
                    answer.Error = ImagingDicomConstants.ErrorRequestNotFound;
                    continue;
                }

                // A request of another patient: nothing of it is shown here
                if (request.Examination?.PatientId != patientId)
                {
                    answer.Error = ImagingDicomConstants.ErrorOtherPatient;
                    continue;
                }

                answer.RequestId = request.Id;
                answer.Checks = Compare(info, request);
                answer.PreviewDataUrl = Preview(file.Data);

                var hash = Hash(file.Data);
                var copyInUpload = !seen.Add(hash) || (info.SopInstanceUid != null && !seen.Add("sop:" + info.SopInstanceUid));
                var kept = KeptCount(request);
                planned.TryGetValue(request.Id, out var alreadyPlanned);

                answer.Error = StateError(request)
                    ?? (answer.Checks.Any(c => c.Status == ImagingDicomConstants.StatusBad) ? ImagingDicomConstants.ErrorMismatch : null)
                    ?? (copyInUpload || await _captureRepository.HasResultAsync(info.SopInstanceUid, hash, cancellationToken)
                        ? ImagingDicomConstants.ErrorDuplicate : null)
                    ?? (kept + alreadyPlanned >= request.RequiredImageCount ? ImagingDicomConstants.ErrorFull : null);

                if (answer.Error == null)
                {
                    planned[request.Id] = alreadyPlanned + 1;
                }
            }

            return answers;
        }

        public async Task<ImagingStoredImageResponse> AcceptAsync(
            string technicianUserId,
            long imagingRequestId,
            UploadedImagingFile file,
            CancellationToken cancellationToken = default)
        {
            ConditionGuard.Ensure(file != null && file.Data.Length > 0, ErrorConstants.ImagingCaptureMessage.DicomFileRequired);
            CheckSizes(new List<UploadedImagingFile> { file! });
            var name = Path.GetFileName(file!.FileName ?? string.Empty);

            var technician = await _staffRepository.GetByUserIdAsync(technicianUserId);
            ConditionGuard.Ensure<NotFoundException>(technician != null, ErrorConstants.ImagingCaptureMessage.TechnicianNotFound);

            var request = (await _imagingRequestRepository.GetTrackedByIdsAsync(new[] { imagingRequestId }, cancellationToken)).FirstOrDefault();
            ConditionGuard.Ensure<NotFoundException>(request != null, ErrorConstants.ImagingRequestMessage.RequestNotFound);

            var info = _dicomReader.Read(file.Data);
            ConditionGuard.Ensure(info != null, string.Format(ErrorConstants.ImagingCaptureMessage.DicomInvalid, name));

            // A file names its own request: one exported for another request (another patient) never goes here
            ConditionGuard.Ensure(
                ParseAccession(info!.AccessionNumber) == request!.Id,
                string.Format(ErrorConstants.ImagingCaptureMessage.DicomOtherRequest, name, info.AccessionNumber?.Trim() ?? "-", request.Id));

            // The same checks as the inspection: the screen may be old, the database decides
            var hash = Hash(file.Data);
            var error = StateError(request)
                  ?? (Compare(info, request).Any(c => c.Status == ImagingDicomConstants.StatusBad) ? ImagingDicomConstants.ErrorMismatch : null)
                  ?? (await _captureRepository.HasResultAsync(info.SopInstanceUid, hash, cancellationToken) ? ImagingDicomConstants.ErrorDuplicate : null)
                  ?? (KeptCount(request) >= request.RequiredImageCount ? ImagingDicomConstants.ErrorFull : null);
            ConditionGuard.Ensure(error == null, string.Format(ErrorConstants.ImagingCaptureMessage.DicomRejected, name, error));

            // The picture doctors look at is a PNG drawn from the file; the DICOM file is kept next to it
            var png = _dicomReader.RenderPng(file.Data);
            ConditionGuard.Ensure(png != null, string.Format(ErrorConstants.ImagingCaptureMessage.DicomInvalid, name));

            var now = ClinicClock.UtcNow;
            var folder = string.Join('/',
                now.ToString("yyyy", CultureInfo.InvariantCulture),
                now.ToString("MM", CultureInfo.InvariantCulture),
                ImagingCaptureConstants.OrderReferencePrefix + request.Id);
            var stem = $"dicom_{Guid.NewGuid():N}";
            var dicomPath = $"{folder}/{stem}{ImagingDicomConstants.DicomExtension}";
            var pngPath = $"{folder}/{stem}.png";
            await _fileStore.SaveAsync(dicomPath, file.Data, cancellationToken);
            await _fileStore.SaveAsync(pngPath, png!, cancellationToken);

            var result = new ImagingResult
            {
                ImagingRequestId = request.Id,
                UploadedByTechnicianId = technician!.Id,
                FilePath = pngPath,
                FileName = name.Length > ImagingCaptureConstants.FileNameMaxLength ? name[..ImagingCaptureConstants.FileNameMaxLength] : name,
                FileSize = file.Data.LongLength,
                MimeType = ImagingDicomConstants.PngMimeType,
                Source = ImagingDicomConstants.SourceDicom,
                DicomFilePath = dicomPath,
                SopInstanceUid = info.SopInstanceUid,
                ContentHash = hash,
                ReviewStatus = MedicalRecordConstants.PendingImageStatus,
                CreatedAt = now
            };
            _captureRepository.AddResults(new[] { result });
            await _captureRepository.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("DICOM file accepted for imaging request {RequestId} ({Sop})", request.Id, info.SopInstanceUid);
            return new ImagingStoredImageResponse
            {
                ResultId = result.Id,
                FileName = result.FileName,
                FileUrl = $"/api/imaging-results/{result.Id}/file",
                Source = result.Source,
                CreatedAt = result.CreatedAt
            };
        }

        public async Task<List<ImagingStoredImageResponse>> UploadManualAsync(
            string technicianUserId,
            long imagingRequestId,
            List<UploadedImagingFile> files,
            ManualImagingUpload form,
            CancellationToken cancellationToken = default)
        {
            ConditionGuard.Ensure(files != null && files.Count > 0, ErrorConstants.ImagingCaptureMessage.UploadFilesRequired);
            ConditionGuard.Ensure(files!.Count <= ImagingRequestConstants.UploadMaxFiles, ErrorConstants.ImagingCaptureMessage.UploadTooManyFiles);
            CheckSizes(files);
            var source = Required(form?.Source, ErrorConstants.ImagingCaptureMessage.ManualSourceRequired, "Source", ImagingDicomConstants.ManualSourceMaxLength);
            // The screen no longer asks for it: kept only when a caller still sends one
            var evidence = string.IsNullOrWhiteSpace(form?.Evidence)
                ? null
                : Limited(form.Evidence, "Evidence", ImagingDicomConstants.ManualEvidenceMaxLength);

            var hashes = new List<string>();
            foreach (var file in files)
            {
                var name = Path.GetFileName(file.FileName ?? string.Empty);
                var extension = Path.GetExtension(name).ToLowerInvariant();
                ConditionGuard.Ensure(
                    ImagingDicomConstants.ManualExtensions.Contains(extension),
                    string.Format(ErrorConstants.ImagingCaptureMessage.ManualFileTypeInvalid, name));
                // A DICOM file OZE can read is compared field by field from the file itself
                ConditionGuard.Ensure(
                    extension != ImagingDicomConstants.DicomExtension || _dicomReader.Read(file.Data) == null,
                    string.Format(ErrorConstants.ImagingCaptureMessage.ManualReadableDicom, name));
                var hash = Hash(file.Data);
                ConditionGuard.Ensure(
                    !hashes.Contains(hash) && !await _captureRepository.HasResultAsync(null, hash, cancellationToken),
                    string.Format(ErrorConstants.ImagingCaptureMessage.ManualDuplicate, name));
                hashes.Add(hash);
            }

            var technician = await _staffRepository.GetByUserIdAsync(technicianUserId);
            ConditionGuard.Ensure<NotFoundException>(technician != null, ErrorConstants.ImagingCaptureMessage.TechnicianNotFound);

            var request = (await _imagingRequestRepository.GetTrackedByIdsAsync(new[] { imagingRequestId }, cancellationToken)).FirstOrDefault();
            ConditionGuard.Ensure<NotFoundException>(request != null, ErrorConstants.ImagingRequestMessage.RequestNotFound);
            ConditionGuard.Ensure(
                ImagingRequestConstants.QueueStatuses.Contains(request!.RequestStatus),
                string.Format(ErrorConstants.ImagingCaptureMessage.RequestNotOpen, request.RequestStatus));
            ConditionGuard.Ensure(request.ReceivedAt != null, string.Format(ErrorConstants.ImagingCaptureMessage.RequestNotReceived, request.Id));
            var left = request.RequiredImageCount - KeptCount(request);
            ConditionGuard.Ensure(files.Count <= left, string.Format(ErrorConstants.ImagingCaptureMessage.ManualTooMany, request.Id, Math.Max(0, left)));

            var wrong = CompareTyped(form!, request);
            ConditionGuard.Ensure(wrong.Count == 0, string.Format(ErrorConstants.ImagingCaptureMessage.ManualFieldsMismatch, string.Join(", ", wrong)));

            var now = ClinicClock.UtcNow;
            var folder = string.Join('/',
                now.ToString("yyyy", CultureInfo.InvariantCulture),
                now.ToString("MM", CultureInfo.InvariantCulture),
                ImagingCaptureConstants.OrderReferencePrefix + request.Id);
            var results = new List<ImagingResult>();
            for (var i = 0; i < files.Count; i++)
            {
                var file = files[i];
                var name = Path.GetFileName(file.FileName ?? string.Empty);
                var extension = Path.GetExtension(name).ToLowerInvariant();
                // The stored name never comes from the user: only the checked extension is kept
                var path = $"{folder}/{ImagingRequestConstants.UploadFolderPrefix}_{Guid.NewGuid():N}{extension}";
                await _fileStore.SaveAsync(path, file.Data, cancellationToken);
                results.Add(new ImagingResult
                {
                    ImagingRequestId = request.Id,
                    UploadedByTechnicianId = technician!.Id,
                    FilePath = path,
                    FileName = name.Length > ImagingCaptureConstants.FileNameMaxLength ? name[..ImagingCaptureConstants.FileNameMaxLength] : name,
                    FileSize = file.Data.LongLength,
                    MimeType = FileMimeTypeHelper.Of(extension, ImagingRequestConstants.DicomMimeType),
                    Source = ImagingDicomConstants.SourceManual,
                    ContentHash = hashes[i],
                    ManualSource = source,
                    ManualEvidence = evidence,
                    ReviewStatus = MedicalRecordConstants.PendingImageStatus,
                    CreatedAt = now
                });
            }
            _captureRepository.AddResults(results);
            await _captureRepository.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("{Count} images uploaded by hand for imaging request {RequestId}", results.Count, request.Id);
            return results.Select(r => new ImagingStoredImageResponse
            {
                ResultId = r.Id,
                FileName = r.FileName,
                FileUrl = $"/api/imaging-results/{r.Id}/file",
                Source = r.Source,
                CreatedAt = r.CreatedAt
            }).ToList();
        }

        private static string Limited(string value, string label, int maxLength)
        {
            var text = value.Trim();
            ConditionGuard.Ensure(text.Length <= maxLength, string.Format(ErrorConstants.ImagingCaptureMessage.ManualTextTooLong, label, maxLength));
            return text;
        }

        private static string Required(string? value, string missingMessage, string label, int maxLength)
        {
            var text = value?.Trim() ?? string.Empty;
            ConditionGuard.Ensure(text.Length > 0, missingMessage);
            ConditionGuard.Ensure(text.Length <= maxLength, string.Format(ErrorConstants.ImagingCaptureMessage.ManualTextTooLong, label, maxLength));
            return text;
        }

        // The details the technician read on the source record, against the request. Returns the fields that are
        // missing or differ; a name that differs only by accents is accepted (the screen asks to check it).
        private static List<string> CompareTyped(ManualImagingUpload form, ImagingRequest request)
        {
            var patient = request.Examination?.Patient;
            var wrong = new List<string>();

            var code = (form.PatientCode ?? string.Empty).Replace(" ", string.Empty);
            if (code.Length == 0 || !string.Equals(code, patient?.PatientCode?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                wrong.Add(ImagingDicomConstants.FieldPatientCode);
            }

            if (string.IsNullOrWhiteSpace(form.PatientName) || Plain(form.PatientName) != Plain(patient?.FullName))
            {
                wrong.Add(ImagingDicomConstants.FieldPatientName);
            }

            // The name on the OZE request: the service name, or for an old order the Vietnamese name of its type
            var typedService = Plain(form.Service);
            var typeLabel = request.ImagingType != null && ImagingRequestConstants.ImagingTypeLabels.TryGetValue(request.ImagingType, out var label) ? label : null;
            if (typedService.Length == 0
                || (typedService != Plain(request.Service?.ServiceName) && typedService != Plain(request.Service?.ServiceCode)
                    && typedService != Plain(request.ImagingType) && typedService != Plain(typeLabel)))
            {
                wrong.Add(ImagingDicomConstants.FieldService);
            }

            if (!string.IsNullOrWhiteSpace(request.TargetArea))
            {
                // Tooth numbers decide when the area has any ("RÄƒng 36, 37" = "36 37"); otherwise the words do
                var ozeTeeth = Digits(request.TargetArea);
                var same = ozeTeeth.Length > 0 ? Digits(form.Area) == ozeTeeth : Plain(form.Area) == Plain(request.TargetArea);
                if (string.IsNullOrWhiteSpace(form.Area) || !same)
                {
                    wrong.Add(ImagingDicomConstants.FieldArea);
                }
            }

            return wrong;
        }

        private static string Digits(string? value) =>
            string.Join(',', System.Text.RegularExpressions.Regex.Matches(value ?? string.Empty, "[0-9]+").Select(m => m.Value).Order(StringComparer.Ordinal));

        private static void CheckSizes(List<UploadedImagingFile> files)
        {
            foreach (var file in files)
            {
                ConditionGuard.Ensure(file.Data.Length > 0, string.Format(ErrorConstants.ImagingCaptureMessage.UploadFileEmpty, file.FileName));
                ConditionGuard.Ensure(
                    file.Data.LongLength <= ImagingRequestConstants.UploadMaxFileBytes,
                    string.Format(ErrorConstants.ImagingCaptureMessage.UploadFileTooLarge, file.FileName));
            }
        }

        public async Task DeleteImageAsync(
            string technicianUserId,
            long imagingRequestId,
            long resultId,
            CancellationToken cancellationToken = default)
        {
            var technician = await _staffRepository.GetByUserIdAsync(technicianUserId);
            ConditionGuard.Ensure<NotFoundException>(technician != null, ErrorConstants.ImagingCaptureMessage.TechnicianNotFound);

            var request = (await _imagingRequestRepository.GetTrackedByIdsAsync(new[] { imagingRequestId }, cancellationToken)).FirstOrDefault();
            ConditionGuard.Ensure<NotFoundException>(request != null, ErrorConstants.ImagingRequestMessage.RequestNotFound);

            var result = request!.Results.FirstOrDefault(r => r.Id == resultId);
            ConditionGuard.Ensure<NotFoundException>(result != null, string.Format(ErrorConstants.ImagingCaptureMessage.ImageNotFound, request.Id));

            // Once sent the doctor may have seen it: the picture stays, and a wrong one is fixed by a retake
            ConditionGuard.Ensure(
                StateError(request) == null && result!.ReviewStatus == MedicalRecordConstants.PendingImageStatus,
                string.Format(ErrorConstants.ImagingCaptureMessage.ImageLocked, request.Id));

            var paths = new[] { result!.FilePath, result.DicomFilePath };
            _captureRepository.RemoveResult(result);
            await _captureRepository.SaveChangesAsync(cancellationToken);
            foreach (var path in paths.Where(p => !string.IsNullOrWhiteSpace(p)))
            {
                await _fileStore.DeleteAsync(path!, cancellationToken);
            }

            // Who removed which picture, as the row itself is gone
            _logger.LogInformation(
                "Image {ResultId} ({FileName}, {Source}) removed from imaging request {RequestId} by technician {TechnicianId}",
                result.Id, result.FileName, result.Source, request.Id, technician!.Id);
        }

        // Closed or not yet received: no picture can be added
        private static string? StateError(ImagingRequest request) =>
            !ImagingRequestConstants.QueueStatuses.Contains(request.RequestStatus) ? ImagingDicomConstants.ErrorClosed
            : request.ReceivedAt == null ? ImagingDicomConstants.ErrorNotReceived
            : null;

        private static int KeptCount(ImagingRequest request) =>
            request.Results.Count(r => r.ReviewStatus != MedicalRecordConstants.RejectedImageStatus);

        // "IR-82" (any case) or "82"
        private static long? ParseAccession(string? accession)
        {
            var value = accession?.Trim() ?? string.Empty;
            if (value.StartsWith(ImagingCaptureConstants.OrderReferencePrefix, StringComparison.OrdinalIgnoreCase))
            {
                value = value[ImagingCaptureConstants.OrderReferencePrefix.Length..];
            }

            return long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
        }

        private static List<DicomFieldCheck> Compare(DicomFileInfo info, ImagingRequest request)
        {
            var patient = request.Examination?.Patient;
            var serviceName = request.Service?.ServiceName ?? request.ImagingType;

            return new List<DicomFieldCheck>
            {
                Check(ImagingDicomConstants.FieldAccession, info.AccessionNumber, ImagingCaptureConstants.OrderReferencePrefix + request.Id,
                    ParseAccession(info.AccessionNumber) == request.Id ? ImagingDicomConstants.StatusOk : ImagingDicomConstants.StatusBad),
                Check(ImagingDicomConstants.FieldPatientCode, info.PatientId, patient?.PatientCode,
                    Exact(info.PatientId, patient?.PatientCode, missingIsWarn: false)),
                Check(ImagingDicomConstants.FieldPatientName, info.PatientName, patient?.FullName?.Trim(), Name(info.PatientName, patient?.FullName)),
                // The capture software names the service by its code; a name typed in by hand is accepted too
                Check(ImagingDicomConstants.FieldService, info.StudyDescription, serviceName,
                    info.StudyDescription == null ? ImagingDicomConstants.StatusWarn
                    : Plain(info.StudyDescription) == Plain(request.Service?.ServiceCode) || Plain(info.StudyDescription) == Plain(serviceName)
                        ? ImagingDicomConstants.StatusOk : ImagingDicomConstants.StatusBad),
                Check(ImagingDicomConstants.FieldArea, info.Area, request.TargetArea,
                    string.IsNullOrWhiteSpace(request.TargetArea) ? ImagingDicomConstants.StatusOk
                    : info.Area == null ? ImagingDicomConstants.StatusWarn
                    : Plain(info.Area) == Plain(request.TargetArea) ? ImagingDicomConstants.StatusOk : ImagingDicomConstants.StatusBad)
            };
        }

        private static DicomFieldCheck Check(string field, string? fileValue, string? ozeValue, string status) =>
            new() { Field = field, FileValue = fileValue, OzeValue = ozeValue, Status = status };

        private static string Exact(string? fileValue, string? ozeValue, bool missingIsWarn)
        {
            if (string.IsNullOrWhiteSpace(fileValue))
            {
                return missingIsWarn ? ImagingDicomConstants.StatusWarn : ImagingDicomConstants.StatusBad;
            }

            return string.Equals(fileValue.Trim(), ozeValue?.Trim(), StringComparison.OrdinalIgnoreCase)
                ? ImagingDicomConstants.StatusOk
                : ImagingDicomConstants.StatusBad;
        }

        // Same letters → ok; same letters without accents (machines often drop them) → warn; else bad
        private static string Name(string? fileValue, string? ozeValue)
        {
            if (string.IsNullOrWhiteSpace(fileValue))
            {
                return ImagingDicomConstants.StatusBad;
            }

            if (string.Equals(Collapse(fileValue), Collapse(ozeValue), StringComparison.Ordinal))
            {
                return ImagingDicomConstants.StatusOk;
            }

            return Plain(fileValue) == Plain(ozeValue) ? ImagingDicomConstants.StatusWarn : ImagingDicomConstants.StatusBad;
        }

        private static string Collapse(string? value) =>
            string.Join(' ', (value ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)).Normalize(NormalizationForm.FormC);

        // Lower case, no accents, đ → d, single spaces, '_' as a space (service codes)
        private static string Plain(string? value)
        {
            var decomposed = Collapse(value?.Replace('_', ' ')).Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(decomposed.Length);
            foreach (var c in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                {
                    builder.Append(c switch { 'đ' => 'd', 'Đ' => 'D', _ => c });
                }
            }

            return builder.ToString().ToLowerInvariant();
        }

        private string? Preview(byte[] data)
        {
            var png = _dicomReader.RenderPng(data, ImagingDicomConstants.PreviewMaxSize);
            return png == null ? null : "data:" + ImagingDicomConstants.PngMimeType + ";base64," + Convert.ToBase64String(png);
        }

        private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    }
}
