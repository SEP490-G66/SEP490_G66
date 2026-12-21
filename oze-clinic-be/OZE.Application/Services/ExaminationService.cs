using Microsoft.Extensions.Logging;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    public class ExaminationService : IExaminationService
    {
        private readonly IExaminationRepository _examinationRepository;
        private readonly IStaffRepository _staffRepository;
        private readonly IAppointmentService _appointmentService;
        private readonly IAuditLogService _auditLogService;
        private readonly ISmsSender? _smsSender;
        private readonly IEmailSender? _emailSender;
        private readonly ILogger<ExaminationService>? _logger;
        private readonly INotificationService? _notifications;

        // ICD-10 list the final diagnosis is chosen from; optional so unit tests can leave it out
        private readonly ICatalogRepository? _catalog;

        public ExaminationService(
            IExaminationRepository examinationRepository,
            IStaffRepository staffRepository,
            IAppointmentService appointmentService,
            IAuditLogService auditLogService,
            ISmsSender? smsSender = null,
            IEmailSender? emailSender = null,
            ILogger<ExaminationService>? logger = null,
            INotificationService? notifications = null,
            ICatalogRepository? catalog = null)
        {
            _catalog = catalog;
            _examinationRepository = examinationRepository;
            _staffRepository = staffRepository;
            _appointmentService = appointmentService;
            _auditLogService = auditLogService;
            _smsSender = smsSender;
            _emailSender = emailSender;
            _logger = logger;
            _notifications = notifications;
        }

        public async Task<ExaminationWorkResponse> GetAsync(string userId, long examinationId, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            return ToWorkResponse(examination);
        }

        public async Task<List<AddendumResponse>> GetAddendaAsync(string userId, long examinationId, CancellationToken cancellationToken = default)
        {
            await LoadAsync(userId, examinationId, cancellationToken);
            return await BuildAddendaAsync(examinationId, cancellationToken);
        }

        // BR-EXM-04: once locked, the record is changed only by adding an addendum; the original stays as it was
        public async Task<List<AddendumResponse>> AddAddendumAsync(string userId, long examinationId, CreateAddendumRequest request, CancellationToken cancellationToken = default)
        {
            var (doctor, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            ConditionGuard.Ensure(examination.ExaminationStatus == ExaminationConstants.Locked, ErrorConstants.ExaminationMessage.AddendumOnlyLocked);

            var type = ExaminationConstants.AddendumTypes.FirstOrDefault(t => string.Equals(t, request.AddendumType?.Trim(), StringComparison.OrdinalIgnoreCase));
            ConditionGuard.Ensure(type != null, ErrorConstants.ExaminationMessage.AddendumTypeInvalid);

            var content = Clean(request.Content);
            ConditionGuard.Ensure(content != null, ErrorConstants.ExaminationMessage.AddendumContentRequired);
            ConditionGuard.Ensure(content!.Length <= ExaminationConstants.AddendumContentMaxLength, ErrorConstants.ExaminationMessage.AddendumContentTooLong);

            var original = Clean(request.OriginalContent);
            ConditionGuard.ThrowIf(type == ExaminationConstants.AddendumCorrection && original == null, ErrorConstants.ExaminationMessage.AddendumOriginalRequired);
            ConditionGuard.ThrowIf(original != null && original.Length > ExaminationConstants.AddendumContentMaxLength, ErrorConstants.ExaminationMessage.AddendumOriginalTooLong);

            var addendum = new ClinicalRecordAddendum
            {
                ExaminationId = examination.Id,
                AddendumType = type!,
                Content = content,
                OriginalContent = original,
                CreatedByDoctorId = doctor.Id,
                CreatedAt = ClinicClock.UtcNow
            };
            await _examinationRepository.AddAddendumAsync(addendum, cancellationToken);
            await _examinationRepository.SaveChangesAsync(cancellationToken);

            await _auditLogService.LogAsync(AuditConstants.ExaminationAddendumAdded, AuditConstants.ExaminationEntity, examination.Id.ToString(),
                newValues: new { AddendumId = addendum.Id, addendum.AddendumType, addendum.Content, addendum.OriginalContent });

            return await BuildAddendaAsync(examination.Id, cancellationToken);
        }

        private async Task<List<AddendumResponse>> BuildAddendaAsync(long examinationId, CancellationToken cancellationToken)
        {
            var addenda = await _examinationRepository.GetAddendaAsync(examinationId, cancellationToken);
            return addenda.Select(x => new AddendumResponse
            {
                Id = x.Id,
                AddendumType = x.AddendumType,
                Content = x.Content,
                OriginalContent = x.OriginalContent,
                CreatedByDoctorId = x.CreatedByDoctorId,
                CreatedByDoctorName = x.CreatedByDoctor?.FullName ?? string.Empty,
                CreatedAt = x.CreatedAt
            }).ToList();
        }

        public async Task<ExaminationWorkResponse> UpdateContentAsync(string userId, long examinationId, UpdateExaminationContentRequest request, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);

            var complaint = Clean(request.ChiefComplaint);
            var notes = Clean(request.ClinicalNotes);
            ConditionGuard.Ensure(complaint == null || complaint.Length <= ExaminationConstants.ChiefComplaintMaxLength,
                ErrorConstants.ExaminationMessage.ChiefComplaintTooLong);
            ConditionGuard.Ensure(notes == null || notes.Length <= ExaminationConstants.ClinicalNotesMaxLength,
                ErrorConstants.ExaminationMessage.ClinicalNotesTooLong);

            examination.ChiefComplaint = complaint;
            examination.ClinicalNotes = notes;
            if (request.Symptoms != null)
            {
                examination.Symptoms = SerializeSymptoms(request.Symptoms);
            }
            examination.UpdatedAt = ClinicClock.UtcNow;

            await _examinationRepository.SaveChangesAsync(cancellationToken);
            return ToWorkResponse(examination);
        }

        public async Task<List<ExaminationServiceResponse>> AddServiceAsync(string userId, long examinationId, SaveExaminationServiceRequest request, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);

            var (service, variant) = await ResolveServiceAsync(request, cancellationToken);
            var items = examination.Appointment.ServiceItems;
            EnsureServiceFits(items, service, variant, null);

            var slotMinutes = await GetSlotMinutesAsync();
            items.Add(new AppointmentServiceItem
            {
                AppointmentId = examination.AppointmentId,
                ServiceId = service.Id,
                VariantId = variant?.Id,
                Service = service,
                Variant = variant,
                // Copied now, so a later change of the catalog does not alter this appointment
                DurationMinutes = (variant?.EstimatedMinutes ?? service.EstimatedMinutes) ?? slotMinutes,
                PriceAtBooking = variant?.ReferencePrice ?? service.ReferencePrice,
                CreatedAt = ClinicClock.UtcNow
            });

            await _examinationRepository.SaveChangesAsync(cancellationToken);
            return ToServiceResponses(examination, items);
        }

        public async Task<List<ExaminationServiceResponse>> UpdateServiceAsync(string userId, long examinationId, long serviceItemId, SaveExaminationServiceRequest request, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);

            var items = examination.Appointment.ServiceItems;
            var item = items.FirstOrDefault(x => x.Id == serviceItemId);
            ConditionGuard.Ensure<NotFoundException>(item != null, ErrorConstants.ExaminationMessage.ServiceItemNotFound);

            var (service, variant) = await ResolveServiceAsync(request, cancellationToken);
            // Choosing what the line already is changes nothing
            if (item!.ServiceId == service.Id && item.VariantId == variant?.Id)
            {
                return ToServiceResponses(examination, items);
            }
            EnsureServiceFits(items, service, variant, item);

            var slotMinutes = await GetSlotMinutesAsync();
            item.ServiceId = service.Id;
            item.VariantId = variant?.Id;
            item.Service = service;
            item.Variant = variant;
            // The price and the time of the new choice are copied now. The line keeps its place and its "added by the doctor" mark.
            item.DurationMinutes = (variant?.EstimatedMinutes ?? service.EstimatedMinutes) ?? slotMinutes;
            item.PriceAtBooking = variant?.ReferencePrice ?? service.ReferencePrice;

            await _examinationRepository.SaveChangesAsync(cancellationToken);
            return ToServiceResponses(examination, items);
        }

        public async Task<List<ExaminationServiceResponse>> RemoveServiceAsync(string userId, long examinationId, long serviceItemId, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);

            var items = examination.Appointment.ServiceItems;
            var item = items.FirstOrDefault(x => x.Id == serviceItemId);
            ConditionGuard.Ensure<NotFoundException>(item != null, ErrorConstants.ExaminationMessage.ServiceItemNotFound);
            ConditionGuard.Ensure(items.Count > 1, ErrorConstants.ExaminationMessage.CannotRemoveLastService);

            _examinationRepository.RemoveServiceItem(item!);
            await _examinationRepository.SaveChangesAsync(cancellationToken);
            return ToServiceResponses(examination, items.Where(x => x.Id != item!.Id));
        }

        public async Task<PrescriptionResponse> GetPrescriptionAsync(string userId, long examinationId, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            return ToPrescriptionResponse(examination);
        }

        public async Task<PrescriptionResponse> SavePrescriptionNotesAsync(string userId, long examinationId, SavePrescriptionNotesRequest request, CancellationToken cancellationToken = default)
        {
            var (doctor, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);

            var notes = Clean(request.Notes);
            ConditionGuard.Ensure(notes == null || notes.Length <= PrescriptionConstants.NotesMaxLength, ErrorConstants.ExaminationMessage.PrescriptionNotesTooLong);
            var prescription = GetOrCreatePrescription(examination, doctor);
            EnsureDraft(prescription);

            prescription.Notes = notes;
            prescription.UpdatedAt = ClinicClock.UtcNow;
            await _examinationRepository.SaveChangesAsync(cancellationToken);
            return ToPrescriptionResponse(examination);
        }

        public async Task<PrescriptionResponse> AddPrescriptionItemAsync(string userId, long examinationId, SavePrescriptionItemRequest request, CancellationToken cancellationToken = default)
        {
            var (doctor, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);
            var item = ValidateMedication(request);
            var prescription = GetOrCreatePrescription(examination, doctor);
            EnsureDraft(prescription);

            item.SortOrder = prescription.Items.Count == 0 ? 1 : prescription.Items.Max(x => x.SortOrder) + 1;
            prescription.Items.Add(item);
            prescription.UpdatedAt = ClinicClock.UtcNow;

            await _examinationRepository.SaveChangesAsync(cancellationToken);
            return ToPrescriptionResponse(examination);
        }

        public async Task<PrescriptionResponse> UpdatePrescriptionItemAsync(string userId, long examinationId, long itemId, SavePrescriptionItemRequest request, CancellationToken cancellationToken = default)
        {
            var (doctor, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);
            var prescription = GetOrCreatePrescription(examination, doctor);
            EnsureDraft(prescription);

            var existing = prescription.Items.FirstOrDefault(x => x.Id == itemId);
            ConditionGuard.Ensure<NotFoundException>(existing != null, ErrorConstants.ExaminationMessage.PrescriptionItemNotFound);
            var changed = ValidateMedication(request);

            existing!.MedicationName = changed.MedicationName;
            existing.Dosage = changed.Dosage;
            existing.Frequency = changed.Frequency;
            existing.Duration = changed.Duration;
            existing.Quantity = changed.Quantity;
            existing.Instructions = changed.Instructions;
            prescription.UpdatedAt = ClinicClock.UtcNow;

            await _examinationRepository.SaveChangesAsync(cancellationToken);
            return ToPrescriptionResponse(examination);
        }

        public async Task<PrescriptionResponse> DeletePrescriptionItemAsync(string userId, long examinationId, long itemId, CancellationToken cancellationToken = default)
        {
            var (doctor, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);
            var prescription = GetOrCreatePrescription(examination, doctor);
            EnsureDraft(prescription);

            var existing = prescription.Items.FirstOrDefault(x => x.Id == itemId);
            ConditionGuard.Ensure<NotFoundException>(existing != null, ErrorConstants.ExaminationMessage.PrescriptionItemNotFound);

            _examinationRepository.RemovePrescriptionItem(existing!);
            prescription.Items.Remove(existing!);
            prescription.UpdatedAt = ClinicClock.UtcNow;

            await _examinationRepository.SaveChangesAsync(cancellationToken);
            return ToPrescriptionResponse(examination);
        }

        public async Task<PrescriptionResponse> DeletePrescriptionAsync(string userId, long examinationId, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);

            // Nothing to clear is not an error, the examination simply has no prescription
            var prescription = examination.Prescriptions.OrderBy(x => x.Id).FirstOrDefault();
            if (prescription != null)
            {
                EnsureDraft(prescription);
                _examinationRepository.RemovePrescription(prescription);
                examination.Prescriptions.Remove(prescription);
                await _examinationRepository.SaveChangesAsync(cancellationToken);
            }
            return ToPrescriptionResponse(examination);
        }

        public async Task<PrescriptionResponse> FinalizePrescriptionAsync(string userId, long examinationId, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);

            var prescription = examination.Prescriptions.OrderBy(x => x.Id).FirstOrDefault();
            ConditionGuard.Ensure(prescription != null && prescription.Items.Count > 0, ErrorConstants.ExaminationMessage.PrescriptionNothingToFinalize);

            // Finalizing twice is not an error, the prescription simply stays final
            if (prescription!.Status != PrescriptionConstants.Finalized)
            {
                prescription.Status = PrescriptionConstants.Finalized;
                prescription.UpdatedAt = ClinicClock.UtcNow;
                await _examinationRepository.SaveChangesAsync(cancellationToken);
            }
            return ToPrescriptionResponse(examination);
        }

        public async Task<PrescriptionResponse> ReopenPrescriptionAsync(string userId, long examinationId, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);

            var prescription = examination.Prescriptions.OrderBy(x => x.Id).FirstOrDefault();
            if (prescription != null && prescription.Status != PrescriptionConstants.Draft)
            {
                prescription.Status = PrescriptionConstants.Draft;
                prescription.UpdatedAt = ClinicClock.UtcNow;
                await _examinationRepository.SaveChangesAsync(cancellationToken);
            }
            return ToPrescriptionResponse(examination);
        }

        public async Task<List<DiagnosisResponse>> AddDiagnosisAsync(string userId, long examinationId, SaveDiagnosisRequest request, CancellationToken cancellationToken = default)
        {
            var (doctor, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);
            var (code, name, description) = await ValidateDiagnosisAsync(request, null, cancellationToken);
            var teeth = JoinTeeth(request.Teeth);
            EnsureDiagnosisCanBeRecorded(examination, teeth);

            // The same add sent twice (an autosave and a retry, a double click) keeps one row: the visit already has it
            if (examination.Diagnoses.Any(x => IsSameDiagnosis(x, code, name, description, teeth)))
            {
                return ToDiagnosisResponses(examination.Diagnoses);
            }

            var diagnosis = new ClinicalDiagnosis
            {
                ExaminationId = examination.Id,
                DiagnosisCode = code,
                DiagnosisName = name,
                Description = description,
                Teeth = teeth,
                DiagnosedByDoctorId = doctor.Id,
                CreatedAt = ClinicClock.UtcNow
            };
            // The first diagnosis is the primary one without being asked
            var makePrimary = request.IsPrimary || examination.Diagnoses.Count == 0;
            if (makePrimary)
            {
                foreach (var other in examination.Diagnoses) other.IsPrimary = false;
            }
            diagnosis.IsPrimary = makePrimary;
            examination.Diagnoses.Add(diagnosis);

            await _examinationRepository.SaveChangesAsync(cancellationToken);
            return ToDiagnosisResponses(examination.Diagnoses);
        }

        public async Task<List<DiagnosisResponse>> UpdateDiagnosisAsync(string userId, long examinationId, long diagnosisId, SaveDiagnosisRequest request, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);

            var diagnosis = examination.Diagnoses.FirstOrDefault(x => x.Id == diagnosisId);
            ConditionGuard.Ensure<NotFoundException>(diagnosis != null, ErrorConstants.ExaminationMessage.DiagnosisNotFound);
            var (code, name, description) = await ValidateDiagnosisAsync(request, diagnosis!.DiagnosisCode, cancellationToken);
            var teeth = JoinTeeth(request.Teeth);
            EnsureDiagnosisCanBeRecorded(examination, teeth);

            diagnosis!.DiagnosisCode = code;
            diagnosis.DiagnosisName = name;
            diagnosis.Description = description;
            diagnosis.Teeth = teeth;
            if (request.IsPrimary)
            {
                foreach (var other in examination.Diagnoses) other.IsPrimary = false;
            }
            diagnosis.IsPrimary = request.IsPrimary;
            EnsureOnePrimary(examination.Diagnoses);

            await _examinationRepository.SaveChangesAsync(cancellationToken);
            return ToDiagnosisResponses(examination.Diagnoses);
        }

        public async Task<List<DiagnosisResponse>> DeleteDiagnosisAsync(string userId, long examinationId, long diagnosisId, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);

            var diagnosis = examination.Diagnoses.FirstOrDefault(x => x.Id == diagnosisId);
            ConditionGuard.Ensure<NotFoundException>(diagnosis != null, ErrorConstants.ExaminationMessage.DiagnosisNotFound);

            _examinationRepository.RemoveDiagnosis(diagnosis!);
            var remaining = examination.Diagnoses.Where(x => x.Id != diagnosis!.Id).ToList();
            EnsureOnePrimary(remaining);

            await _examinationRepository.SaveChangesAsync(cancellationToken);
            return ToDiagnosisResponses(remaining);
        }

        public async Task<ExaminationWorkResponse> SetFollowUpAsync(
            string doctorUserId, long examinationId, SaveFollowUpRequest request, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(doctorUserId, examinationId, cancellationToken);
            // Allow setting follow-up during InProgress or once Completed; only locked records cannot be changed
            ConditionGuard.Ensure(examination.ExaminationStatus != ExaminationConstants.Locked, ErrorConstants.ExaminationMessage.AlreadyLocked);
            examination.UpdatedAt = ClinicClock.UtcNow;

            if (request.FollowUpDate.HasValue)
            {
                var today = DateOnly.FromDateTime(ClinicClock.Today);
                ConditionGuard.Ensure(request.FollowUpDate.Value > today, ErrorConstants.ExaminationMessage.FollowUpDateMustBeFuture);
                // A new day is checked again: the doctor still has a free slot on it (the front desk books the time later)
                if (request.FollowUpDate != examination.FollowUpDate)
                {
                    var free = await _appointmentService.GetAvailableSlotsAsync(new AvailableSlotRequest { Date = request.FollowUpDate, DoctorId = examination.DoctorId });
                    ConditionGuard.Ensure(free != null && free.Count > 0, ErrorConstants.ExaminationMessage.FollowUpDateFull);
                }
            }
            else
            {
                var hasActiveFollowUp = examination.FollowUpAppointment != null
                    && examination.FollowUpAppointment.Status != AppointmentConstants.CancelledStatus
                    && examination.FollowUpAppointment.Status != AppointmentConstants.NoShowStatus;
                ConditionGuard.ThrowIf(hasActiveFollowUp, ErrorConstants.ExaminationMessage.FollowUpAppointmentAlreadyScheduled);
            }

            var notes = Clean(request.FollowUpNotes);
            ConditionGuard.Ensure(notes == null || notes.Length <= 500, ErrorConstants.ExaminationMessage.FollowUpNotesTooLong);

            var oldDate = examination.FollowUpDate;
            var oldNotes = examination.FollowUpNotes;

            examination.FollowUpDate = request.FollowUpDate;
            examination.FollowUpNotes = notes;
            // The doctor's own date replaces a periodic recall, and a new date reopens a follow-up the patient declined
            examination.FollowUpIsRecall = false;
            examination.FollowUpClosed = false;

            await _examinationRepository.SaveChangesAsync(cancellationToken);

            await _auditLogService.LogAsync(
                AuditConstants.ExaminationFollowUpSet,
                AuditConstants.ExaminationEntity,
                examination.Id.ToString(),
                oldValues: new { FollowUpDate = oldDate, FollowUpNotes = oldNotes },
                newValues: new { FollowUpDate = examination.FollowUpDate, FollowUpNotes = examination.FollowUpNotes });

            // A new follow-up day: the front desk calls the patient to book the time (no names in the text)
            if (examination.FollowUpDate.HasValue && examination.FollowUpDate != oldDate)
            {
                await NotifyAsync(n => n.NotifyRolesAsync(new[] { RoleConstants.ReceptionistRole },
                    new NotificationContent(NotificationConstants.Text.FollowUpToScheduleTitle,
                        string.Format(NotificationConstants.Text.FollowUpToScheduleMessage, examination.FollowUpDate.Value.ToString("dd/MM/yyyy")),
                        NotificationConstants.Reference.Examination, examination.Id.ToString()), cancellationToken: cancellationToken));
            }

            return ToWorkResponse(examination);
        }

        public Task<AppointmentResponse> ScheduleFollowUpAppointmentAsync(
            string userId, long examinationId, ScheduleFollowUpRequest request, CancellationToken cancellationToken = default)
            => ScheduleFollowUpAppointmentCoreAsync(userId, examinationId, request, false, cancellationToken);

        public Task<AppointmentResponse> ScheduleFollowUpAppointmentByDoctorAsync(
            string doctorUserId, long examinationId, ScheduleFollowUpRequest request, CancellationToken cancellationToken = default)
            => ScheduleFollowUpAppointmentCoreAsync(doctorUserId, examinationId, request, true, cancellationToken);

        private async Task<AppointmentResponse> ScheduleFollowUpAppointmentCoreAsync(
            string userId, long examinationId, ScheduleFollowUpRequest request, bool byDoctor, CancellationToken cancellationToken)
        {
            var examination = await _examinationRepository.GetByIdWithFollowUpAsync(examinationId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(examination != null, ErrorConstants.MedicalRecordMessage.ExaminationNotFound);

            var existingFollowUp = examination!.FollowUpAppointment;
            var hasActiveFollowUp = existingFollowUp != null
                ? (existingFollowUp.Status != AppointmentConstants.CancelledStatus
                   && existingFollowUp.Status != AppointmentConstants.NoShowStatus)
                : examination.FollowUpAppointmentId != null;
            ConditionGuard.ThrowIf(hasActiveFollowUp, ErrorConstants.ExaminationMessage.FollowUpAppointmentAlreadyScheduled);

            return byDoctor
                ? await _appointmentService.ScheduleFollowUpByDoctorAsync(examination.AppointmentId, request, userId, cancellationToken)
                : await _appointmentService.ScheduleFollowUpAsync(examination.AppointmentId, request, userId, cancellationToken);
        }

        public async Task<PagedResult<FollowUpListItemResponse>> GetFollowUpsAsync(
            FollowUpQueryParameters query, string? doctorUserId, CancellationToken cancellationToken = default)
        {
            if (doctorUserId != null)
            {
                var doctor = await _staffRepository.GetByUserIdAsync(doctorUserId);
                if (doctor != null)
                {
                    query.DoctorId = doctor.Id;
                }
            }

            var paged = await _examinationRepository.GetFollowUpsAsync(query, cancellationToken);
            return paged.ToPagedResult(FollowUpMappingExtensions.ToFollowUpListItem);
        }

        public async Task<List<FollowUpListItemResponse>> GetMyFollowUpsAsync(string patientUserId, CancellationToken cancellationToken = default)
        {
            var patient = await _examinationRepository.GetPatientByUserIdAsync(patientUserId, cancellationToken);
            if (patient == null)
            {
                return new List<FollowUpListItemResponse>();
            }

            var exams = await _examinationRepository.GetPatientFollowUpsAsync(patient.Id, cancellationToken);
            return exams.Select(FollowUpMappingExtensions.ToFollowUpListItem).ToList();
        }

        public async Task<FollowUpListItemResponse> RemindFollowUpAsync(
            string userId, long examinationId, bool force = false, CancellationToken cancellationToken = default)
        {
            var examination = await _examinationRepository.GetByIdWithFollowUpAsync(examinationId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(examination != null, ErrorConstants.MedicalRecordMessage.ExaminationNotFound);

            // A booked follow-up is reminded of its appointment's day, which may differ from the day the doctor set
            var booked = examination!.FollowUpAppointment;
            var bookedLive = booked != null && booked.Status != AppointmentConstants.CancelledStatus && booked.Status != AppointmentConstants.NoShowStatus;
            var followUpDate = bookedLive ? booked!.AppointmentDate : examination.FollowUpDate ?? booked?.AppointmentDate;
            ConditionGuard.Ensure(followUpDate.HasValue, ErrorConstants.ExaminationMessage.FollowUpNotSet);

            var now = ClinicClock.UtcNow;
            if (!force && examination.FollowUpRemindedAt.HasValue && now - examination.FollowUpRemindedAt.Value < TimeSpan.FromHours(4))
            {
                throw new BadRequestException("Follow-up reminder has already been sent recently. Please wait before reminding again.");
            }

            examination.FollowUpRemindedAt = now;
            examination.FollowUpReminderCount += 1;
            examination.UpdatedAt = now;

            await SendFollowUpNotificationsAsync(examination, followUpDate!.Value);

            await _examinationRepository.SaveChangesAsync(cancellationToken);
            await NotifyFollowUpReminderAsync(examination, followUpDate.Value, cancellationToken);

            await _auditLogService.LogAsync(
                AuditConstants.FollowUpReminded,
                AuditConstants.ExaminationEntity,
                examination.Id.ToString(),
                newValues: new
                {
                    examination.PatientId,
                    FollowUpDate = followUpDate,
                    ReminderCount = examination.FollowUpReminderCount,
                    RemindedAt = now,
                    TriggeredBy = userId
                });

            return examination.ToFollowUpListItem();
        }

        public async Task<FollowUpListItemResponse> RemindFollowUpByAppointmentAsync(string userId, long appointmentId, CancellationToken cancellationToken = default)
        {
            var examinationId = await _examinationRepository.GetIdByFollowUpAppointmentAsync(appointmentId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(examinationId.HasValue, ErrorConstants.MedicalRecordMessage.ExaminationNotFound);
            return await RemindFollowUpAsync(userId, examinationId!.Value, false, cancellationToken);
        }

        public async Task<BatchRemindFollowUpResponse> RemindDueFollowUpsAsync(
            DateOnly? targetDate = null,
            string? initiatedByUserId = null,
            CancellationToken cancellationToken = default)
        {
            var effectiveTargetDate = targetDate ?? DateOnly.FromDateTime(ClinicClock.Today.AddDays(1));
            var dueExaminations = await _examinationRepository.GetDueFollowUpsAsync(effectiveTargetDate, cancellationToken);

            var response = new BatchRemindFollowUpResponse
            {
                TargetDate = effectiveTargetDate,
                TotalTargeted = dueExaminations.Count
            };

            if (dueExaminations.Count == 0)
            {
                return response;
            }

            var now = ClinicClock.UtcNow;
            var successfulExams = new List<(Examination Exam, DateOnly FollowUpDate)>();
            var syncLock = new object();

            // Tối ưu 1: Gửi SMS/Email song song có kiểm soát (MaxDegreeOfParallelism = 5)
            // Tách rời I/O mạng bên ngoài khỏi DbContext để bảo đảm thread-safety cho EF Core
            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Min(5, Math.Max(1, Environment.ProcessorCount)),
                CancellationToken = cancellationToken
            };

            await Parallel.ForEachAsync(dueExaminations, parallelOptions, async (exam, ct) =>
            {
                try
                {
                    var followUpDate = exam.FollowUpDate ?? exam.FollowUpAppointment?.AppointmentDate ?? effectiveTargetDate;
                    var msg = BuildFollowUpMessage(exam, followUpDate);

                    // Email only (SMS is reserved for OTP)
                    await SendExternalRemindersAsync(exam.Patient, msg, exam.Id);

                    lock (syncLock)
                    {
                        successfulExams.Add((exam, followUpDate));
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Failed to send automatic reminder for examination {ExaminationId}", exam.Id);
                    lock (syncLock)
                    {
                        response.FailedCount++;
                    }
                }
            });

            // Tối ưu 2: Cập nhật Entity State & thêm InApp Notifications trên DbContext theo luồng an toàn
            foreach (var (exam, _) in successfulExams)
            {
                exam.FollowUpRemindedAt = now;
                exam.FollowUpReminderCount += 1;
                exam.UpdatedAt = now;
            }

            // Tối ưu 3: Commit toàn bộ batch trong 1 round-trip duy nhất xuống Database (thay vì N lần SaveChanges)
            if (successfulExams.Count > 0)
            {
                try
                {
                    await _examinationRepository.SaveChangesAsync(cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Failed to batch save examination follow-up reminders to database.");
                    throw;
                }
            }

            // In-app notifications once the reminders are saved, one at a time (the DbContext is not thread-safe)
            foreach (var (exam, followUpDate) in successfulExams)
            {
                await NotifyFollowUpReminderAsync(exam, followUpDate, cancellationToken);
            }

            // Tối ưu 4: Ghi Audit Log và lập danh sách kết quả phản hồi
            foreach (var (exam, followUpDate) in successfulExams)
            {
                try
                {
                    await _auditLogService.LogAsync(
                        AuditConstants.FollowUpReminded,
                        AuditConstants.ExaminationEntity,
                        exam.Id.ToString(),
                        newValues: new
                        {
                            exam.PatientId,
                            FollowUpDate = followUpDate,
                            ReminderCount = exam.FollowUpReminderCount,
                            RemindedAt = now,
                            TriggeredBy = initiatedByUserId ?? "System_AutoWorker"
                        });
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Failed to log audit entry for follow-up reminder on exam {ExaminationId}", exam.Id);
                }

                response.RemindedItems.Add(exam.ToFollowUpListItem());
                response.RemindedCount++;
            }

            return response;
        }

        // The email names the doctor; the in-app text (withDoctor: false) never does
        private static string BuildFollowUpMessage(Examination exam, DateOnly followUpDate, bool withDoctor = true)
        {
            var followUpAppt = exam.FollowUpAppointment;
            var notes = string.IsNullOrWhiteSpace(exam.FollowUpNotes) ? string.Empty : $" Ghi chú: {exam.FollowUpNotes.Trim()}.";

            if (followUpAppt != null && followUpAppt.TimeSlotStart.HasValue)
            {
                var doctorName = withDoctor ? followUpAppt.Doctor?.FullName ?? exam.Doctor?.FullName : null;
                var doctorText = !string.IsNullOrWhiteSpace(doctorName) ? $" với {doctorName}" : string.Empty;
                return $"Phòng khám OZE nhắc bạn có lịch hẹn tái khám vào lúc {followUpAppt.TimeSlotStart.Value:HH\\:mm} ngày {followUpAppt.AppointmentDate:dd/MM/yyyy}{doctorText}.{notes}";
            }

            return $"Phòng khám OZE nhắc bạn về lịch hẹn tái khám vào ngày {followUpDate:dd/MM/yyyy}.{notes} Vui lòng liên hệ phòng khám để xác nhận giờ hẹn khám phù hợp.";
        }

        private async Task SendExternalRemindersAsync(Patient? patient, string message, long examinationId)
        {
            if (_emailSender == null || string.IsNullOrWhiteSpace(patient?.Email))
            {
                return;
            }

            try
            {
                await _emailSender.SendEmailAsync(
                    patient.Email,
                    PatientEmailTemplates.SubjectFollowUpReminder,
                    PatientEmailTemplates.FollowUpReminder(patient.FullName, message));
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Could not send Email follow-up reminder for examination {ExaminationId} to {Email}", examinationId, patient.Email);
            }
        }

        // Email only
        private async Task SendFollowUpNotificationsAsync(Examination examination, DateOnly followUpDate)
        {
            var msg = BuildFollowUpMessage(examination, followUpDate);
            await SendExternalRemindersAsync(examination.Patient, msg, examination.Id);
        }

        // In-app, for a patient with an account: the same words as the email but without the doctor's name
        private Task NotifyFollowUpReminderAsync(Examination examination, DateOnly followUpDate, CancellationToken cancellationToken) =>
            NotifyAsync(n => n.NotifyUsersAsync(new[] { examination.Patient?.UserId },
                new NotificationContent(NotificationConstants.Text.FollowUpReminderTitle, BuildFollowUpMessage(examination, followUpDate, withDoctor: false),
                    NotificationConstants.Reference.Examination, examination.Id.ToString()), cancellationToken));

        // In-app notifications are optional so unit tests can build the service without them
        private Task NotifyAsync(Func<INotificationService, Task> send) => _notifications == null ? Task.CompletedTask : send(_notifications);

        // The service and the variant the request names: both must exist and be active, the variant must belong to the service
        private async Task<(Service Service, ServiceVariant? Variant)> ResolveServiceAsync(SaveExaminationServiceRequest request, CancellationToken cancellationToken)
        {
            var service = await _examinationRepository.GetServiceAsync(request.ServiceId!.Value, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(service != null, ErrorConstants.AppointmentMessage.ServiceNotFound);
            ConditionGuard.Ensure(service!.IsActive, ErrorConstants.AppointmentMessage.ServiceInactive);

            // A service that has active variants is added through one of them, never on its own
            ConditionGuard.Ensure(request.VariantId.HasValue || !service.Variants.Any(v => v.IsActive),
                string.Format(ErrorConstants.AppointmentMessage.VariantRequired, service.ServiceName));

            ServiceVariant? variant = null;
            if (request.VariantId.HasValue)
            {
                variant = await _examinationRepository.GetVariantAsync(request.VariantId.Value, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(variant != null, ErrorConstants.AppointmentMessage.VariantNotFound);
                ConditionGuard.Ensure(variant!.ServiceId == service.Id, ErrorConstants.ExaminationMessage.VariantMismatch);
                ConditionGuard.Ensure(variant.IsActive, ErrorConstants.AppointmentMessage.VariantInactive);
            }
            return (service, variant);
        }

        // Checked against the other lines of the appointment (the one being changed is left out)
        private static void EnsureServiceFits(IEnumerable<AppointmentServiceItem> items, Service service, ServiceVariant? variant, AppointmentServiceItem? changing)
        {
            var others = items.Where(x => x != changing).ToList();
            ConditionGuard.Ensure(!others.Any(x => x.ServiceId == service.Id && x.VariantId == variant?.Id),
                ErrorConstants.ExaminationMessage.ServiceAlreadyAdded);

            // The same rule as booking: one appointment is done in one kind of room
            var roomTypes = others.Select(x => x.Service.RequiredRoomType)
                .Append(service.RequiredRoomType)
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Distinct()
                .Count();
            ConditionGuard.Ensure(roomTypes <= 1, ErrorConstants.AppointmentMessage.ServicesNeedDifferentRooms);
        }

        // An examination has one prescription, created when the first medication or note is saved
        private static Prescription GetOrCreatePrescription(Examination examination, StaffProfile doctor)
        {
            var prescription = examination.Prescriptions.OrderBy(x => x.Id).FirstOrDefault();
            if (prescription != null) return prescription;

            prescription = new Prescription
            {
                ExaminationId = examination.Id,
                PatientId = examination.PatientId,
                PrescribedByDoctorId = doctor.Id,
                Status = PrescriptionConstants.Draft,
                CreatedAt = ClinicClock.UtcNow
            };
            examination.Prescriptions.Add(prescription);
            return prescription;
        }

        private static void EnsureDraft(Prescription prescription)
        {
            ConditionGuard.Ensure(prescription.Status == PrescriptionConstants.Draft, ErrorConstants.ExaminationMessage.PrescriptionFinalized);
        }

        private static PrescriptionItem ValidateMedication(SavePrescriptionItemRequest request)
        {
            var name = Clean(request.MedicationName);
            ConditionGuard.Ensure(name != null, ErrorConstants.ExaminationMessage.MedicationNameRequired);
            ConditionGuard.Ensure(name!.Length <= PrescriptionConstants.MedicationNameMaxLength, ErrorConstants.ExaminationMessage.MedicationNameTooLong);

            var dosage = Clean(request.Dosage);
            var frequency = Clean(request.Frequency);
            var duration = Clean(request.Duration);
            var instructions = Clean(request.Instructions);
            ConditionGuard.Ensure(dosage == null || dosage.Length <= PrescriptionConstants.DosageMaxLength, ErrorConstants.ExaminationMessage.DosageTooLong);
            ConditionGuard.Ensure(frequency == null || frequency.Length <= PrescriptionConstants.FrequencyMaxLength, ErrorConstants.ExaminationMessage.FrequencyTooLong);
            ConditionGuard.Ensure(duration == null || duration.Length <= PrescriptionConstants.DurationMaxLength, ErrorConstants.ExaminationMessage.DurationTooLong);
            ConditionGuard.Ensure(instructions == null || instructions.Length <= PrescriptionConstants.InstructionsMaxLength, ErrorConstants.ExaminationMessage.InstructionsTooLong);
            ConditionGuard.Ensure(request.Quantity == null || (request.Quantity >= 1 && request.Quantity <= PrescriptionConstants.MaxQuantity), ErrorConstants.ExaminationMessage.QuantityInvalid);

            return new PrescriptionItem
            {
                MedicationName = name,
                Dosage = dosage,
                Frequency = frequency,
                Duration = duration,
                Quantity = request.Quantity,
                Instructions = instructions
            };
        }

        // No prescription yet shows as an empty draft with id 0
        private static PrescriptionResponse ToPrescriptionResponse(Examination examination)
        {
            var prescription = examination.Prescriptions.OrderBy(x => x.Id).FirstOrDefault();
            if (prescription == null) return new PrescriptionResponse { Id = 0, Status = PrescriptionConstants.Draft };

            return new PrescriptionResponse
            {
                Id = prescription.Id,
                Status = prescription.Status,
                Notes = prescription.Notes,
                Items = prescription.Items.OrderBy(x => x.SortOrder).ThenBy(x => x.Id).Select(x => new PrescriptionItemResponse
                {
                    Id = x.Id,
                    MedicationName = x.MedicationName,
                    Dosage = x.Dosage,
                    Frequency = x.Frequency,
                    Duration = x.Duration,
                    Quantity = x.Quantity,
                    Instructions = x.Instructions
                }).ToList()
            };
        }

        // FDI number: quadrant 1-4 has teeth 1-8, quadrant 5-8 (baby teeth) has teeth 1-5
        private static string NormalizeTooth(string? toothNumber)
        {
            var value = Clean(toothNumber);
            var valid = value != null && value.Length == 2 && char.IsDigit(value[0]) && char.IsDigit(value[1]);
            if (valid)
            {
                var quadrant = value![0] - '0';
                var index = value[1] - '0';
                valid = (quadrant >= 1 && quadrant <= DentalChartConstants.LastPermanentQuadrant && index >= 1 && index <= DentalChartConstants.PermanentTeethPerQuadrant)
                    || (quadrant > DentalChartConstants.LastPermanentQuadrant && quadrant <= DentalChartConstants.LastBabyToothQuadrant && index >= 1 && index <= DentalChartConstants.BabyTeethPerQuadrant);
            }
            ConditionGuard.Ensure(valid, ErrorConstants.ExaminationMessage.ToothNumberInvalid);
            return value!;
        }

        // The doctor of the examination only. Reading is allowed even when it is locked, writing is not (EnsureOpen).
        private async Task<(StaffProfile Doctor, Examination Examination)> LoadAsync(string userId, long examinationId, CancellationToken cancellationToken)
        {
            var doctor = await _staffRepository.GetByUserIdAsync(userId);
            ConditionGuard.Ensure<NotFoundException>(doctor != null, ErrorConstants.MedicalRecordMessage.DoctorNotFound);

            var examination = await _examinationRepository.GetForWorkAsync(examinationId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(examination != null, ErrorConstants.MedicalRecordMessage.ExaminationNotFound);
            ConditionGuard.Ensure<ForbiddenException>(examination!.DoctorId == doctor!.Id, ErrorConstants.ExaminationMessage.NotExaminingDoctor);

            return (doctor, examination);
        }

        // A visit to do a session of a treatment plan: the symptoms were taken at the examination that made the plan
        private static bool IsPlanSessionVisit(Examination examination) => examination.Appointment?.TreatmentPlanStageId != null;

        public static bool HasSymptoms(Examination examination) =>
            !string.IsNullOrWhiteSpace(examination.ClinicalNotes) || ParseSymptoms(examination.Symptoms).Count > 0;

        // The doctor asks about the symptoms, then looks at the teeth, then diagnoses: a diagnosis names the teeth it is
        // about, each of them with a condition recorded in this examination
        private static void EnsureDiagnosisCanBeRecorded(Examination examination, string? teeth)
        {
            ConditionGuard.Ensure(IsPlanSessionVisit(examination) || HasSymptoms(examination),
                ErrorConstants.ExaminationMessage.SymptomsRequiredForDiagnosis);
            ConditionGuard.Ensure(examination.ToothFindings.Count > 0, ErrorConstants.ExaminationMessage.ToothFindingRequiredForDiagnosis);
            ConditionGuard.Ensure(teeth != null, ErrorConstants.ExaminationMessage.DiagnosisTeethRequired);
            var recorded = examination.ToothFindings.Select(x => x.ToothNumber).ToHashSet();
            ConditionGuard.Ensure(SplitTeeth(teeth).All(recorded.Contains), ErrorConstants.ExaminationMessage.DiagnosisToothNotRecorded);
        }

        // A tooth finding a diagnosis rests on cannot be removed or moved to another tooth
        private static void EnsureDiagnosedTeethStayRecorded(IEnumerable<ClinicalDiagnosis> diagnoses, IEnumerable<ExaminationToothFinding> findings)
        {
            var recorded = findings.Select(x => x.ToothNumber).ToHashSet();
            ConditionGuard.Ensure(diagnoses.SelectMany(x => SplitTeeth(x.Teeth)).All(recorded.Contains),
                ErrorConstants.ExaminationMessage.ToothFindingUsedByDiagnosis);
        }

        private static IEnumerable<string> SplitTeeth(string? teeth) =>
            (teeth ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        private static void EnsureOpen(Examination examination)
        {
            ConditionGuard.Ensure(examination.ExaminationStatus == ExaminationConstants.InProgress, ErrorConstants.ExaminationMessage.AlreadyLocked);
            // Every change also saves the examination row, so its row version is checked: a change racing with
            // "complete" (or another change) fails with 409 instead of landing on a locked examination
            examination.UpdatedAt = ClinicClock.UtcNow;
        }

        private async Task<int> GetSlotMinutesAsync()
        {
            var value = await _examinationRepository.GetConfigValueAsync(ConfigKeyConstants.SlotDurationMinutes);
            ConditionGuard.Ensure(int.TryParse(value, out var minutes),
                string.Format(ErrorConstants.AppointmentMessage.ConfigMissing, ConfigKeyConstants.SlotDurationMinutes));
            return minutes;
        }

        private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        // The final diagnosis is an ICD-10 code of the clinic's list, its name comes from the list. A code turned off since
        // stays on the diagnoses that already have it (currentCode).
        private async Task<(string? Code, string Name, string? Description)> ValidateDiagnosisAsync(
            SaveDiagnosisRequest request,
            string? currentCode,
            CancellationToken cancellationToken)
        {
            var code = Clean(request.DiagnosisCode)?.ToUpperInvariant();
            ConditionGuard.Ensure(code == null || code.Length <= ExaminationConstants.DiagnosisCodeMaxLength, ErrorConstants.ExaminationMessage.DiagnosisCodeTooLong);

            string? name;
            if (_catalog != null)
            {
                var entry = code == null ? null : await _catalog.FindIcd10CodeAsync(code, cancellationToken);
                ConditionGuard.Ensure(entry != null && (entry.IsActive || entry.Code == currentCode), ErrorConstants.CatalogMessage.Icd10CodeUnknown);
                name = entry!.Name;
            }
            else
            {
                name = Clean(request.DiagnosisName);
            }
            ConditionGuard.Ensure(name != null, ErrorConstants.ExaminationMessage.DiagnosisNameRequired);
            ConditionGuard.Ensure(name!.Length <= ExaminationConstants.DiagnosisNameMaxLength, ErrorConstants.ExaminationMessage.DiagnosisNameTooLong);

            var description = Clean(request.Description);
            ConditionGuard.Ensure(description == null || description.Length <= ExaminationConstants.DiagnosisDescriptionMaxLength,
                ErrorConstants.ExaminationMessage.DiagnosisDescriptionTooLong);

            return (code, name, description);
        }

        private static bool IsSameDiagnosis(ClinicalDiagnosis existing, string? code, string name, string? description, string? teeth) =>
            string.Equals(existing.DiagnosisCode, code, StringComparison.OrdinalIgnoreCase)
            && (code != null || string.Equals(existing.DiagnosisName, name, StringComparison.Ordinal))
            && string.Equals(existing.Description, description, StringComparison.Ordinal)
            && string.Equals(existing.Teeth, teeth, StringComparison.Ordinal);

        private static bool IsSameToothFinding(ExaminationToothFinding existing, ExaminationToothFinding added) =>
            existing.ToothNumber == added.ToothNumber
            && string.Equals(existing.Condition, added.Condition, StringComparison.Ordinal)
            && string.Equals(existing.Surfaces, added.Surfaces, StringComparison.Ordinal)
            && string.Equals(existing.Notes, added.Notes, StringComparison.Ordinal)
            && existing.IsReplaced == added.IsReplaced;

        // An examination with diagnoses always has exactly one primary: if none is left, the earliest one takes over
        private static void EnsureOnePrimary(IEnumerable<ClinicalDiagnosis> diagnoses)
        {
            var list = diagnoses.ToList();
            if (list.Count > 0 && !list.Any(x => x.IsPrimary))
            {
                list.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).First().IsPrimary = true;
            }
        }

        private static ExaminationWorkResponse ToWorkResponse(Examination examination) => new()
        {
            ExaminationId = examination.Id,
            AppointmentId = examination.AppointmentId,
            PatientId = examination.PatientId,
            ExaminationStatus = examination.ExaminationStatus,
            IsPlanSessionVisit = IsPlanSessionVisit(examination),
            ChiefComplaint = examination.ChiefComplaint,
            ClinicalNotes = examination.ClinicalNotes,
            Symptoms = ParseSymptoms(examination.Symptoms),
            ToothFindings = ToToothFindingResponses(examination.ToothFindings),
            FollowUpDate = examination.FollowUpDate,
            FollowUpNotes = examination.FollowUpNotes,
            FollowUpAppointmentId = examination.FollowUpAppointmentId,
            FollowUp = examination.ToFollowUpSummary(),
            Services = ToServiceResponses(examination, examination.Appointment.ServiceItems),
            Diagnoses = ToDiagnosisResponses(examination.Diagnoses),
            Prescription = ToPrescriptionResponse(examination)
        };

        private static List<ExaminationServiceResponse> ToServiceResponses(Examination examination, IEnumerable<AppointmentServiceItem> items) =>
            items.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Select(x => new ExaminationServiceResponse
            {
                Id = x.Id,
                ServiceId = x.ServiceId,
                VariantId = x.VariantId,
                ServiceName = x.Service.ServiceName,
                VariantName = x.Variant?.VariantName,
                Price = x.PriceAtBooking,
                DurationMinutes = x.DurationMinutes,
                // A service created after the examination started was added by the doctor
                AddedDuringExamination = x.CreatedAt >= examination.CreatedAt
            }).ToList();

        private static List<DiagnosisResponse> ToDiagnosisResponses(IEnumerable<ClinicalDiagnosis> diagnoses) =>
            diagnoses.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Select(x => new DiagnosisResponse
            {
                Id = x.Id,
                DiagnosisCode = x.DiagnosisCode,
                DiagnosisName = x.DiagnosisName,
                Description = x.Description,
                Teeth = SplitList(x.Teeth),
                IsPrimary = x.IsPrimary
            }).ToList();

        // ---- Findings per tooth ("Khám & Chẩn đoán"): several per tooth, in the doctor's words ----

        public async Task<List<ToothFindingResponse>> GetToothFindingsAsync(string userId, long examinationId, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            return ToToothFindingResponses(examination.ToothFindings);
        }

        public async Task<List<ToothFindingResponse>> AddToothFindingAsync(string userId, long examinationId, SaveToothFindingRequest request, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);
            var finding = new ExaminationToothFinding
            {
                ExaminationId = examination.Id,
                PatientId = examination.PatientId,
                CreatedAt = ClinicClock.UtcNow
            };
            ApplyToothFinding(finding, request);

            // The same add sent twice (an autosave and a retry, a double click) keeps one row: the visit already has it
            if (examination.ToothFindings.Any(x => IsSameToothFinding(x, finding)))
            {
                return ToToothFindingResponses(examination.ToothFindings);
            }

            examination.ToothFindings.Add(finding);

            await _examinationRepository.SaveChangesAsync(cancellationToken);
            return ToToothFindingResponses(examination.ToothFindings);
        }

        public async Task<List<ToothFindingResponse>> UpdateToothFindingAsync(string userId, long examinationId, long findingId, SaveToothFindingRequest request, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);
            var finding = examination.ToothFindings.FirstOrDefault(x => x.Id == findingId);
            ConditionGuard.Ensure<NotFoundException>(finding != null, ErrorConstants.ExaminationMessage.ToothFindingNotFound);
            ApplyToothFinding(finding!, request);
            finding!.UpdatedAt = ClinicClock.UtcNow;
            EnsureDiagnosedTeethStayRecorded(examination.Diagnoses, examination.ToothFindings);

            await _examinationRepository.SaveChangesAsync(cancellationToken);
            return ToToothFindingResponses(examination.ToothFindings);
        }

        public async Task<List<ToothFindingResponse>> DeleteToothFindingAsync(string userId, long examinationId, long findingId, CancellationToken cancellationToken = default)
        {
            var (_, examination) = await LoadAsync(userId, examinationId, cancellationToken);
            EnsureOpen(examination);
            var finding = examination.ToothFindings.FirstOrDefault(x => x.Id == findingId);
            ConditionGuard.Ensure<NotFoundException>(finding != null, ErrorConstants.ExaminationMessage.ToothFindingNotFound);

            var remaining = examination.ToothFindings.Where(x => x.Id != finding!.Id).ToList();
            EnsureDiagnosedTeethStayRecorded(examination.Diagnoses, remaining);
            _examinationRepository.RemoveToothFinding(finding!);

            await _examinationRepository.SaveChangesAsync(cancellationToken);
            return ToToothFindingResponses(remaining);
        }

        private static void ApplyToothFinding(ExaminationToothFinding finding, SaveToothFindingRequest request)
        {
            var tooth = NormalizeTooth(request.ToothNumber);
            var condition = Clean(request.Condition);
            ConditionGuard.Ensure(condition != null, ErrorConstants.ExaminationMessage.ToothFindingConditionRequired);
            ConditionGuard.Ensure(condition!.Length <= ExaminationConstants.ToothFindingConditionMaxLength, ErrorConstants.ExaminationMessage.ToothFindingConditionTooLong);
            var notes = Clean(request.Notes);
            ConditionGuard.Ensure(notes == null || notes.Length <= DentalChartConstants.NotesMaxLength, ErrorConstants.ExaminationMessage.ToothNotesTooLong);

            var surfaces = (request.Surfaces ?? new List<string>())
                .Select(x => x?.Trim().ToUpperInvariant() ?? string.Empty)
                .Where(x => x.Length > 0)
                .Distinct()
                .ToList();
            ConditionGuard.Ensure(surfaces.All(ExaminationConstants.ToothSurfaces.Contains), ErrorConstants.ExaminationMessage.ToothFindingSurfaceInvalid);

            finding.ToothNumber = tooth;
            finding.Condition = condition;
            // Kept in M, O, D, B, L order
            finding.Surfaces = surfaces.Count == 0
                ? null
                : string.Join(',', ExaminationConstants.ToothSurfaces.Where(surfaces.Contains));
            finding.Notes = notes;
            finding.IsReplaced = request.IsReplaced;
        }

        private static List<ToothFindingResponse> ToToothFindingResponses(IEnumerable<ExaminationToothFinding> findings) =>
            findings
                .OrderBy(x => x.ToothNumber, StringComparer.Ordinal)
                .ThenBy(x => x.CreatedAt)
                .ThenBy(x => x.Id)
                .Select(x => new ToothFindingResponse
                {
                    Id = x.Id,
                    ToothNumber = x.ToothNumber,
                    Condition = x.Condition,
                    Surfaces = SplitList(x.Surfaces),
                    Notes = x.Notes,
                    IsReplaced = x.IsReplaced,
                    CreatedAt = x.CreatedAt
                }).ToList();

        // ---- Symptoms (JSON array of labels) and diagnosis teeth (comma separated FDI numbers) ----

        private static readonly System.Text.Json.JsonSerializerOptions SymptomsJson = new()
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private static string? SerializeSymptoms(List<string> symptoms)
        {
            var labels = symptoms
                .Select(x => x?.Trim() ?? string.Empty)
                .Where(x => x.Length > 0)
                .Distinct()
                .ToList();
            ConditionGuard.Ensure(
                labels.Count <= ExaminationConstants.MaxSymptoms && labels.All(x => x.Length <= ExaminationConstants.SymptomMaxLength),
                ErrorConstants.ExaminationMessage.SymptomsInvalid);
            if (labels.Count == 0)
            {
                return null;
            }

            // Vietnamese kept as is (not  escapes), so the 1000-character column holds what the doctor sees
            var json = System.Text.Json.JsonSerializer.Serialize(labels, SymptomsJson);
            ConditionGuard.Ensure(json.Length <= ExaminationConstants.SymptomsMaxLength, ErrorConstants.ExaminationMessage.SymptomsInvalid);
            return json;
        }

        private static List<string> ParseSymptoms(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new List<string>();
            }
            try
            {
                return System.Text.Json.JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
            }
            catch (System.Text.Json.JsonException)
            {
                // A value written by hand: keep it as one label rather than losing it
                return new List<string> { json };
            }
        }

        private static string? JoinTeeth(List<string>? teeth)
        {
            if (teeth == null || teeth.Count == 0)
            {
                return null;
            }

            var numbers = teeth.Select(NormalizeTooth).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            var joined = string.Join(',', numbers);
            ConditionGuard.Ensure(joined.Length <= ExaminationConstants.DiagnosisTeethMaxLength, ErrorConstants.ExaminationMessage.DiagnosisTeethInvalid);
            return joined;
        }

        private static List<string> SplitList(string? text) =>
            string.IsNullOrWhiteSpace(text)
                ? new List<string>()
                : text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }
}
