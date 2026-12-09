using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    public class ImagingRequestService : IImagingRequestService
    {
        private readonly IImagingRequestRepository _imagingRequestRepository;
        private readonly IStaffRepository _staffRepository;
        private readonly IAppointmentRepository? _appointmentRepository;
        private readonly IQueueService? _queueService;
        private readonly INotificationService? _notifications;
        private readonly ICashierService? _cashier;

        // cashier puts the price of an order on the visit invoice; the order reaches the technicians once it is paid
        public ImagingRequestService(
            IImagingRequestRepository imagingRequestRepository,
            IStaffRepository staffRepository,
            IAppointmentRepository? appointmentRepository = null,
            IQueueService? queueService = null,
            INotificationService? notifications = null,
            ICashierService? cashier = null)
        {
            _cashier = cashier;
            _imagingRequestRepository = imagingRequestRepository;
            _staffRepository = staffRepository;
            _appointmentRepository = appointmentRepository;
            _queueService = queueService;
            _notifications = notifications;
        }

        public async Task<ImagingRequestResponse> CreateAsync(
            string userId,
            long examinationId,
            CreateImagingRequest request,
            CancellationToken cancellationToken = default)
        {
            var doctor = await _staffRepository.GetByUserIdAsync(userId);
            ConditionGuard.Ensure<NotFoundException>(doctor != null, ErrorConstants.MedicalRecordMessage.DoctorNotFound);

            var examination = await _imagingRequestRepository.GetExaminationAsync(examinationId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(examination != null, ErrorConstants.MedicalRecordMessage.ExaminationNotFound);

            ConditionGuard.Ensure<ForbiddenException>(
                examination!.DoctorId == doctor!.Id,
                ErrorConstants.ImagingRequestMessage.NotExaminingDoctor);

            ConditionGuard.Ensure(
                examination.ExaminationStatus == ImagingRequestConstants.InProgressExaminationStatus,
                string.Format(ErrorConstants.ImagingRequestMessage.ExaminationNotInProgress, examination.ExaminationStatus));

            var imagingType = RequireValue(request.ImagingType, ErrorConstants.ImagingRequestMessage.ImagingTypeRequired);
            var targetArea = RequireValue(request.TargetArea, ErrorConstants.ImagingRequestMessage.TargetAreaRequired);
            var clinicalIndication = RequireValue(request.ClinicalIndication, ErrorConstants.ImagingRequestMessage.ClinicalIndicationRequired);

            // The doctor picks one of the imaging services kept in the database
            var service = await _imagingRequestRepository.GetImagingServiceAsync(imagingType, cancellationToken);
            ConditionGuard.Ensure(service != null, ErrorConstants.ImagingRequestMessage.ImagingTypeInvalid);
            var canonicalType = service!.ServiceName.Length <= ImagingRequestConstants.ImagingTypeMaxLength
                ? service.ServiceName
                : service.ServiceName[..ImagingRequestConstants.ImagingTypeMaxLength];
            ConditionGuard.Ensure(targetArea.Length <= ImagingRequestConstants.TargetAreaMaxLength, ErrorConstants.ImagingRequestMessage.TargetAreaInvalid);
            ConditionGuard.Ensure(
                clinicalIndication.Length <= ImagingRequestConstants.ClinicalIndicationMaxLength,
                ErrorConstants.ImagingRequestMessage.ClinicalIndicationInvalid);
            var imageCount = request.ImageCount ?? ImagingCaptureConstants.MinImageCount;
            ConditionGuard.Ensure(
                imageCount >= ImagingCaptureConstants.MinImageCount && imageCount <= ImagingCaptureConstants.MaxImageCount,
                ErrorConstants.ImagingCaptureMessage.ImageCountInvalid);

            // A priced order waits for the patient to pay at the desk before the technicians get it (BR: trả tiền chụp trước)
            var awaitingPayment = _cashier != null && service.ReferencePrice > 0;
            var now = ClinicClock.UtcNow;
            var imagingRequest = new ImagingRequest
            {
                ExaminationId = examination.Id,
                RequestedByDoctorId = doctor.Id,
                ImagingType = canonicalType,
                ServiceId = service.Id,
                TargetArea = targetArea,
                ClinicalIndication = clinicalIndication,
                RequiredImageCount = imageCount,
                RequestStatus = awaitingPayment ? ImagingRequestConstants.AwaitingPayment : ImagingRequestConstants.Pending,
                CreatedAt = now
            };

            await _imagingRequestRepository.AddAsync(imagingRequest, cancellationToken);

            // The price goes on the visit invoice (one invoice per visit, all the films of the order on it); the cashier
            // sends the order to the technicians and the patient to the imaging queue once it is paid
            if (awaitingPayment)
            {
                await _cashier!.AddImagingChargeAsync(imagingRequest.Id, userId, cancellationToken);
                await _cashier.NotifyPatientAtDeskAsync(examination.PatientId, cancellationToken);
            }
            else
            {
                // BR-IMG-02: every active technician is told there is a film to take
                await NotifyAsync(n => n.NotifyRolesAsync(new[] { RoleConstants.DentalImagingTechnicianRole },
                    new NotificationContent(NotificationConstants.Text.NewImagingRequestTitle,
                        string.Format(NotificationConstants.Text.NewImagingRequestMessage, canonicalType, examination.Patient?.FullName?.Trim() ?? string.Empty),
                        NotificationConstants.Reference.ImagingRequest, imagingRequest.Id.ToString()), cancellationToken: cancellationToken));
            }

            // Unblock doctor so doctor can examine other waiting patients while this patient pays and goes to the imaging room
            if (examination.Appointment != null)
            {
                examination.Appointment.Status = AppointmentConstants.CheckedInStatus;
                examination.Appointment.UpdatedAt = now;
                if (_appointmentRepository != null)
                {
                    await _appointmentRepository.UpdateAsync(examination.Appointment);
                }
            }

            if (_queueService != null && examination.Appointment != null)
            {
                await _queueService.UpdateStatusAsync(examination.AppointmentId, QueueConstants.ExaminationType, QueueConstants.Waiting, cancellationToken);
            }

            if (!awaitingPayment && _queueService != null && examination.Appointment != null)
            {
                await _queueService.EnqueueAsync(
                    examination.AppointmentId,
                    QueueConstants.ImagingType,
                    null,
                    null,
                    1,
                    $"Imaging: {canonicalType} - {targetArea}",
                    cancellationToken);
            }

            return ToResponse(imagingRequest, examination.PatientId);
        }

        public async Task<List<ImagingRequestResponse>> GetByExaminationAsync(
            string userId,
            long examinationId,
            CancellationToken cancellationToken = default)
        {
            var doctor = await _staffRepository.GetByUserIdAsync(userId);
            ConditionGuard.Ensure<NotFoundException>(doctor != null, ErrorConstants.MedicalRecordMessage.DoctorNotFound);

            var examination = await _imagingRequestRepository.GetExaminationAsync(examinationId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(examination != null, ErrorConstants.MedicalRecordMessage.ExaminationNotFound);

            ConditionGuard.Ensure<ForbiddenException>(
                examination!.DoctorId == doctor!.Id,
                ErrorConstants.ImagingRequestMessage.CannotViewRequests);

            var requests = await _imagingRequestRepository.GetByExaminationIdAsync(examinationId, cancellationToken);
            return requests
                .OrderBy(request => request.CreatedAt)
                .ThenBy(request => request.Id)
                .Select(request => ToResponse(request, examination.PatientId))
                .ToList();
        }

        public async Task<ImagingRequestResponse> GetByIdAsync(
            string userId,
            long id,
            CancellationToken cancellationToken = default)
        {
            var doctor = await _staffRepository.GetByUserIdAsync(userId);
            ConditionGuard.Ensure<NotFoundException>(doctor != null, ErrorConstants.MedicalRecordMessage.DoctorNotFound);

            var imagingRequest = await _imagingRequestRepository.GetByIdAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(imagingRequest != null, ErrorConstants.ImagingRequestMessage.RequestNotFound);
            var found = imagingRequest!;

            ConditionGuard.Ensure<ForbiddenException>(
                found.RequestedByDoctorId == doctor!.Id,
                ErrorConstants.ImagingRequestMessage.CannotViewRequest);
            var examination = found.Examination;
            if (examination == null)
            {
                throw new NotFoundException(ErrorConstants.MedicalRecordMessage.ExaminationNotFound);
            }

            return ToResponse(found, examination.PatientId);
        }

        public async Task<ImagingRequestResponse> CancelAsync(
            string userId,
            long id,
            CancelImagingRequest request,
            CancellationToken cancellationToken = default)
        {
            var doctor = await _staffRepository.GetByUserIdAsync(userId);
            ConditionGuard.Ensure<NotFoundException>(doctor != null, ErrorConstants.MedicalRecordMessage.DoctorNotFound);

            var imagingRequest = await _imagingRequestRepository.GetTrackedByIdAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(imagingRequest != null, ErrorConstants.ImagingRequestMessage.RequestNotFound);
            var found = imagingRequest!;

            ConditionGuard.Ensure<ForbiddenException>(
                found.RequestedByDoctorId == doctor!.Id,
                ErrorConstants.ImagingRequestMessage.CannotCancelRequest);
            var wasAwaitingPayment = found.RequestStatus == ImagingRequestConstants.AwaitingPayment;
            ConditionGuard.Ensure(
                found.RequestStatus == ImagingRequestConstants.Pending || wasAwaitingPayment,
                string.Format(ErrorConstants.ImagingRequestMessage.RequestNotPending, found.RequestStatus));

            var cancelReason = RequireValue(request.CancelReason, ErrorConstants.ImagingRequestMessage.CancelReasonRequired);
            ConditionGuard.Ensure(
                cancelReason.Length <= ImagingRequestConstants.CancelReasonMaxLength,
                ErrorConstants.ImagingRequestMessage.CancelReasonInvalid);

            var examination = found.Examination;
            if (examination == null)
            {
                throw new NotFoundException(ErrorConstants.MedicalRecordMessage.ExaminationNotFound);
            }

            // Not paid yet: its charge leaves the visit invoice (refused once money was taken for it: refund flow)
            if (wasAwaitingPayment && _cashier != null)
            {
                await _cashier.RemoveImagingChargeAsync(found.Id, cancellationToken);
            }

            found.RequestStatus = ImagingRequestConstants.Cancelled;
            found.CancelReason = cancelReason;
            found.UpdatedAt = ClinicClock.UtcNow;

            await _imagingRequestRepository.SaveChangesAsync(cancellationToken);

            // The technicians never saw an order that was not paid, and the patient never queued for it
            if (wasAwaitingPayment)
            {
                return ToResponse(found, examination.PatientId);
            }

            // The technicians stop preparing for it
            var cancelledFor = (await _imagingRequestRepository.GetExaminationAsync(found.ExaminationId, cancellationToken))?.Patient?.FullName ?? string.Empty;
            await NotifyAsync(n => n.NotifyRolesAsync(new[] { RoleConstants.DentalImagingTechnicianRole },
                new NotificationContent(NotificationConstants.Text.ImagingCancelledTitle, string.Format(NotificationConstants.Text.ImagingCancelledMessage, found.ImagingType, cancelledFor, cancelReason),
                    NotificationConstants.Reference.ImagingRequest, found.Id.ToString()), cancellationToken: cancellationToken));

            // Nothing to take any more: the patient leaves the imaging queue, unless another order of the visit is still waiting
            if (_queueService != null && !await HasOtherOpenRequestAsync(found, cancellationToken))
            {
                await _queueService.UpdateStatusAsync(examination.AppointmentId, QueueConstants.ImagingType, QueueConstants.Cancelled, cancellationToken);
            }

            return ToResponse(found, examination.PatientId);
        }

        public async Task<List<ImagingRequestQueueResponse>> GetQueueAsync(CancellationToken cancellationToken = default)
        {
            var requests = await _imagingRequestRepository.GetQueueAsync(cancellationToken);
            return requests
                .Where(request => ImagingRequestConstants.QueueStatuses.Contains(request.RequestStatus))
                .OrderBy(request => request.CreatedAt)
                .ThenBy(request => request.Id)
                .Select(ToQueueResponse)
                .ToList();
        }

        public async Task<ImagingRequestResponse> CompleteAsync(
            long id,
            string? technicianUserId = null,
            string? notes = null,
            CancellationToken cancellationToken = default)
        {
            var request = await _imagingRequestRepository.GetTrackedByIdAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(request != null, ErrorConstants.ImagingRequestMessage.RequestNotFound);
            ConditionGuard.Ensure(
                ImagingRequestConstants.QueueStatuses.Contains(request!.RequestStatus),
                string.Format(ErrorConstants.ImagingRequestMessage.RequestNotOpen, request.RequestStatus));

            // The technician sends the request to the doctor: only once received and with every picture the doctor asked for
            if (technicianUserId != null)
            {
                ConditionGuard.Ensure(request.ReceivedAt != null, string.Format(ErrorConstants.ImagingCaptureMessage.RequestNotReceived, request.Id));
                var kept = (await _imagingRequestRepository.GetTrackedWithResultsAsync(request.Id, cancellationToken))?.Results
                    .Count(r => r.ReviewStatus != MedicalRecordConstants.RejectedImageStatus) ?? 0;
                ConditionGuard.Ensure(
                    kept >= request.RequiredImageCount,
                    string.Format(ErrorConstants.ImagingCaptureMessage.NotEnoughImages, request.Id, request.RequiredImageCount, kept));
            }

            var examination = await CompleteAndReturnPatientAsync(request, cancellationToken);

            return ToResponse(request, examination?.PatientId ?? 0);
        }

        public async Task<List<ImagingRequestQueueResponse>> ReceiveAsync(
            string technicianUserId,
            ReceiveImagingRequests request,
            CancellationToken cancellationToken = default)
        {
            var ids = (request.RequestIds ?? new List<long>()).Distinct().ToList();
            ConditionGuard.Ensure(ids.Count > 0, ErrorConstants.ImagingCaptureMessage.ReceiveRequestsRequired);

            var technician = await _staffRepository.GetByUserIdAsync(technicianUserId);
            ConditionGuard.Ensure<NotFoundException>(technician != null, ErrorConstants.ImagingCaptureMessage.TechnicianNotFound);

            var requests = await _imagingRequestRepository.GetTrackedByIdsAsync(ids, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(requests.Count == ids.Count, ErrorConstants.ImagingRequestMessage.RequestNotFound);
            // One identity check covers one patient
            ConditionGuard.Ensure(
                requests.Select(r => r.Examination?.PatientId).Distinct().Count() == 1,
                ErrorConstants.ImagingCaptureMessage.ReceiveOtherPatient);
            foreach (var item in requests)
            {
                ConditionGuard.Ensure(
                    // InProgress without a receiver: started before requests were received
                    ImagingRequestConstants.QueueStatuses.Contains(item.RequestStatus) && item.ReceivedAt == null,
                    string.Format(ErrorConstants.ImagingCaptureMessage.ReceiveNotPending, item.Id, item.RequestStatus));
            }

            var now = ClinicClock.UtcNow;
            foreach (var item in requests)
            {
                item.RequestStatus = ImagingRequestConstants.InProgress;
                item.ReceivedByTechnicianId = technician!.Id;
                item.ReceivedAt = now;
                item.UpdatedAt = now;
            }

            await _imagingRequestRepository.SaveChangesAsync(cancellationToken);

            var queue = await GetQueueAsync(cancellationToken);
            return queue.Where(q => ids.Contains(q.Id)).ToList();
        }

        public async Task<bool> ProcessSimulatorWebhookAsync(
            ImagingSimulatorWebhookPayload payload,
            CancellationToken cancellationToken = default)
        {
            if (!string.Equals(payload.State, "Completed", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(payload.EventType, "capture.completed", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var orderRef = payload.OrderReference?.Trim() ?? string.Empty;
            if (orderRef.StartsWith("IR-", StringComparison.OrdinalIgnoreCase))
            {
                orderRef = orderRef.Substring(3);
            }

            if (!long.TryParse(orderRef, out var requestId))
            {
                return false;
            }

            var request = await _imagingRequestRepository.GetTrackedByIdAsync(requestId, cancellationToken);
            if (request == null)
            {
                return false;
            }

            // The simulator may send the same event again, and a cancelled order must stay cancelled: answer "done" and change nothing
            if (!ImagingRequestConstants.QueueStatuses.Contains(request.RequestStatus))
            {
                return true;
            }

            await CompleteAndReturnPatientAsync(request, cancellationToken);

            return true;
        }


        // In-app notifications are optional so unit tests can build the service without them
        private Task NotifyAsync(Func<INotificationService, Task> send) => _notifications == null ? Task.CompletedTask : send(_notifications);

        // Marks the request done and, when the patient is waiting for the doctor, puts the patient back at the front of the examination queue
        private async Task<Examination?> CompleteAndReturnPatientAsync(ImagingRequest request, CancellationToken cancellationToken)
        {
            var now = ClinicClock.UtcNow;
            request.RequestStatus = ImagingRequestConstants.Completed;
            request.UpdatedAt = now;
            await _imagingRequestRepository.SaveChangesAsync(cancellationToken);

            var examination = await _imagingRequestRepository.GetExaminationAsync(request.ExaminationId, cancellationToken);
            // The doctor who ordered it can read the film
            await NotifyAsync(n => n.NotifyStaffAsync(request.RequestedByDoctorId,
                new NotificationContent(NotificationConstants.Text.ImagingCompletedTitle,
                    string.Format(NotificationConstants.Text.ImagingCompletedMessage, request.ImagingType, examination?.Patient?.FullName ?? string.Empty),
                    NotificationConstants.Reference.Examination, request.ExaminationId.ToString()), cancellationToken));
            var appointment = examination?.Appointment;
            if (appointment == null)
            {
                return examination;
            }

            // A patient already taken back by the doctor, or already finished, is left as is
            var isWaiting = appointment.Status == AppointmentConstants.CheckedInStatus;
            if (isWaiting)
            {
                appointment.Priority = PriorityConstants.Urgent;
                appointment.UpdatedAt = now;
                if (_appointmentRepository != null)
                {
                    await _appointmentRepository.UpdateAsync(appointment);
                }
            }

            if (_queueService != null)
            {
                if (!await HasOtherOpenRequestAsync(request, cancellationToken))
                {
                    // Each order put its own entry in the imaging queue: close them all, or the patient stays "at imaging".
                    // A closed entry is no longer active, so every call takes the next one until none is left.
                    while (await _queueService.UpdateStatusAsync(appointment.Id, QueueConstants.ImagingType, QueueConstants.Completed, cancellationToken) != null)
                    {
                    }
                }

                if (isWaiting)
                {
                    await _queueService.UpdateStatusAsync(appointment.Id, QueueConstants.ExaminationType, QueueConstants.Waiting, cancellationToken);
                    await _queueService.UpdatePriorityAsync(appointment.Id, QueueConstants.ExaminationType, PriorityConstants.Urgent, cancellationToken);
                }
            }

            return examination;
        }

        // Another order of the same examination still waiting for the technician or being taken
        private async Task<bool> HasOtherOpenRequestAsync(ImagingRequest request, CancellationToken cancellationToken)
        {
            var requests = await _imagingRequestRepository.GetByExaminationIdAsync(request.ExaminationId, cancellationToken);
            return requests.Any(x => x.Id != request.Id && ImagingRequestConstants.QueueStatuses.Contains(x.RequestStatus));
        }

        private static string RequireValue(string? value, string missingMessage)
        {
            var trimmed = value?.Trim() ?? string.Empty;
            ConditionGuard.Ensure(trimmed.Length > 0, missingMessage);
            return trimmed;
        }

        private static ImagingRequestResponse ToResponse(ImagingRequest request, int patientId)
        {
            return new ImagingRequestResponse
            {
                Id = request.Id,
                ExaminationId = request.ExaminationId,
                PatientId = patientId,
                ImagingType = request.ImagingType,
                TargetArea = request.TargetArea ?? string.Empty,
                ClinicalIndication = request.ClinicalIndication ?? string.Empty,
                RequestStatus = request.RequestStatus,
                CancelReason = request.CancelReason,
                RequiredImageCount = request.RequiredImageCount,
                CreatedAt = request.CreatedAt
            };
        }

        public async Task<List<ImagingServiceResponse>> GetImagingServicesAsync(CancellationToken cancellationToken = default)
        {
            var services = await _imagingRequestRepository.GetImagingServicesAsync(cancellationToken);
            return services
                .Select(service => new ImagingServiceResponse
                {
                    ServiceId = service.Id,
                    ServiceCode = service.ServiceCode,
                    ServiceName = service.ServiceName,
                    ReferencePrice = service.ReferencePrice,
                    Modality = service.ImagingModality ?? string.Empty,
                    AreaMode = service.ImagingAreaMode ?? ImagingServiceConstants.AreaFixed,
                    DefaultArea = service.ImagingDefaultArea,
                    AreaOptions = ImagingServiceConstants.SplitOptions(service.ImagingAreaOptions)
                })
                .ToList();
        }

        private static ImagingRequestQueueResponse ToQueueResponse(ImagingRequest request)
        {
            return new ImagingRequestQueueResponse
            {
                Id = request.Id,
                PatientId = request.Examination?.PatientId ?? 0,
                PatientName = request.Examination?.Patient?.FullName?.Trim() ?? string.Empty,
                PatientCode = request.Examination?.Patient?.PatientCode ?? string.Empty,
                DateOfBirth = request.Examination?.Patient?.DateOfBirth,
                Gender = request.Examination?.Patient?.Gender,
                ServiceCode = request.Service?.ServiceCode,
                DoctorName = request.RequestedByDoctor?.FullName?.Trim() ?? string.Empty,
                ImagingType = request.ImagingType,
                Modality = ImagingCaptureConstants.ModalityOf(request.Service?.ImagingModality, request.ImagingType),
                TargetArea = request.TargetArea ?? string.Empty,
                ClinicalIndication = request.ClinicalIndication ?? string.Empty,
                RequestStatus = request.RequestStatus,
                CreatedAt = request.CreatedAt,
                RequiredImageCount = request.RequiredImageCount,
                ReceivedByName = request.ReceivedByTechnician?.FullName?.Trim(),
                ReceivedAt = request.ReceivedAt,
                Images = request.Results
                    .Where(r => r.ReviewStatus != MedicalRecordConstants.RejectedImageStatus)
                    .OrderBy(r => r.Id)
                    .Select(r => new ImagingStoredImageResponse
                    {
                        ResultId = r.Id,
                        FileName = r.FileName,
                        FileUrl = $"/api/imaging-results/{r.Id}/file",
                        Source = r.Source,
                        CreatedAt = r.CreatedAt
                    })
                    .ToList()
            };
        }
    }
}
