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

        // cashier puts the price of an order on the visit invoice (paid after the visit)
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
                RequestStatus = ImagingRequestConstants.Pending,
                CreatedAt = now
            };

            return await DispatchAsync(imagingRequest, examination, canonicalType, targetArea, service.ReferencePrice, userId, cancellationToken);
        }

        public async Task<ImagingRequestResponse> CreateRetakeAsync(
            string userId,
            long originalRequestId,
            string reason,
            CancellationToken cancellationToken = default)
        {
            var doctor = await _staffRepository.GetByUserIdAsync(userId);
            ConditionGuard.Ensure<NotFoundException>(doctor != null, ErrorConstants.MedicalRecordMessage.DoctorNotFound);

            var original = await _imagingRequestRepository.GetByIdAsync(originalRequestId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(original != null, ErrorConstants.ImagingRequestMessage.RequestNotFound);

            var examination = await _imagingRequestRepository.GetExaminationAsync(original!.ExaminationId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(examination != null, ErrorConstants.MedicalRecordMessage.ExaminationNotFound);
            ConditionGuard.Ensure<ForbiddenException>(examination!.DoctorId == doctor!.Id, ErrorConstants.ImagingRequestMessage.NotExaminingDoctor);
            ConditionGuard.Ensure(
                examination.ExaminationStatus == ImagingRequestConstants.InProgressExaminationStatus,
                string.Format(ErrorConstants.ImagingRequestMessage.ExaminationNotInProgress, examination.ExaminationStatus));

            var retake = new ImagingRequest
            {
                ExaminationId = examination.Id,
                RequestedByDoctorId = doctor.Id,
                ImagingType = original.ImagingType,
                ServiceId = original.ServiceId,
                TargetArea = original.TargetArea,
                ClinicalIndication = original.ClinicalIndication,
                RequiredImageCount = original.RequiredImageCount,
                RequestStatus = ImagingRequestConstants.Pending,
                RetakeOfRequestId = original.Id,
                Notes = string.Format(ImagingRequestConstants.RetakeNotePrefix, original.Id, reason),
                CreatedAt = ClinicClock.UtcNow
            };

            // Same order taken again: no new charge
            return await DispatchAsync(retake, examination, original.ImagingType, original.TargetArea ?? string.Empty, 0, userId, cancellationToken);
        }

        // Saves the order, charges it, tells the technicians and moves the patient to the imaging queue. The appointment
        // stays IN_SERVICE: the patient is still in the visit. Only the queues show where the patient is.
        private async Task<ImagingRequestResponse> DispatchAsync(
            ImagingRequest imagingRequest,
            Examination examination,
            string imagingType,
            string targetArea,
            decimal price,
            string userId,
            CancellationToken cancellationToken)
        {
            await _imagingRequestRepository.AddAsync(imagingRequest, cancellationToken);

            // Every film the doctor orders is charged: its price goes on the visit invoice (one invoice per visit), paid after
            // the visit. A retake is not a new order and is free.
            if (_cashier != null && price > 0)
            {
                await _cashier.AddImagingChargeAsync(imagingRequest.Id, userId, cancellationToken);
            }

            // BR-IMG-02: every active technician is told there is a film to take
            await NotifyAsync(n => n.NotifyRolesAsync(new[] { RoleConstants.DentalImagingTechnicianRole },
                new NotificationContent(NotificationConstants.Text.NewImagingRequestTitle,
                    string.Format(NotificationConstants.Text.NewImagingRequestMessage, imagingType),
                    NotificationConstants.Reference.ImagingRequest, imagingRequest.Id.ToString()), cancellationToken: cancellationToken));

            if (_queueService != null && examination.Appointment != null)
            {
                // The examination is PAUSED (hidden from the doctor's queue) while the patient is at imaging, so the doctor is
                // free for other patients. It is WAITING again once the imaging entry is COMPLETED.
                await _queueService.UpdateStatusAsync(examination.AppointmentId, QueueConstants.ExaminationType, QueueConstants.Paused, cancellationToken);

                var isRetake = imagingRequest.RetakeOfRequestId != null;
                await _queueService.EnqueueAsync(
                    examination.AppointmentId,
                    QueueConstants.ImagingType,
                    null,
                    null,
                    // A retake goes before the other patients (Ưu tiên); a first order waits in line by its number.
                    // The receptionist may still raise or lower it (QueueService.ChangePriorityAsync)
                    isRetake ? PriorityConstants.High : PriorityConstants.Normal,
                    isRetake ? $"Imaging retake: {imagingType} - {targetArea}" : $"Imaging: {imagingType} - {targetArea}",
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
            ConditionGuard.Ensure(
                found.RequestStatus == ImagingRequestConstants.Pending,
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

            // Not paid yet: its charge leaves the visit invoice. Already paid: the line stays and the desk refunds it.
            if (_cashier != null)
            {
                await _cashier.RemoveImagingChargeAsync(found.Id, cancellationToken);
            }

            found.RequestStatus = ImagingRequestConstants.Cancelled;
            found.CancelReason = cancelReason;
            found.UpdatedAt = ClinicClock.UtcNow;

            await _imagingRequestRepository.SaveChangesAsync(cancellationToken);

            // The technicians stop preparing for it
            await NotifyAsync(n => n.NotifyRolesAsync(new[] { RoleConstants.DentalImagingTechnicianRole },
                new NotificationContent(NotificationConstants.Text.ImagingCancelledTitle, string.Format(NotificationConstants.Text.ImagingCancelledMessage, found.ImagingType, cancelReason),
                    NotificationConstants.Reference.ImagingRequest, found.Id.ToString()), cancellationToken: cancellationToken));

            // Nothing to take any more: the patient leaves the imaging queue, unless another order of the visit is still waiting,
            // and waits for the doctor again
            if (_queueService != null && !await HasOtherOpenRequestAsync(found, cancellationToken))
            {
                // Each order put its own entry in the imaging queue: close them all
                while (await _queueService.UpdateStatusAsync(examination.AppointmentId, QueueConstants.ImagingType, QueueConstants.Cancelled, cancellationToken) != null)
                {
                }
                await ResumeExaminationAsync(examination.AppointmentId, cancellationToken);
            }

            return ToResponse(found, examination.PatientId);
        }

        public async Task<List<ImagingRequestQueueResponse>> GetQueueAsync(CancellationToken cancellationToken = default)
        {
            var requests = await _imagingRequestRepository.GetQueueAsync(cancellationToken);
            // The imaging queue entries tell where each patient is (waiting, called, received) and how often they were not there
            var entries = _queueService == null
                ? new List<QueueEntryResponse>()
                : await _queueService.GetQueueEntriesAsync(QueueConstants.ImagingType, null, true, cancellationToken) ?? new List<QueueEntryResponse>();
            var byVisit = entries
                .GroupBy(x => x.AppointmentId)
                .ToDictionary(g => g.Key, g => g.ToList());

            return requests
                .Where(request => ImagingRequestConstants.QueueStatuses.Contains(request.RequestStatus))
                .Select(request => ToQueueResponse(request, byVisit.GetValueOrDefault(request.Examination?.AppointmentId ?? 0)))
                // Like every queue: the higher priority first (a retake is Ưu tiên), then a patient called and not there
                // after the others, then the queue number
                .OrderByDescending(row => row.Priority)
                .ThenBy(row => row.SkipCount)
                .ThenByDescending(row => row.IsRetake)
                .ThenBy(row => row.QueueNumber ?? int.MaxValue)
                .ThenBy(row => row.CreatedAt)
                .ThenBy(row => row.Id)
                .ToList();
        }

        public async Task<List<ImagingRequestQueueResponse>> CallPatientAsync(long requestId, string? technicianUserId = null, bool force = false,
            CancellationToken cancellationToken = default)
        {
            // Others waiting ahead: refused until the technician confirms (force), then recorded as a call out of order
            var (ahead, number) = await NumbersAheadAsync(requestId, cancellationToken);
            if (!force && ahead.Count > 0)
            {
                throw new ConflictException(
                    string.Format(ErrorConstants.QueueMessage.CalledOutOfOrder, string.Join(", ", ahead), number),
                    QueueConstants.CallOutOfOrderCode);
            }

            return await ActOnPatientAsync(requestId, async (appointmentId, ct) =>
            {
                var called = await _queueService!.CallAppointmentAsync(appointmentId, QueueConstants.ImagingType, technicianUserId, ct);
                await _queueService.MarkCalledAheadAsync(called, ahead, ct);
                return called;
            }, cancellationToken);
        }

        // The numbers still waiting ahead of this patient in the imaging queue (the order of GetQueueAsync, as the technician sees it)
        private async Task<(List<int> Ahead, int? Number)> NumbersAheadAsync(long requestId, CancellationToken cancellationToken)
        {
            if (_queueService == null)
            {
                return (new List<int>(), null);
            }

            var queue = await GetQueueAsync(cancellationToken);
            var target = queue.FirstOrDefault(row => row.Id == requestId);
            if (target?.QueueNumber == null)
            {
                return (new List<int>(), null);
            }

            var ahead = queue
                .TakeWhile(row => row.AppointmentId != target.AppointmentId)
                .Where(row => row.QueueNumber.HasValue && row.QueueStatus != null && QueueConstants.CallableStatuses.Contains(row.QueueStatus))
                .Select(row => row.QueueNumber!.Value)
                .Distinct()
                .ToList();
            return (ahead, target.QueueNumber);
        }

        public Task<List<ImagingRequestQueueResponse>> MarkPresentAsync(long requestId, CancellationToken cancellationToken = default) =>
            ActOnPatientAsync(requestId, (appointmentId, ct) => _queueService!.AttendAppointmentAsync(appointmentId, QueueConstants.ImagingType, ct), cancellationToken);

        public Task<List<ImagingRequestQueueResponse>> MarkAbsentAsync(long requestId, CancellationToken cancellationToken = default) =>
            ActOnPatientAsync(requestId, (appointmentId, ct) => _queueService!.SkipAppointmentAsync(appointmentId, QueueConstants.ImagingType, ct), cancellationToken);

        // The imaging queue is per patient: the action covers every open order of the visit of this request
        private async Task<List<ImagingRequestQueueResponse>> ActOnPatientAsync(
            long requestId,
            Func<long, CancellationToken, Task<List<QueueEntry>>> action,
            CancellationToken cancellationToken)
        {
            var request = await _imagingRequestRepository.GetByIdAsync(requestId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(request?.Examination != null, ErrorConstants.ImagingRequestMessage.RequestNotFound);
            ConditionGuard.Ensure(
                ImagingRequestConstants.QueueStatuses.Contains(request!.RequestStatus),
                string.Format(ErrorConstants.ImagingCaptureMessage.RequestNotOpen, request.RequestStatus));
            ConditionGuard.Ensure(_queueService != null, ErrorConstants.QueueMessage.NotInImagingQueue);

            var appointmentId = request.Examination!.AppointmentId;
            await action(appointmentId, cancellationToken);

            var queue = await GetQueueAsync(cancellationToken);
            return queue.Where(q => q.AppointmentId == appointmentId).ToList();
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

            // "Bắt đầu": only a patient called and marked present ("Có mặt") is taken in
            var visits = requests.Select(r => r.Examination?.AppointmentId).OfType<long>().Distinct().ToList();
            if (_queueService != null)
            {
                foreach (var appointmentId in visits)
                {
                    ConditionGuard.Ensure(await _queueService.IsInRoomAsync(appointmentId, QueueConstants.ImagingType, cancellationToken),
                        ErrorConstants.QueueMessage.AttendBeforeStart);
                }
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

            // The patient is being imaged now (IN_PROGRESS)
            if (_queueService != null)
            {
                foreach (var appointmentId in visits)
                {
                    await _queueService.StartAppointmentAsync(appointmentId, QueueConstants.ImagingType, cancellationToken);
                }
            }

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

        // Marks the request done and, when the patient is waiting for the doctor, puts the patient back in the examination queue.
        // The patient keeps the priority of the appointment: being back from the X-ray does not jump the queue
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
                    string.Format(NotificationConstants.Text.ImagingCompletedMessage, request.ImagingType),
                    NotificationConstants.Reference.Examination, request.ExaminationId.ToString()), cancellationToken));
            var appointment = examination?.Appointment;
            if (appointment == null)
            {
                return examination;
            }

            // The appointment stays IN_SERVICE during imaging; the examination entry is PAUSED until every order is done
            if (_queueService != null && !await HasOtherOpenRequestAsync(request, cancellationToken))
            {
                // Each order put its own entry in the imaging queue: close them all, or the patient stays "at imaging".
                // A closed entry is no longer active, so every call takes the next one until none is left.
                while (await _queueService.UpdateStatusAsync(appointment.Id, QueueConstants.ImagingType, QueueConstants.Completed, cancellationToken) != null)
                {
                }

                await ResumeExaminationAsync(appointment.Id, cancellationToken);
            }

            return examination;
        }

        // Imaging is over: the PAUSED examination is WAITING again in the doctor's queue, in its normal place (no priority
        // boost). A patient already taken back by the doctor, or already finished, is left as is.
        private async Task ResumeExaminationAsync(long appointmentId, CancellationToken cancellationToken)
        {
            var examEntry = await _queueService!.GetActiveEntryAsync(appointmentId, QueueConstants.ExaminationType, cancellationToken);
            if (examEntry?.Status == QueueConstants.Paused)
            {
                await _queueService.UpdateStatusAsync(appointmentId, QueueConstants.ExaminationType, QueueConstants.Waiting, cancellationToken);
            }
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

        // "Retake of IR-12: blurred film" -> "blurred film"
        private static string? RetakeReasonOf(ImagingRequest request)
        {
            if (request.RetakeOfRequestId == null || string.IsNullOrWhiteSpace(request.Notes))
            {
                return null;
            }

            var at = request.Notes.IndexOf(ImagingRequestConstants.RetakeReasonSeparator, StringComparison.Ordinal);
            return at < 0 ? request.Notes.Trim() : request.Notes[(at + ImagingRequestConstants.RetakeReasonSeparator.Length)..].Trim();
        }

        private static ImagingRequestQueueResponse ToQueueResponse(ImagingRequest request, List<QueueEntryResponse>? visitEntries)
        {
            var entries = visitEntries ?? new List<QueueEntryResponse>();
            return new ImagingRequestQueueResponse
            {
                Id = request.Id,
                AppointmentId = request.Examination?.AppointmentId ?? 0,
                RetakeReason = RetakeReasonOf(request),
                // Received (being imaged) is the furthest step, then present, then called; every entry of the visit moves together
                QueueStatus = entries.Any(x => x.Status == QueueConstants.InProgress) ? QueueConstants.InProgress
                    : entries.Any(x => x.Status == QueueConstants.Attended) ? QueueConstants.Attended
                    : entries.Any(x => x.Status == QueueConstants.Called) ? QueueConstants.Called
                    : entries.Any(x => x.Status == QueueConstants.Skipped) ? QueueConstants.Skipped
                    : entries.Count > 0 ? QueueConstants.Waiting
                    : null,
                SkipCount = entries.Count == 0 ? 0 : entries.Max(x => x.SkipCount),
                // Every entry of the visit has the same priority (the receptionist changes them together)
                Priority = entries.Count == 0 ? 0 : entries.Max(x => x.Priority),
                PriorityReason = entries.OrderByDescending(x => x.Priority).Select(x => x.PriorityReason).FirstOrDefault(x => x != null),
                QueueNumber = entries.Count == 0 ? null : entries.Min(x => x.QueueNumber),
                CalledAheadOf = entries.Select(x => x.CalledAheadOf).FirstOrDefault(x => x != null),
                CalledAt = entries.Max(x => x.CalledAt),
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
                IsRetake = request.RetakeOfRequestId != null,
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
