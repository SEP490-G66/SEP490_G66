using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Identity;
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
    public class AppointmentService : IAppointmentService
    {
        private readonly IAppointmentRepository _appointmentRepository;
        private readonly IRegistrationRepository _registrationRepository;
        private readonly IServiceRepository _serviceRepository;
        private readonly ISmsSender _smsSender;
        private readonly IEmailSender _emailSender;
        private readonly IAuditLogService _auditLogService;
        private readonly ILogger<AppointmentService> _logger;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IQueueService? _queueService;
        private readonly IInvoiceRepository? _invoiceRepository;
        private readonly INotificationService? _notifications;
        // Reads whether a treatment session is paid (check-in of a session waits for its payment). Optional for unit tests.
        private readonly ICashierRepository? _cashierRepository;

        public AppointmentService(
            IAppointmentRepository appointmentRepository,
            IRegistrationRepository registrationRepository,
            IServiceRepository serviceRepository,
            ISmsSender smsSender,
            IEmailSender emailSender,
            IAuditLogService auditLogService,
            ILogger<AppointmentService> logger,
            UserManager<ApplicationUser> userManager,
            IQueueService? queueService = null,
            IInvoiceRepository? invoiceRepository = null,
            INotificationService? notifications = null,
            ICashierRepository? cashierRepository = null)
        {
            _cashierRepository = cashierRepository;
            _appointmentRepository = appointmentRepository;
            _registrationRepository = registrationRepository;
            _serviceRepository = serviceRepository;
            _smsSender = smsSender;
            _emailSender = emailSender;
            _auditLogService = auditLogService;
            _logger = logger;
            _userManager = userManager;
            _queueService = queueService;
            _invoiceRepository = invoiceRepository;
            _notifications = notifications;
        }

        // Doctors with a shift from today to the last bookable day: the same shifts the free slots come from, so a
        // doctor on approved leave (shift marked absent) or with no shift at all is not offered
        public async Task<List<BookableDoctorResponse>> GetBookableDoctorsAsync()
        {
            var today = DateOnly.FromDateTime(ClinicClock.Today);
            var maxDaysAhead = await GetIntConfigAsync(ConfigKeyConstants.BookingMaxDaysAhead);
            var shifts = await _appointmentRepository.GetDoctorShiftsInRangeAsync(today, today.AddDays(maxDaysAhead), null)
                ?? new List<StaffSchedule>();
            return shifts
                .GroupBy(x => x.StaffProfileId)
                .Select(g => new BookableDoctorResponse { DoctorId = g.Key, DoctorName = g.First().StaffProfile.FullName })
                .OrderBy(x => x.DoctorName)
                .ToList();
        }

        public async Task<List<BookableServiceResponse>> GetBookableServicesAsync()
        {
            var examServiceCode = await GetStringConfigAsync(ConfigKeyConstants.GeneralExamServiceCode);
            var services = await _appointmentRepository.GetBookableServicesAsync();

            return services
                .Select(s => new BookableServiceResponse
                {
                    ServiceId = s.Id,
                    ServiceCode = s.ServiceCode,
                    ServiceName = s.ServiceName,
                    Description = s.Description,
                    ImageUrl = s.ImageUrl,
                    ReferencePrice = s.ReferencePrice,
                    EstimatedMinutes = s.EstimatedMinutes,
                    RequiredRoomType = s.RequiredRoomType,
                    IsMandatory = s.ServiceCode == examServiceCode,
                    SessionTemplate = ServiceSessionTemplate.Read(s.SessionTemplate),
                    Variants = s.Variants.Select(v => new BookableVariantResponse
                    {
                        VariantId = v.Id,
                        VariantName = v.VariantName,
                        Description = v.Description,
                        ReferencePrice = v.ReferencePrice,
                        EstimatedMinutes = v.EstimatedMinutes,
                        SessionTemplate = ServiceSessionTemplate.Read(v.SessionTemplate)
                    }).ToList()
                })
                .ToList();
        }

        public async Task<List<AvailableSlotResponse>> GetAvailableSlotsAsync(AvailableSlotRequest request)
        {
            var (lines, stage, excludeId) = await ResolveSlotLookupAsync(request.ServiceId, request.VariantId, request.TreatmentPlanStageId, request.AppointmentId);
            return await FindSlotsAsync(lines, request.Date!.Value, request.DoctorId, excludeAppointmentId: excludeId, session: stage);
        }

        public async Task<List<AvailableDayResponse>> GetAvailableDaysAsync(AvailableDaysRequest request)
        {
            var (lines, stage, excludeId) = await ResolveSlotLookupAsync(request.ServiceId, request.VariantId, request.TreatmentPlanStageId, request.AppointmentId);
            return await FindDaysAsync(lines, request.From!.Value, request.To!.Value, request.DoctorId, excludeAppointmentId: excludeId, session: stage);
        }

        // What free slots are looked up for. Moving an appointment without new services uses the services it holds and
        // its plan session, like the reschedule: an old booking may hold a service that now needs a variant, which a new
        // booking would be refused, so its lines are not checked again here.
        private async Task<(List<BookingLine> Lines, TreatmentPlanStage? Session, long? ExcludeId)> ResolveSlotLookupAsync(
            List<int> serviceIds, List<int> variantIds, long? stageId, long? appointmentId)
        {
            Appointment? appointment = null;
            if (appointmentId.HasValue)
            {
                appointment = await _appointmentRepository.GetByIdWithDetailsAsync(appointmentId.Value);
                ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);
            }

            var newServices = serviceIds.Count > 0 || variantIds.Count > 0;
            var lines = appointment != null && !newServices
                ? appointment.ServiceItems.Select(i => new BookingLine(i.Service, i.Variant)).ToList()
                : null;
            var session = stageId.HasValue ? await FindSessionAsync(stageId) : appointment?.TreatmentPlanStage;
            lines ??= await ResolveBookingLinesAsync(serviceIds, variantIds, SessionServiceWithoutVariant(session));
            return (lines, session, appointment?.Id);
        }

        // The same booking sent twice with one Idempotency-Key (a double click, a retry after a lost answer) is saved once:
        // the second copy gets the booking the first one made, without a second email or notification
        public Task<AppointmentResponse> BookAsGuestAsync(GuestBookingRequest request, string? idempotencyKey = null) =>
            BookOnceAsync(idempotencyKey, null, key => BookAsGuestOnceAsync(request, key));

        public Task<AppointmentResponse> BookAsPatientAsync(BookingRequest request, string userId, string? idempotencyKey = null) =>
            BookOnceAsync(idempotencyKey, userId, key => BookAsPatientOnceAsync(request, userId, key));

        public Task<AppointmentResponse> BookByReceptionistAsync(ReceptionBookingRequest request, string receptionistUserId, string? idempotencyKey = null) =>
            BookOnceAsync(idempotencyKey, receptionistUserId, key => BookByReceptionistOnceAsync(request, receptionistUserId, key));

        private async Task<AppointmentResponse> BookOnceAsync(string? idempotencyKey, string? userId, Func<string?, Task<AppointmentResponse>> book)
        {
            var key = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
            if (key == null)
            {
                return await book(null);
            }

            ConditionGuard.Ensure(key.Length >= AppointmentConstants.IdempotencyKeyMinLength
                && key.Length <= AppointmentConstants.IdempotencyKeyMaxLength
                && key.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_'),
                ErrorConstants.AppointmentMessage.IdempotencyKeyInvalid);

            // Layer 0: this request was already handled, answer with the booking it made
            var earlier = await ReplayBookingAsync(key, userId);
            if (earlier != null)
            {
                return earlier;
            }

            try
            {
                return await book(key);
            }
            catch (DuplicateRequestException)
            {
                // A copy sent at the same moment saved it first (the unique index on the key stopped this one)
                return await ReplayBookingAsync(key, userId)
                    ?? throw new ConflictException(ErrorConstants.AppointmentMessage.DuplicateBookingRequest);
            }
            catch (AppException)
            {
                // A copy sent at the same moment waited for the first one's transaction, then found the slot (or the
                // patient) taken by that very booking: answer with it. Any other refusal stands
                var made = await ReplayBookingAsync(key, userId);
                if (made == null)
                {
                    throw;
                }

                return made;
            }
        }

        private async Task<AppointmentResponse?> ReplayBookingAsync(string key, string? userId)
        {
            var found = await _appointmentRepository.FindByIdempotencyKeyAsync(key);
            if (found == null)
            {
                return null;
            }

            // A key belongs to the account (or the guest) that sent it first
            if (found.Value.CreatedByUserId != userId)
            {
                throw new ConflictException(ErrorConstants.AppointmentMessage.IdempotencyKeyReused);
            }

            var appointment = await _appointmentRepository.GetByIdWithDetailsAsync(found.Value.Id);
            return appointment == null ? null : MapToResponse(appointment);
        }

        private async Task<AppointmentResponse> BookAsGuestOnceAsync(GuestBookingRequest request, string? idempotencyKey)
        {
            // An online booking must say why the patient is coming (the front desk reads it when it calls to confirm)
            ConditionGuard.ThrowIf(string.IsNullOrWhiteSpace(request.Note), ErrorConstants.AppointmentMessage.VisitReasonRequired);
            ConditionGuard.Ensure(PhoneNumberHelper.TryNormalize(request.PhoneNumber, out var phone),
                ErrorConstants.AuthMessage.InvalidPhone);

            var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
            ConditionGuard.ThrowIf(email != null && (email.Length > 256 || !new EmailAddressAttribute().IsValid(email)),
                ErrorConstants.AuthMessage.EmailInvalid);
            // The booking form asks for both: without a date of birth the 3-year minimum could not be checked
            ConditionGuard.Ensure(!string.IsNullOrWhiteSpace(request.Gender), ErrorConstants.AuthMessage.GenderRequired);
            ConditionGuard.Ensure(request.DateOfBirth.HasValue, ErrorConstants.AuthMessage.DateOfBirthRequired);
            ConditionGuard.Ensure(PatientConstants.Gender.TryNormalize(request.Gender, out var gender), ErrorConstants.PatientMessage.InvalidGender);
            ConditionGuard.Ensure(request.DateOfBirth!.Value <= DateOnly.FromDateTime(ClinicClock.Today),
                ErrorConstants.PatientMessage.InvalidDateOfBirth);
            ConditionGuard.Ensure(request.DateOfBirth == null || request.DateOfBirth.Value >= PatientConstants.EarliestDateOfBirth,
                ErrorConstants.PatientMessage.DateOfBirthTooEarly);
            ConditionGuard.Ensure(request.DateOfBirth == null || PatientConstants.IsOldEnoughToBook(request.DateOfBirth.Value, DateOnly.FromDateTime(ClinicClock.Today)),
                ErrorConstants.PatientMessage.TooYoungToBook);
            var address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim();

            var lines = await ResolveBookingLinesAsync(request.ServiceId, request.VariantId);
            var phoneVariants = PhoneNumberHelper.GetLookupVariants(phone);

            // Every online booking is PENDING until the receptionist calls the patient and confirms it
            var (appointment, patient, slot) = await CreateBookingAsync(lines, request.Date!.Value, request.SlotStart!.Value,
                request.DoctorId, request.Note, null, async () =>
                {
                    // No account: the booking gets a provisional record of its own (nothing is merged by phone, which
                    // relatives may share); the receptionist links it or makes it a real record at check-in
                    return await CreateProvisionalPatientAsync(phoneVariants, new Patient
                    {
                        FullName = request.FullName.Trim(),
                        PhoneNumber = phone,
                        Email = email,
                        Gender = gender,
                        DateOfBirth = request.DateOfBirth,
                        Address = address
                    });
                }, initialStatus: AppointmentConstants.PendingStatus, idempotencyKey: idempotencyKey);

            await SendBookingEmailAsync(appointment, email, patient.FullName, lines.Select(l => l.DisplayName), confirmed: false);
            await NotifyNewOnlineBookingAsync(appointment);
            await LogCreatedAsync(appointment, lines);
            return ToResponse(appointment, patient, slot, lines);
        }

        private async Task<AppointmentResponse> BookAsPatientOnceAsync(BookingRequest request, string userId, string? idempotencyKey)
        {
            ConditionGuard.ThrowIf(string.IsNullOrWhiteSpace(request.Note), ErrorConstants.AppointmentMessage.VisitReasonRequired);
            // The account's phone must be verified (OTP) to book online
            await EnsurePatientPhoneVerifiedAsync(userId);

            var lines = await ResolveBookingLinesAsync(request.ServiceId, request.VariantId);

            // The account comes from the token: its own profile, or one of its family members when PatientId is sent
            var existing = await _appointmentRepository.GetAccessiblePatientAsync(userId, request.PatientId);
            ConditionGuard.Ensure<NotFoundException>(existing != null, ErrorConstants.AppointmentMessage.PatientProfileNotFound);
            EnsureBirthDateOnRecord(existing!);

            // Booked for the account holder or a family member, it is PENDING until the receptionist calls and confirms it
            var (appointment, patient, slot) = await CreateBookingAsync(lines, request.Date!.Value, request.SlotStart!.Value,
                // Read again inside the transaction: a try that starts over (deadlock) works on fresh entities, and a
                // record read before it would be saved again with its account
                request.DoctorId, request.Note, userId, async () => (await _appointmentRepository.GetAccessiblePatientAsync(userId, request.PatientId))
                    ?? throw new NotFoundException(ErrorConstants.AppointmentMessage.PatientProfileNotFound),
                initialStatus: AppointmentConstants.PendingStatus, idempotencyKey: idempotencyKey);

            // A family member has no email of its own: the account holder gets it
            var email = patient.Email ?? (patient.ManagedByUserId != null ? (await _userManager.FindByIdAsync(userId))?.Email : null);
            await SendBookingEmailAsync(appointment, email, patient.FullName, lines.Select(l => l.DisplayName), confirmed: false);
            await NotifyNewOnlineBookingAsync(appointment);
            await LogCreatedAsync(appointment, lines);
            return ToResponse(appointment, patient, slot, lines);
        }

        // F-APT-09: the receptionist books for a known patient, or for a new one by phone, and the booking is CONFIRMED at once
        // (the receptionist is already talking to the patient, so there is nobody to call back)
        private async Task<AppointmentResponse> BookByReceptionistOnceAsync(ReceptionBookingRequest request, string receptionistUserId, string? idempotencyKey)
        {
            Patient? known = null;
            string? phone = null;
            string? email = null;
            if (request.PatientId.HasValue)
            {
                known = await _appointmentRepository.GetPatientByIdAsync(request.PatientId.Value);
                ConditionGuard.Ensure<NotFoundException>(known != null, ErrorConstants.AppointmentMessage.PatientProfileNotFound);
                // The record's own date of birth, as for walk-in
                EnsureBirthDateOnRecord(known!);
            }
            else
            {
                // A new record: the same details as any other form
                ConditionGuard.Ensure(!string.IsNullOrWhiteSpace(request.FullName), ErrorConstants.AuthMessage.FullNameRequired);
                ConditionGuard.Ensure(PhoneNumberHelper.TryNormalize(request.PhoneNumber, out var normalized), ErrorConstants.AuthMessage.InvalidPhone);
                phone = normalized;
                email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
                ConditionGuard.ThrowIf(email != null && !new EmailAddressAttribute().IsValid(email), ErrorConstants.AuthMessage.EmailInvalid);
                ConditionGuard.Ensure(!string.IsNullOrWhiteSpace(request.Gender), ErrorConstants.AuthMessage.GenderRequired);
                ConditionGuard.Ensure(request.DateOfBirth.HasValue, ErrorConstants.AuthMessage.DateOfBirthRequired);
            }

            // Basic details for a new record; an existing record is never overwritten
            ConditionGuard.Ensure(PatientConstants.Gender.TryNormalize(request.Gender, out var gender), ErrorConstants.PatientMessage.InvalidGender);
            ConditionGuard.Ensure(request.DateOfBirth == null || request.DateOfBirth.Value <= DateOnly.FromDateTime(ClinicClock.Today),
                ErrorConstants.PatientMessage.InvalidDateOfBirth);
            ConditionGuard.Ensure(request.DateOfBirth == null || request.DateOfBirth.Value >= PatientConstants.EarliestDateOfBirth,
                ErrorConstants.PatientMessage.DateOfBirthTooEarly);
            ConditionGuard.Ensure(request.DateOfBirth == null || PatientConstants.IsOldEnoughToBook(request.DateOfBirth.Value, DateOnly.FromDateTime(ClinicClock.Today)),
                ErrorConstants.PatientMessage.TooYoungToBook);
            var address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim();

            // A visit for a treatment plan session: the session must belong to this patient and still be ahead
            TreatmentPlanStage? stage = null;
            if (request.TreatmentPlanStageId.HasValue)
            {
                ConditionGuard.Ensure(known != null, ErrorConstants.AppointmentMessage.TreatmentStageNeedsPatient);
                stage = await _appointmentRepository.GetTreatmentStageAsync(request.TreatmentPlanStageId.Value);
                ConditionGuard.Ensure<NotFoundException>(stage != null && stage.TreatmentPlan.PatientId == known!.Id,
                    ErrorConstants.AppointmentMessage.TreatmentStageNotFound);
                ConditionGuard.Ensure(IsOpenSession(stage!), ErrorConstants.AppointmentMessage.TreatmentStageNotOpen);
            }
            // No service picked: book the service of the session
            var serviceIds = stage?.ServiceId != null && request.ServiceId.Count == 0 && request.VariantId.Count == 0
                ? new List<int> { stage.ServiceId.Value }
                : request.ServiceId;
            var lines = await ResolveBookingLinesAsync(serviceIds, request.VariantId, SessionServiceWithoutVariant(stage));
            var doctorId = await SessionDoctorOrRequestedAsync(stage, request.DoctorId, lines, request.Date!.Value);
            var (appointment, patient, slot) = await CreateBookingAsync(lines, request.Date!.Value, request.SlotStart!.Value,
                doctorId, request.Note, receptionistUserId, async () =>
                {
                    if (known != null)
                    {
                        // Read again inside the transaction, like the patient's own booking
                        return await _appointmentRepository.GetPatientByIdAsync(known.Id)
                            ?? throw new NotFoundException(ErrorConstants.AppointmentMessage.PatientProfileNotFound);
                    }

                    // The phone of an account: book for the patient of that account
                    var variants = PhoneNumberHelper.GetLookupVariants(phone!);
                    var user = await _registrationRepository.FindUserByPhoneAsync(variants);
                    if (user != null)
                    {
                        var linked = await _appointmentRepository.GetPatientByUserIdAsync(user.Id);
                        ConditionGuard.Ensure<NotFoundException>(linked != null, ErrorConstants.AppointmentMessage.PatientProfileNotFound);
                        return linked!;
                    }

                    // No account and no record picked: a provisional record, made real at check-in like an online booking
                    // (a known patient is booked by picking the record, PatientId)
                    return await CreateProvisionalPatientAsync(variants, new Patient
                    {
                        FullName = request.FullName!.Trim(),
                        PhoneNumber = phone,
                        Email = email,
                        Gender = gender,
                        DateOfBirth = request.DateOfBirth,
                        Address = address
                    });
                }, initialStatus: AppointmentConstants.ConfirmedStatus, treatmentPlanStageId: stage?.Id, idempotencyKey: idempotencyKey);

            await SendBookingEmailAsync(appointment, patient.Email, patient.FullName, lines.Select(l => l.DisplayName), confirmed: true);
            await NotifyAsync(n => n.NotifyPatientAsync(patient.Id, Content(NotificationConstants.Text.AppointmentBookedByClinicTitle, NotificationConstants.Text.AppointmentBookedByClinicMessage, appointment)));
            await NotifyDoctorOfNewAppointmentAsync(appointment);
            await LogCreatedAsync(appointment, lines);
            var response = ToResponse(appointment, patient, slot, lines);
            response.PlanSession = ToPlanSession(stage);
            return response;
        }


        // A booking without an account gets its own provisional record. The same person (same phone, same name) cannot
        // hold two open bookings: one still unfinished on a provisional record or a real record of the phone (with an
        // account or not) blocks a new one, so signing out does not get round the one-open-booking rule.
        private async Task<Patient> CreateProvisionalPatientAsync(IReadOnlyCollection<string> phoneVariants, Patient details)
        {
            var samePhone = (await _registrationRepository.FindProvisionalPatientsByPhoneAsync(phoneVariants) ?? new List<Patient>())
                .Concat(await _registrationRepository.FindPatientsByPhoneAsync(phoneVariants) ?? new List<Patient>());
            foreach (var same in samePhone.Where(p => StringHelper.SameName(p.FullName, details.FullName)))
            {
                ConditionGuard.ThrowIf(await _appointmentRepository.HasUnfinishedAppointmentAsync(same.Id),
                    ErrorConstants.AppointmentMessage.PatientHasUnfinishedAppointment);
            }

            details.PatientCode = PatientCodeHelper.GenerateProvisional();
            details.IsProvisional = true;
            details.CreatedAt = ClinicClock.UtcNow;
            await _appointmentRepository.AddPatientAsync(details);
            return details;
        }

        // A plan session is booked with the doctor chosen for it in the plan (the planning doctor when none was chosen).
        // The front desk may give it to another doctor only on a day the session's doctor has no free time for it
        // (no shift, on leave or fully booked). Any other booking keeps the doctor that was asked for.
        private static int? SessionServiceWithoutVariant(TreatmentPlanStage? stage) =>
            stage != null && stage.ServiceVariantId == null ? stage.ServiceId : null;

        private async Task<int?> SessionDoctorOrRequestedAsync(TreatmentPlanStage? stage, int? requestedDoctorId, List<BookingLine> lines,
            DateOnly date, long? excludeAppointmentId = null)
        {
            var sessionDoctorId = stage == null ? null : stage.AssignedDoctorId ?? stage.TreatmentPlan?.CreatedByDoctorId;
            if (sessionDoctorId == null)
            {
                return requestedDoctorId;
            }

            if (requestedDoctorId == null || requestedDoctorId == sessionDoctorId)
            {
                return sessionDoctorId;
            }

            var sessionDoctorFree = await FindSlotsAsync(lines, date, sessionDoctorId, excludeAppointmentId, stage);
            ConditionGuard.Ensure(sessionDoctorFree.Count == 0, ErrorConstants.AppointmentMessage.TreatmentStageDoctorMismatch);
            return requestedDoctorId;
        }

        // A session can be booked while its plan is being carried out and the session is not done or cancelled
        private static bool IsOpenSession(TreatmentPlanStage stage) =>
            (stage.TreatmentPlan.Status == TreatmentPlanConstants.Approved || stage.TreatmentPlan.Status == TreatmentPlanConstants.InProgress)
            && (stage.StageStatus == TreatmentPlanConstants.StageStatus.Scheduled || stage.StageStatus == TreatmentPlanConstants.StageStatus.InProgress);

        // "Buổi 4/6": the position among the plan's sessions that are not cancelled
        private static AppointmentPlanSessionResponse? ToPlanSession(TreatmentPlanStage? stage)
        {
            if (stage == null)
            {
                return null;
            }

            // The appointment list loads the plan without its sessions: then the stored number and total are used
            var counted = (stage.TreatmentPlan?.Stages ?? new List<TreatmentPlanStage>())
                .Where(s => s.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled)
                .OrderBy(s => s.StageNumber)
                .ToList();
            var position = counted.FindIndex(s => s.Id == stage.Id);
            return new AppointmentPlanSessionResponse
            {
                TreatmentPlanId = stage.TreatmentPlanId,
                PlanName = stage.TreatmentPlan?.PlanName,
                StageId = stage.Id,
                StageNumber = position >= 0 ? position + 1 : stage.StageNumber,
                StageName = stage.StageName,
                TotalStages = counted.Count > 0 ? counted.Count : stage.TreatmentPlan?.TotalStages ?? 0,
                StageStatus = stage.StageStatus,
                DoctorId = stage.AssignedDoctorId ?? stage.TreatmentPlan?.CreatedByDoctorId
            };
        }

        // Booking email to the patient: "confirmed" when the visit is CONFIRMED, otherwise "request received, we will call".
        // The appointment is already saved, so a failed email is only logged and never undoes it
        private async Task SendBookingEmailAsync(
            Appointment appointment, string? email, string? patientName, IEnumerable<string?> serviceNames, bool confirmed)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                return;
            }

            var services = string.Join(", ", serviceNames);
            var message = confirmed
                ? PatientEmailTemplates.AppointmentConfirmed(patientName, services, appointment.AppointmentDate, appointment.TimeSlotStart)
                : PatientEmailTemplates.AppointmentRequest(patientName, services, appointment.AppointmentDate, appointment.TimeSlotStart);
            var subject = confirmed
                ? PatientEmailTemplates.SubjectAppointmentConfirmed
                : PatientEmailTemplates.SubjectAppointmentRequest;
            try
            {
                await _emailSender.SendEmailAsync(email, subject, message);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not send the booking email for appointment {AppointmentId}", appointment.Id);
            }
        }

        // Confirmation email for an existing appointment (confirmed by the receptionist, rescheduled, follow-up)
        private Task SendConfirmationEmailAsync(Appointment appointment) =>
            SendBookingEmailAsync(appointment, appointment.Patient?.Email, appointment.Patient?.FullName,
                appointment.ServiceItems.Select(i => i.Variant == null
                    ? i.Service?.ServiceName
                    : $"{i.Service?.ServiceName} - {i.Variant.VariantName}"),
                confirmed: true);

        // Re-checks the slot and saves the appointment in one serializable transaction;
        // getPatientAsync runs inside it so a new patient record is saved together with the appointment
        private async Task<(Appointment Appointment, Patient Patient, AvailableSlotResponse Slot)> CreateBookingAsync(
            List<BookingLine> lines, DateOnly date, TimeOnly slotStart, int? doctorId, string? note,
            string? createdByUserId, Func<Task<Patient>> getPatientAsync, long? excludeAppointmentId = null, long? parentAppointmentId = null,
            string initialStatus = AppointmentConstants.PendingStatus, long? treatmentPlanStageId = null, string? idempotencyKey = null)
        {
            var slotMinutes = await GetIntConfigAsync(ConfigKeyConstants.SlotDurationMinutes);

            return await _appointmentRepository.ExecuteSerializableAsync(async () =>
            {
                // Re-check inside the transaction; never trust the slot sent by the client
                var session = await FindSessionAsync(treatmentPlanStageId);
                var candidates = (await FindSlotsAsync(lines, date, doctorId, session: session))
                    .Where(x => x.SlotStart == slotStart)
                    .ToList();
                ConditionGuard.Ensure(candidates.Count > 0, ErrorConstants.AppointmentMessage.SlotNotAvailable);

                var chosen = doctorId.HasValue ? candidates[0] : await PickLeastBusyAsync(candidates, date);
                var patient = await getPatientAsync();

                // One appointment at a time: the earlier one must be completed, cancelled or marked NO_SHOW first.
                // A patient without a record yet (Id 0) cannot have one.
                if (patient.Id != 0)
                {
                    // A plan session the desk arranges may be booked while the patient still has a visit going on (even one
                    // in progress today), as long as the patient is not booked at the same time; self-booking keeps the rule
                    if (treatmentPlanStageId.HasValue)
                    {
                        ConditionGuard.ThrowIf(await _appointmentRepository.HasPatientOverlapAsync(patient.Id, date, chosen.SlotStart, chosen.SlotEnd, excludeAppointmentId),
                            ErrorConstants.AppointmentMessage.PatientTimeOverlap);
                    }
                    else
                    {
                        ConditionGuard.ThrowIf(await _appointmentRepository.HasUnfinishedAppointmentAsync(patient.Id, excludeAppointmentId),
                            ErrorConstants.AppointmentMessage.PatientHasUnfinishedAppointment);
                    }

                    // A patient whose treatment plan is being carried out books only its sessions (and the doctor's follow-up)
                    // until the plan is cancelled; this holds for every way of booking
                    if (!treatmentPlanStageId.HasValue && !parentAppointmentId.HasValue)
                    {
                        await EnsureNoActiveTreatmentPlanAsync(patient.Id);
                    }
                }

                // One appointment per session; checked inside the transaction so two bookings cannot both take it
                if (treatmentPlanStageId.HasValue)
                {
                    ConditionGuard.ThrowIf(await _appointmentRepository.IsTreatmentStageBookedAsync(treatmentPlanStageId.Value, excludeAppointmentId),
                        ErrorConstants.AppointmentMessage.TreatmentStageAlreadyBooked);
                }

                var appointment = new Appointment
                {
                    Patient = patient,
                    DoctorId = chosen.DoctorId,
                    AppointmentType = AppointmentConstants.BookedType,
                    AppointmentDate = date,
                    TimeSlotStart = chosen.SlotStart,
                    TimeSlotEnd = chosen.SlotEnd,
                    // The slot is held, but the receptionist must confirm the booking before it is approved
                    // (a booking made by the receptionist is confirmed at once)
                    Status = initialStatus,
                    Notes = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
                    ParentAppointmentId = parentAppointmentId,
                    TreatmentPlanStageId = treatmentPlanStageId,
                    CreatedAt = ClinicClock.UtcNow,
                    CreatedByUserId = createdByUserId,
                    IdempotencyKey = idempotencyKey,
                    // Saved together with the appointment in the same transaction
                    ServiceItems = lines.Select(l => new AppointmentServiceItem
                    {
                        ServiceId = l.Service.Id,
                        VariantId = l.Variant?.Id,
                        DurationMinutes = l.GetMinutes(slotMinutes),
                        PriceAtBooking = l.Price,
                        CreatedAt = ClinicClock.UtcNow
                    }).ToList()
                };
                await _appointmentRepository.AddAsync(appointment);
                await _appointmentRepository.SaveChangesAsync();

                return (appointment, patient, chosen);
            });
        }

        // Splits each doctor shift into slots and keeps the ones that are free and not too soon
        // excludeAppointmentId: the appointment being rescheduled, so it does not block its own new time
        private async Task<List<AvailableSlotResponse>> FindSlotsAsync(List<BookingLine> lines, DateOnly date, int? doctorId, long? excludeAppointmentId = null, TreatmentPlanStage? session = null)
        {
            var rules = await LoadSlotRulesAsync(lines, session);
            ConditionGuard.Ensure(date >= rules.Today, ErrorConstants.AppointmentMessage.PastDate);
            ConditionGuard.Ensure(date <= rules.LastDay, ErrorConstants.AppointmentMessage.TooFarAhead);

            // Only shifts in the kind of room the services need (a general treatment room when they ask for none)
            var shifts = (await _appointmentRepository.GetDoctorShiftsInRangeAsync(date, date, doctorId))
                .Where(x => x.Room!.RoomType == rules.RequiredRoomType)
                .ToList();

            var doctorIds = shifts.Select(x => x.StaffProfileId).Distinct().ToList();
            var booked = (await _appointmentRepository.GetActiveAppointmentsInRangeAsync(date, date, doctorIds))
                .Where(a => a.Id != excludeAppointmentId)
                .ToList();

            return BuildSlots(date, shifts, booked, rules);
        }

        // Free-slot count of every day from..to for the booking calendar: the same rules as FindSlotsAsync, but the
        // config, the services, the shifts and the appointments are read once for the whole range instead of once a day.
        private async Task<List<AvailableDayResponse>> FindDaysAsync(List<BookingLine> lines, DateOnly from, DateOnly to, int? doctorId, long? excludeAppointmentId = null, TreatmentPlanStage? session = null)
        {
            ConditionGuard.Ensure(from <= to, ErrorConstants.AppointmentMessage.DateRangeInvalid);
            var rules = await LoadSlotRulesAsync(lines, session);
            // Days outside the bookable window have no slot: only today..last bookable day is computed
            var first = from < rules.Today ? rules.Today : from;
            var last = to > rules.LastDay ? rules.LastDay : to;
            if (first > last)
            {
                return new List<AvailableDayResponse>();
            }
            ConditionGuard.Ensure(last.DayNumber - first.DayNumber < AppointmentConstants.AvailableDaysMaxRange,
                ErrorConstants.AppointmentMessage.DateRangeTooLong);

            var shifts = (await _appointmentRepository.GetDoctorShiftsInRangeAsync(first, last, doctorId))
                .Where(x => x.Room!.RoomType == rules.RequiredRoomType)
                .ToList();
            var doctorIds = shifts.Select(x => x.StaffProfileId).Distinct().ToList();
            var booked = doctorIds.Count == 0
                ? new List<Appointment>()
                : (await _appointmentRepository.GetActiveAppointmentsInRangeAsync(first, last, doctorIds))
                    .Where(a => a.Id != excludeAppointmentId)
                    .ToList();
            var shiftsByDay = shifts.ToLookup(x => x.ScheduleDate);
            var bookedByDay = booked.ToLookup(x => x.AppointmentDate);

            var days = new List<AvailableDayResponse>();
            for (var date = first; date <= last; date = date.AddDays(1))
            {
                var dayShifts = shiftsByDay[date].ToList();
                // Every free doctor at a start time is one free slot: 14:00 with two doctors free counts 2
                var slots = BuildSlots(date, dayShifts, bookedByDay[date].ToList(), rules);
                days.Add(new AvailableDayResponse
                {
                    Date = date,
                    FreeSlotCount = slots.Count,
                    IsWorkingDay = dayShifts.Count > 0,
                    FirstSlotStart = slots.Count > 0 ? slots[0].SlotStart : null
                });
            }

            return days;
        }

        // What decides the slots, read once per request
        // Hours: the clinic's opening hours and lunch break; a slot is offered only inside them, whatever the shift says
        private sealed record SlotRules(DateOnly Today, DateOnly LastDay, int SlotMinutes, DateTime EarliestStart, TimeSpan Duration, string RequiredRoomType)
        {
            public ClinicHours Hours { get; init; } = ClinicHours.Default;
        }

        // Opening hours (8h–19h) with a lunch break (12h–13h30) by default; each can be changed in the settings
        public sealed record ClinicHours(TimeOnly Open, TimeOnly Close, TimeOnly BreakStart, TimeOnly BreakEnd)
        {
            public static readonly ClinicHours Default = new(new TimeOnly(8, 0), new TimeOnly(19, 0), new TimeOnly(12, 0), new TimeOnly(13, 30));

            // The slot start..end lies inside opening hours and does not touch the break (end wrapped past midnight is out)
            public bool Allows(TimeOnly start, TimeOnly end) =>
                end > start && start >= Open && end <= Close && !(start < BreakEnd && BreakStart < end);
        }

        private async Task<ClinicHours> LoadClinicHoursAsync()
        {
            async Task<TimeOnly> Read(string key, TimeOnly fallback) =>
                TimeOnly.TryParseExact(await GetConfigValueAsync(key), "HH:mm", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var time) ? time : fallback;

            var d = ClinicHours.Default;
            var hours = new ClinicHours(
                await Read(ConfigKeyConstants.ClinicWorkStartTime, d.Open),
                await Read(ConfigKeyConstants.ClinicWorkEndTime, d.Close),
                await Read(ConfigKeyConstants.ClinicBreakStartTime, d.BreakStart),
                await Read(ConfigKeyConstants.ClinicBreakEndTime, d.BreakEnd));
            // Settings that make no sense fall back to the default hours rather than closing every slot
            return hours.Open < hours.Close && hours.BreakStart <= hours.BreakEnd ? hours : d;
        }

        private async Task<SlotRules> LoadSlotRulesAsync(List<BookingLine> lines, TreatmentPlanStage? session)
        {
            var slotMinutes = await GetIntConfigAsync(ConfigKeyConstants.SlotDurationMinutes);
            var today = DateOnly.FromDateTime(ClinicClock.Today);
            var maxDaysAhead = await GetIntConfigAsync(ConfigKeyConstants.BookingMaxDaysAhead);
            var minHoursAhead = await GetIntConfigAsync(ConfigKeyConstants.BookingMinHoursAhead);
            return new SlotRules(
                today,
                today.AddDays(maxDaysAhead),
                // BR-SCH-01: start times one slot apart from the shift start
                slotMinutes,
                ClinicClock.Now.AddHours(minHoursAhead),
                TimeSpan.FromMinutes(HeldMinutesOf(lines, session, slotMinutes)),
                RoomTypeOf(lines.Select(l => l.Service.RequiredRoomType), session != null))
            {
                Hours = await LoadClinicHoursAsync()
            };
        }

        // BR-SCH-02: an exam visit or routine follow-up holds one slot, whatever needs the patient picked.
        // BR-SCH-03: a plan session holds the time its doctor set, rounded up to whole slots; without one, the session
        // service's estimate is the hint; with neither, one slot.
        private static int HeldMinutesOf(List<BookingLine> lines, TreatmentPlanStage? session, int slotMinutes)
        {
            if (session == null)
            {
                return slotMinutes;
            }

            var minutes = session.DurationMinutes
                ?? lines.FirstOrDefault(l => l.Service.Id == session.ServiceId)?.GetMinutes(slotMinutes)
                ?? slotMinutes;
            return SlotTimeHelper.HeldMinutes(minutes, slotMinutes);
        }

        // The open plan session a staff booking is for; null when none is given
        private async Task<TreatmentPlanStage?> FindSessionAsync(long? stageId)
        {
            if (!stageId.HasValue)
            {
                return null;
            }

            var stage = await _appointmentRepository.GetTreatmentStageAsync(stageId.Value);
            ConditionGuard.Ensure<NotFoundException>(stage != null, ErrorConstants.AppointmentMessage.TreatmentStageNotFound);
            return stage;
        }

        // The free slots of one day: each slot of each shift that fits the total time, is not taken and is not too soon
        private static List<AvailableSlotResponse> BuildSlots(DateOnly date, List<StaffSchedule> shifts, List<Appointment> booked, SlotRules rules)
        {
            var slots = new List<AvailableSlotResponse>();
            foreach (var shift in shifts)
            {
                for (var start = shift.ShiftStart; ; start = start.AddMinutes(rules.SlotMinutes))
                {
                    var end = start.Add(rules.Duration);
                    // TimeOnly wraps at midnight, so "end < start" also means past the shift
                    if (end < start || end > shift.ShiftEnd)
                    {
                        break;
                    }

                    // Only inside the clinic's opening hours, never across the lunch break
                    if (!rules.Hours.Allows(start, end))
                    {
                        continue;
                    }

                    var isTaken = booked.Any(a => a.DoctorId == shift.StaffProfileId
                        && a.TimeSlotStart < end && start < a.TimeSlotEnd);
                    var isTooSoon = date.ToDateTime(start) < rules.EarliestStart;

                    if (!isTaken && !isTooSoon)
                    {
                        slots.Add(new AvailableSlotResponse
                        {
                            DoctorId = shift.StaffProfileId,
                            DoctorName = shift.StaffProfile.FullName,
                            Date = date,
                            SlotStart = start,
                            SlotEnd = end
                        });
                    }
                }
            }

            return slots.OrderBy(x => x.SlotStart).ThenBy(x => x.DoctorId).ToList();
        }

        // AC5: when the patient picks no doctor, choose the one with the fewest appointments that day
        private async Task<AvailableSlotResponse> PickLeastBusyAsync(List<AvailableSlotResponse> candidates, DateOnly date)
        {
            var doctorIds = candidates.Select(x => x.DoctorId).Distinct().ToList();
            var booked = await _appointmentRepository.GetActiveAppointmentsInRangeAsync(date, date, doctorIds);

            // Only the bookings in the same half of the day (morning or afternoon) as the slot count, so a doctor
            // working both halves is not held busier than one working a single half
            static bool IsMorning(TimeOnly time) => time < LeaveRequestConstants.AfternoonStartsAt;

            return candidates
                .OrderBy(c => booked.Count(a => a.DoctorId == c.DoctorId
                    && a.TimeSlotStart.HasValue
                    && IsMorning(a.TimeSlotStart.Value) == IsMorning(c.SlotStart)))
                .ThenBy(c => c.DoctorId)
                .First();
        }

        // One bookable line: a whole service, or one variant of a service
        private sealed record BookingLine(Service Service, ServiceVariant? Variant)
        {
            public string DisplayName => Variant == null
                ? Service.ServiceName
                : $"{Service.ServiceName} - {Variant.VariantName}";

            // A variant is priced as its own line, so it never falls back to the service's price
            public decimal Price => Variant?.ReferencePrice ?? Service.ReferencePrice;

            // A line without an estimate takes one slot
            public int GetMinutes(int slotMinutes) =>
                (Variant != null ? Variant.EstimatedMinutes : Service.EstimatedMinutes) ?? slotMinutes;
        }

        // "Service" or "Service - Variant" of each line, for the audit log
        private static List<string> DescribeServices(IEnumerable<AppointmentServiceItem> items) =>
            items.Select(i => i.Variant == null ? i.Service?.ServiceName ?? i.ServiceId.ToString() : $"{i.Service?.ServiceName} - {i.Variant.VariantName}").ToList();

        // The general exam comes first, then the services and variants the patient picked, without duplicates.
        // sessionServiceWithoutVariant: the service of a plan session saved without a kind (a plan made before the service
        // had kinds): booking that session does not ask for a kind the plan never chose.
        private async Task<List<BookingLine>> ResolveBookingLinesAsync(
            IReadOnlyCollection<int> pickedServiceIds, IReadOnlyCollection<int> pickedVariantIds, int? sessionServiceWithoutVariant = null)
        {
            var examServiceCode = await GetStringConfigAsync(ConfigKeyConstants.GeneralExamServiceCode);
            var exam = await _serviceRepository.GetByCodeAsync(examServiceCode);
            ConditionGuard.Ensure(exam != null && exam.IsActive, ErrorConstants.AppointmentMessage.GeneralExamServiceMissing);

            var variantIds = pickedVariantIds.Distinct().ToList();
            var variants = await _appointmentRepository.GetVariantsByIdsAsync(variantIds);
            ConditionGuard.Ensure<NotFoundException>(variants.Count == variantIds.Count, ErrorConstants.AppointmentMessage.VariantNotFound);

            // An old appointment can hold a variant that was switched off because its service no longer has variants;
            // moving that appointment books the service itself. Any other inactive variant is refused.
            var retired = variants.Where(v => !v.IsActive).ToList();
            if (retired.Count > 0)
            {
                var owners = await _appointmentRepository.GetServicesByIdsAsync(retired.Select(v => v.ServiceId).Distinct().ToList());
                ConditionGuard.Ensure(retired.All(v => owners.Any(s => s.Id == v.ServiceId && s.IsActive && !s.Variants.Any())),
                    ErrorConstants.AppointmentMessage.VariantInactive);
                variants = variants.Except(retired).ToList();
                variantIds = variantIds.Where(id => variants.Any(v => v.Id == id)).ToList();
            }
            ConditionGuard.Ensure(variants.All(v => v.Service.IsActive), ErrorConstants.AppointmentMessage.VariantInactive);

            // A variant line already carries its service, so the same service sent on its own is not a second line
            var variantServiceIds = variants.Select(v => v.ServiceId).ToHashSet();
            var pickedIds = pickedServiceIds.Concat(retired.Select(v => v.ServiceId))
                .Where(id => id != exam!.Id && !variantServiceIds.Contains(id))
                .Distinct()
                .ToList();
            var picked = await _appointmentRepository.GetServicesByIdsAsync(pickedIds);
            ConditionGuard.Ensure<NotFoundException>(picked.Count == pickedIds.Count, ErrorConstants.AppointmentMessage.ServiceNotFound);
            ConditionGuard.Ensure(picked.All(s => s.IsActive), ErrorConstants.AppointmentMessage.ServiceInactive);

            // A service that has active variants is booked through exactly one of them, never on its own
            var serviceNeedingVariant = picked.FirstOrDefault(s => s.Id != sessionServiceWithoutVariant && s.Variants.Any(v => v.IsActive));
            ConditionGuard.Ensure(serviceNeedingVariant == null,
                string.Format(ErrorConstants.AppointmentMessage.VariantRequired, serviceNeedingVariant?.ServiceName));
            var serviceWithManyVariants = variants.GroupBy(v => v.ServiceId).FirstOrDefault(g => g.Count() > 1);
            ConditionGuard.Ensure(serviceWithManyVariants == null,
                string.Format(ErrorConstants.AppointmentMessage.OneVariantPerService, serviceWithManyVariants?.First().Service.ServiceName));

            // Keep the order the patient chose; a variant is a separate line next to its service
            var lines = new List<BookingLine> { new(exam!, null) };
            lines.AddRange(pickedIds.Select(id => new BookingLine(picked.First(s => s.Id == id), null)));
            lines.AddRange(variantIds.Select(id =>
            {
                var variant = variants.First(v => v.Id == id);
                return new BookingLine(variant.Service, variant);
            }));

            // Services done in another kind of room (imaging) never block a booking: see RoomTypeOf
            return lines;
        }

        // Settings already read in this request (the service is scoped): booking reads the slot length more than once
        private readonly Dictionary<string, string?> _configCache = new();

        private async Task<string?> GetConfigValueAsync(string configKey)
        {
            if (!_configCache.TryGetValue(configKey, out var value))
            {
                value = await _appointmentRepository.GetConfigValueAsync(configKey);
                _configCache[configKey] = value;
            }
            return value;
        }

        // Admin setting; a missing or bad value falls back to the old fixed 1 hour
        public static int ConfirmCutoffHoursOf(string? value)
        {
            return int.TryParse(value, out var hours) && hours >= 0 ? hours : AppointmentConstants.DefaultConfirmCutoffHours;
        }

        private async Task<string> GetStringConfigAsync(string configKey)
        {
            var value = await GetConfigValueAsync(configKey);
            ConditionGuard.Ensure(!string.IsNullOrWhiteSpace(value),
                string.Format(ErrorConstants.AppointmentMessage.ConfigMissing, configKey));
            return value!;
        }


        private async Task<int> GetIntConfigAsync(string configKey)
        {
            var value = await GetConfigValueAsync(configKey);
            ConditionGuard.Ensure(int.TryParse(value, out var result),
                string.Format(ErrorConstants.AppointmentMessage.ConfigMissing, configKey));
            return result;
        }


        private static AppointmentResponse ToResponse(Appointment appointment, Patient patient,
            AvailableSlotResponse slot, List<BookingLine> lines)
        {
            return new AppointmentResponse
            {
                Id = appointment.Id,
                PatientId = patient.Id,
                PatientCode = patient.PatientCode,
                PatientProvisional = patient.IsProvisional,
                PatientName = patient.FullName,
                PatientPhoneNumber = PhoneNumberHelper.Mask(patient.PhoneNumber ?? string.Empty),
                DoctorId = slot.DoctorId,
                DoctorName = slot.DoctorName,
                // Kept for the current frontend: the first service (the general exam)
                ServiceId = lines[0].Service.Id,
                ServiceName = lines[0].Service.ServiceName,
                Services = appointment.ServiceItems.Select(item => new AppointmentServiceResponse
                {
                    ServiceId = item.ServiceId,
                    ServiceName = lines.First(l => l.Service.Id == item.ServiceId).Service.ServiceName,
                    VariantId = item.VariantId,
                    VariantName = lines.FirstOrDefault(l => l.Variant?.Id == item.VariantId && item.VariantId != null)?.Variant?.VariantName,
                    DurationMinutes = item.DurationMinutes,
                    PriceAtBooking = item.PriceAtBooking
                }).ToList(),
                RequiredRoomType = RoomTypeOf(lines.Select(l => l.Service.RequiredRoomType), appointment.TreatmentPlanStageId.HasValue),
                AppointmentType = appointment.AppointmentType,
                AppointmentDate = appointment.AppointmentDate,
                TimeSlotStart = slot.SlotStart,
                TimeSlotEnd = slot.SlotEnd,
                Status = appointment.Status,
                Notes = appointment.Notes,
                CreatedAt = appointment.CreatedAt,
                ParentAppointmentId = appointment.ParentAppointmentId,
                BookedByPatient = AppointmentOwnershipHelper.IsBookedByPatient(appointment),
                ExaminationId = appointment.Examination?.Id,
                ExaminationStatus = appointment.Examination?.ExaminationStatus,
                FollowUp = appointment.Examination.ToFollowUpSummary()
            };
        }

        public async Task<PagedResult<AppointmentResponse>> GetAppointmentsAsync(AppointmentQueryParameters query, CancellationToken cancellationToken = default)
        {
            var pagedResult = await _appointmentRepository.GetAppointmentsAsync(query, cancellationToken);
            var mappedItems = pagedResult.Items.Select(MapToResponse).ToList();
            return new PagedResult<AppointmentResponse>(mappedItems, pagedResult.TotalCount, pagedResult.PageNumber, pagedResult.PageSize);
        }

        // Waiting order: booked patients on time (by booked time), then booked patients who came late (by check-in time),
        // then walk-ins (by check-in time). Only the order of people who are waiting; nobody who is already being seen moves
        public async Task<List<WaitingListItemResponse>> GetWaitingListAsync(int? doctorId, string? doctorUserId, CancellationToken cancellationToken = default)
        {
            if (doctorUserId != null)
            {
                var ownDoctorId = await _appointmentRepository.GetStaffProfileIdByUserIdAsync(doctorUserId);
                ConditionGuard.Ensure<NotFoundException>(ownDoctorId != null, ErrorConstants.AppointmentMessage.DoctorProfileNotFound);
                doctorId = ownDoctorId;
            }

            var lateMinutes = await GetIntConfigAsync(ConfigKeyConstants.CheckInLateMinutes);
            var today = DateOnly.FromDateTime(ClinicClock.Today);
            var waiting = await _appointmentRepository.GetWaitingAppointmentsAsync(today, doctorId, cancellationToken);

            // A doctor sees the waiting list only while on shift (started and not ended); off duty, only the patients
            // already examined (back from the X-ray) are listed
            if (doctorUserId != null && doctorId.HasValue && _queueService != null
                && await _queueService.IsDoctorOffDutyAsync(doctorId.Value, cancellationToken))
            {
                waiting = waiting.Where(a => a.Examination != null).ToList();
            }

            // Same order as "call next" (QueueService), so the patient on top is the one who is called
            return WaitingOrder.Sort(waiting, a => a, WaitingOrder.SkipCountOf, lateMinutes)
                .Select(a => (Appointment: a, Group: WaitingOrder.GetGroup(a, lateMinutes)))
                .Select((x, index) => new WaitingListItemResponse
                {
                    Position = index + 1,
                    AppointmentId = x.Appointment.Id,
                    PatientId = x.Appointment.PatientId,
                    PatientCode = x.Appointment.Patient?.PatientCode ?? string.Empty,
                    PatientName = x.Appointment.Patient?.FullName ?? string.Empty,
                    DoctorId = x.Appointment.DoctorId,
                    DoctorName = x.Appointment.Doctor?.FullName,
                    AppointmentType = x.Appointment.AppointmentType,
                    TimeSlotStart = x.Appointment.TimeSlotStart,
                    CheckInAt = x.Appointment.CheckInAt,
                    RoomId = GetCurrentRoom(x.Appointment)?.Id,
                    RoomName = GetCurrentRoom(x.Appointment)?.RoomName,
                    Priority = x.Appointment.Priority,
                    PriorityReason = x.Appointment.PriorityReason,
                    RequiredRoomType = RoomTypeOf(x.Appointment),
                    PatientPhoneNumber = x.Appointment.Patient?.PhoneNumber,
                    PatientAllergies = x.Appointment.Patient?.MedicalProfiles
                        .Where(m => m.RecordType == PatientConstants.MedicalProfile.AllergyType
                            && m.Status == PatientConstants.MedicalProfile.ActiveStatus)
                        .Select(m => m.Title)
                        .ToList() ?? new List<string>(),
                    SkipCount = WaitingOrder.SkipCountOf(x.Appointment),
                    IsLate = x.Group == WaitingOrder.LateGroup,
                    IsPriorityReturn = WaitingOrder.IsBackFromImaging(x.Appointment),
                    Services = x.Appointment.ServiceItems
                        .Select(i => i.Variant == null ? i.Service.ServiceName : $"{i.Service.ServiceName} - {i.Variant.VariantName}")
                        .ToList()
                })
                .ToList();
        }

        public async Task<PagedResult<AppointmentResponse>> GetMyAppointmentsAsync(AppointmentQueryParameters query, string userId, CancellationToken cancellationToken = default)
        {
            // The account's own profile, or one of its family members when PatientId is sent; anyone else's is "not found"
            var patient = await _appointmentRepository.GetAccessiblePatientAsync(userId, query.PatientId);
            ConditionGuard.Ensure<NotFoundException>(patient != null, ErrorConstants.AppointmentMessage.PatientProfileNotFound);

            query.PatientId = patient!.Id;
            return await GetAppointmentsAsync(query, cancellationToken);
        }

        public async Task<AppointmentResponse> GetAppointmentByIdAsync(long id, string? ownerUserId, CancellationToken cancellationToken = default)
        {
            var appointment = await _appointmentRepository.GetByIdWithDetailsAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);
            EnsureOwnedBy(appointment!, ownerUserId);

            var response = MapToResponse(appointment!);
            response.QueueNumber = await GetQueueNumberAsync(appointment!, cancellationToken);
            return response;
        }

        // Only while the patient is in the clinic for this visit; the entry is closed once the examination is done
        private async Task<int?> GetQueueNumberAsync(Appointment appointment, CancellationToken cancellationToken)
        {
            var inClinic = appointment.Status == AppointmentConstants.CheckedInStatus || appointment.Status == AppointmentConstants.InServiceStatus;
            if (!inClinic || _queueService == null)
            {
                return null;
            }

            var entry = await _queueService.GetActiveEntryAsync(appointment.Id, QueueConstants.ExaminationType, cancellationToken)
                ?? await _queueService.GetActiveEntryAsync(appointment.Id, QueueConstants.MinorSurgeryType, cancellationToken);
            return entry?.QueueNumber;
        }

        public async Task<AppointmentResponse> CancelAppointmentAsync(long id, CancelAppointmentRequest request, string? userId, string? ownerUserId, CancellationToken cancellationToken = default)
        {
            ConditionGuard.Ensure(!string.IsNullOrWhiteSpace(request?.Reason), ErrorConstants.AppointmentMessage.ReasonRequired);

            var appointment = await _appointmentRepository.GetByIdWithDetailsAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);
            EnsureOwnedBy(appointment!, ownerUserId);

            ConditionGuard.ThrowIf(!IsOpen(appointment!), ErrorConstants.AppointmentMessage.OnlyOpenCanBeCancelled);

            // Staff can cancel at any time (a patient may phone just before the visit).
            // A patient can cancel online only a booking of their own that still waits for confirmation, before the cutoff;
            // once confirmed only the front desk changes it; a visit the clinic arranged goes through a change request
            if (ownerUserId != null)
            {
                ConditionGuard.Ensure(AppointmentOwnershipHelper.IsBookedByPatient(appointment!), ErrorConstants.AppointmentMessage.ArrangedByClinic);
                ConditionGuard.ThrowIf(appointment!.Status == AppointmentConstants.ConfirmedStatus, ErrorConstants.AppointmentMessage.ConfirmedChangedByClinicOnly);
                await EnsureBeforeCutoffAsync(appointment!, ErrorConstants.AppointmentMessage.CancelDeadlinePassed);
            }

            var oldStatus = appointment!.Status;
            appointment.Status = AppointmentConstants.CancelledStatus;
            appointment.CancellationReason = request!.Reason.Trim();
            appointment.CancelledAt = ClinicClock.UtcNow;
            appointment.CancelledByUserId = userId;
            appointment.UpdatedAt = ClinicClock.UtcNow;

            // If this appointment was a follow-up appointment, release the active link on the original examination
            if (appointment.ParentAppointment?.Examination != null && appointment.ParentAppointment.Examination.FollowUpAppointmentId == appointment.Id)
            {
                appointment.ParentAppointment.Examination.FollowUpAppointmentId = null;
                appointment.ParentAppointment.Examination.UpdatedAt = ClinicClock.UtcNow;
            }

            await _appointmentRepository.UpdateAsync(appointment);
            // Came to pay the exam fee and then cancelled: the unpaid invoice goes too
            await ExamFee.CloseUnpaidAsync(_cashierRepository, appointment.Id, cancellationToken);
            await _auditLogService.LogAsync(AuditConstants.AppointmentCancelled, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                new { Status = oldStatus }, new { appointment.Status }, appointment.CancellationReason);

            var cancelArgs = new object[] { Hm(appointment.TimeSlotStart), Dmy(appointment.AppointmentDate), appointment.CancellationReason };
            if (ownerUserId != null)
            {
                // The patient cancelled online: the desk should know the slot is free
                await NotifyAsync(n => n.NotifyRolesAsync(new[] { RoleConstants.ReceptionistRole },
                    new NotificationContent(NotificationConstants.Text.PatientCancelledTitle,
                        string.Format(NotificationConstants.Text.PatientCancelledMessage, cancelArgs),
                        NotificationConstants.Reference.Appointment, appointment.Id.ToString()), cancellationToken: cancellationToken));
            }
            else
            {
                await NotifyAsync(n => n.NotifyPatientAsync(appointment.PatientId,
                    new NotificationContent(NotificationConstants.Text.AppointmentCancelledTitle, string.Format(NotificationConstants.Text.AppointmentCancelledMessage, cancelArgs),
                        NotificationConstants.Reference.Appointment, appointment.Id.ToString()), cancellationToken));
            }

            return MapToResponse(appointment);
        }

        public async Task<AppointmentResponse> RescheduleAppointmentAsync(long id, RescheduleAppointmentRequest request, string? ownerUserId, CancellationToken cancellationToken = default)
        {
            var appointment = await _appointmentRepository.GetByIdWithDetailsAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);
            EnsureOwnedBy(appointment!, ownerUserId);

            ConditionGuard.ThrowIf(!IsOpen(appointment!), ErrorConstants.AppointmentMessage.OnlyOpenCanBeRescheduled);
            // Moving a visit that is not a session of the plan (nor its follow-up) counts as booking a new one
            if (!appointment!.TreatmentPlanStageId.HasValue && !appointment.ParentAppointmentId.HasValue)
            {
                await EnsureNoActiveTreatmentPlanAsync(appointment.PatientId);
            }

            var isPatient = ownerUserId != null;
            if (isPatient)
            {
                // Only their own booking; a visit the clinic arranged goes through a change request
                ConditionGuard.Ensure(AppointmentOwnershipHelper.IsBookedByPatient(appointment!), ErrorConstants.AppointmentMessage.ArrangedByClinic);
                // Only a booking that still waits for confirmation can be moved online, before the cutoff;
                // once confirmed only the front desk changes it
                ConditionGuard.ThrowIf(appointment!.Status == AppointmentConstants.ConfirmedStatus, ErrorConstants.AppointmentMessage.ConfirmedChangedByClinicOnly);
                await EnsureBeforeCutoffAsync(appointment!, ErrorConstants.AppointmentMessage.RescheduleDeadlinePassed);
            }
            // Moved by the patient: still waits for confirmation. Moved by staff: confirmed (they talked to the patient).
            var confirmAfterMove = !isPatient;

            // New services sent: checked like a booking. None sent: the services stay, so the new slot must fit the same
            // total time and room type
            var changeServices = request.ServiceId != null || request.VariantId != null;
            var lines = changeServices
                ? await ResolveBookingLinesAsync(request.ServiceId ?? new List<int>(), request.VariantId ?? new List<int>())
                : appointment!.ServiceItems.Select(i => new BookingLine(i.Service, i.Variant)).ToList();
            ConditionGuard.Ensure(lines.Count > 0, ErrorConstants.AppointmentMessage.ServiceNotFound);
            var slotMinutes = changeServices ? await GetIntConfigAsync(ConfigKeyConstants.SlotDurationMinutes) : 0;
            var servicesBefore = DescribeServices(appointment!.ServiceItems);

            var date = request.Date!.Value;
            var slotStart = request.SlotStart!.Value;
            var before = new { appointment.Status, appointment.AppointmentDate, appointment.TimeSlotStart, appointment.TimeSlotEnd, appointment.DoctorId };

            // A plan session stays with the doctor chosen for it, unless that doctor has no free time that day
            var doctorId = await SessionDoctorOrRequestedAsync(appointment.TreatmentPlanStage, request.DoctorId, lines, date, appointment.Id);

            var chosen = await _appointmentRepository.ExecuteSerializableAsync(async () =>
            {
                // Re-check inside the transaction; never trust the slot sent by the client
                var candidates = (await FindSlotsAsync(lines, date, doctorId, excludeAppointmentId: appointment.Id, session: appointment.TreatmentPlanStage))
                    .Where(x => x.SlotStart == slotStart)
                    .ToList();
                ConditionGuard.Ensure(candidates.Count > 0, ErrorConstants.AppointmentMessage.SlotNotAvailable);

                // No doctor sent: keep the current doctor when free, otherwise take the least busy one
                var slot = doctorId.HasValue
                    ? candidates[0]
                    : candidates.FirstOrDefault(c => c.DoctorId == appointment.DoctorId)
                        ?? await PickLeastBusyAsync(candidates, date);

                // The patient cannot be in two places at once: the new time must not overlap another of their own
                // appointments (a session of their plan included); relatives are separate patients and are not counted
                ConditionGuard.ThrowIf(await _appointmentRepository.HasPatientOverlapAsync(appointment.PatientId, date, slot.SlotStart, slot.SlotEnd, appointment.Id),
                    ErrorConstants.AppointmentMessage.PatientTimeOverlap);

                appointment.AppointmentDate = date;
                appointment.TimeSlotStart = slot.SlotStart;
                appointment.TimeSlotEnd = slot.SlotEnd;
                appointment.DoctorId = slot.DoctorId;
                // Came to the desk to pay and then moved the visit: no longer waiting at the desk
                appointment.CheckInAt = null;
                if (changeServices)
                {
                    // Price and time copied now, like a new booking
                    _appointmentRepository.ReplaceServiceItems(appointment, lines.Select(l => new AppointmentServiceItem
                    {
                        AppointmentId = appointment.Id,
                        ServiceId = l.Service.Id,
                        VariantId = l.Variant?.Id,
                        DurationMinutes = l.GetMinutes(slotMinutes),
                        PriceAtBooking = l.Price,
                        CreatedAt = ClinicClock.UtcNow
                    }));
                }
                appointment.Status = confirmAfterMove ? AppointmentConstants.ConfirmedStatus : AppointmentConstants.PendingStatus;
                appointment.UpdatedAt = ClinicClock.UtcNow;

                // Keep parent examination's follow-up date in sync with the rescheduled appointment date
                if (appointment.ParentAppointment?.Examination != null && appointment.ParentAppointment.Examination.FollowUpAppointmentId == appointment.Id)
                {
                    appointment.ParentAppointment.Examination.FollowUpDate = date;
                    appointment.ParentAppointment.Examination.UpdatedAt = ClinicClock.UtcNow;
                }

                await _appointmentRepository.UpdateAsync(appointment);
                return slot;
            });

            if (changeServices)
            {
                // The new lines only carry ids; read the appointment again for the service names of the answer
                appointment = await _appointmentRepository.GetByIdWithDetailsAsync(id, cancellationToken) ?? appointment;
            }

            var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
            await _auditLogService.LogAsync(AuditConstants.AppointmentRescheduled, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                new { before.Status, before.AppointmentDate, before.TimeSlotStart, before.TimeSlotEnd, before.DoctorId, Services = servicesBefore },
                new { appointment.Status, appointment.AppointmentDate, appointment.TimeSlotStart, appointment.TimeSlotEnd, appointment.DoctorId, Services = DescribeServices(appointment.ServiceItems) },
                reason);

            if (confirmAfterMove)
            {
                await SendConfirmationEmailAsync(appointment);
            }

            if (isPatient)
            {
                // The desk calls the patient to confirm the new time. The doctor is not told: a visit the patient moves
                // waits for the receptionist again
                await NotifyAsync(n => n.NotifyRolesAsync(new[] { RoleConstants.ReceptionistRole },
                    Content(NotificationConstants.Text.PatientRescheduledTitle, NotificationConstants.Text.PatientRescheduledMessage, appointment), cancellationToken: cancellationToken));
            }
            else
            {
                await NotifyAsync(n => n.NotifyPatientAsync(appointment.PatientId, RescheduledContent(appointment, reason), cancellationToken));
                await NotifyDoctorOfNewAppointmentAsync(appointment);
                // The doctor who had a confirmed visit at the old time no longer has it
                if (before.Status == AppointmentConstants.ConfirmedStatus && before.DoctorId.HasValue && before.DoctorId != appointment.DoctorId)
                {
                    await NotifyAsync(n => n.NotifyStaffAsync(before.DoctorId,
                        new NotificationContent(NotificationConstants.Text.AppointmentMovedAwayTitle,
                            string.Format(NotificationConstants.Text.AppointmentMovedAwayMessage, Hm(before.TimeSlotStart), Dmy(before.AppointmentDate)),
                            NotificationConstants.Reference.Appointment, appointment.Id.ToString()), cancellationToken));
                }
            }

            var rescheduled = MapToResponse(appointment);
            rescheduled.DoctorId = chosen.DoctorId;
            rescheduled.DoctorName = chosen.DoctorName;
            return rescheduled;
        }

        // The new time, and the reason when the clinic gave one (no doctor name in an in-app text)
        private static NotificationContent RescheduledContent(Appointment appointment, string? reason)
        {
            var message = string.Format(NotificationConstants.Text.AppointmentRescheduledMessage, Hm(appointment.TimeSlotStart), Dmy(appointment.AppointmentDate));
            if (reason != null)
            {
                message += string.Format(NotificationConstants.Text.AppointmentRescheduledReasonSuffix, reason);
            }
            return new NotificationContent(NotificationConstants.Text.AppointmentRescheduledTitle, message, NotificationConstants.Reference.Appointment, appointment.Id.ToString());
        }

        public async Task<AppointmentResponse> ConfirmAppointmentAsync(long id, CancellationToken cancellationToken = default)
        {
            var appointment = await _appointmentRepository.GetByIdWithDetailsAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);

            ConditionGuard.ThrowIf(appointment!.Status != AppointmentConstants.PendingStatus, ErrorConstants.AppointmentMessage.OnlyPendingCanBeConfirmed);
            // The desk confirms an online booking at least ConfirmCutoffHours before its time; later ones are cancelled by PendingExpiryBackgroundService
            var visitAt = appointment.AppointmentDate.ToDateTime(appointment.TimeSlotStart ?? TimeOnly.MinValue);
            var cutoffHours = ConfirmCutoffHoursOf(await GetConfigValueAsync(ConfigKeyConstants.BookingConfirmCutoffHours));
            ConditionGuard.ThrowIf(ClinicClock.Now > visitAt.AddHours(-cutoffHours),
                string.Format(ErrorConstants.AppointmentMessage.ConfirmTooLate, cutoffHours));

            var oldStatus = appointment.Status;
            appointment.Status = AppointmentConstants.ConfirmedStatus;
            appointment.UpdatedAt = ClinicClock.UtcNow;

            await _appointmentRepository.UpdateAsync(appointment);
            await _auditLogService.LogAsync(AuditConstants.AppointmentConfirmed, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                new { Status = oldStatus }, new { appointment.Status });
            await SendConfirmationEmailAsync(appointment);
            await NotifyAsync(n => n.NotifyPatientAsync(appointment.PatientId,
                Content(NotificationConstants.Text.AppointmentConfirmedTitle, NotificationConstants.Text.AppointmentConfirmedMessage, appointment), cancellationToken));
            // A booking the patient (or a guest) made online is never announced to the doctor, not even once confirmed;
            // a visit the clinic arranged (a follow-up) still is
            if (!AppointmentOwnershipHelper.IsBookedByPatient(appointment))
            {
                await NotifyDoctorOfNewAppointmentAsync(appointment);
            }

            return MapToResponse(appointment);
        }

        public async Task<AppointmentResponse> CheckInAppointmentAsync(long id, CheckInRequest? request, CancellationToken cancellationToken = default)
        {
            var appointment = await _appointmentRepository.GetByIdWithDetailsAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);

            // The receptionist confirms the booking first (this is also what filters out fake bookings)
            ConditionGuard.ThrowIf(appointment!.Status == AppointmentConstants.PendingStatus, ErrorConstants.AppointmentMessage.CheckInNeedsConfirmation);
            ConditionGuard.ThrowIf(appointment.Status != AppointmentConstants.ConfirmedStatus, ErrorConstants.AppointmentMessage.OnlyConfirmedCanBeCheckedIn);
            // Check-in only on the day; the waiting order decides who is seen first
            ConditionGuard.ThrowIf(appointment.AppointmentDate != DateOnly.FromDateTime(ClinicClock.Today), ErrorConstants.AppointmentMessage.CheckInWrongDay);
            // Any time that day, however early or late: a patient who comes early is checked in at once

            var priority = request?.Priority ?? PriorityConstants.Normal;
            EnsureValidPriority(priority, request?.Reason);

            // The booked doctor cannot see the patient today and the patient chose another doctor working today
            var oldDoctorId = appointment.DoctorId;
            var doctorName = appointment.Doctor?.FullName;
            Room? room;
            var newDoctorId = request?.DoctorId;
            var doctorChanged = newDoctorId.HasValue && newDoctorId != appointment.DoctorId;
            if (doctorChanged)
            {
                var shift = await FindDoctorShiftAsync(newDoctorId!.Value, appointment.AppointmentDate, null,
                    RoomTypeOf(appointment));
                ConditionGuard.Ensure(shift != null, ErrorConstants.AppointmentMessage.DoctorNoSuitableShiftToday);
                room = shift!.Room;
                doctorName = shift.StaffProfile?.FullName;
                appointment.DoctorId = newDoctorId;
            }
            else
            {
                // The patient goes to the room of the doctor's shift
                room = await FindDoctorRoomAsync(appointment);
            }

            // Booked without an account: the receptionist decides whose record this visit is
            var provisionalChange = await ResolveProvisionalPatientAsync(appointment, request?.LinkPatientId);

            // The choices of the desk are kept now; the arrival time counts for lateness
            var oldStatus = appointment.Status;
            appointment.Priority = priority;
            appointment.PriorityReason = PriorityReasonOf(priority, request?.Reason);
            appointment.CheckInAt ??= ClinicClock.UtcNow;
            appointment.UpdatedAt = ClinicClock.UtcNow;

            // Everything is paid after the work: the patient always goes to the doctor's queue now. The exam fee goes on
            // the visit invoice now, so the desk always sees it.
            await OpenExamFeeAsync(appointment, cancellationToken);
            appointment.Status = AppointmentConstants.CheckedInStatus;

            await _appointmentRepository.UpdateAsync(appointment);
            var entry = await EnterExaminationQueueAsync(appointment, room, request?.Reason, cancellationToken);

            await _auditLogService.LogAsync(AuditConstants.AppointmentCheckedIn,
                AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                new { Status = oldStatus }, new { appointment.Status, appointment.Priority }, request?.Reason?.Trim());
            if (provisionalChange != null)
            {
                await _auditLogService.LogAsync(AuditConstants.AppointmentPatientResolved, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                    provisionalChange.Value.Before, provisionalChange.Value.After);
            }
            if (doctorChanged)
            {
                await _auditLogService.LogAsync(AuditConstants.AppointmentDoctorReassigned, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                    new { DoctorId = oldDoctorId }, new { appointment.DoctorId, RoomId = room?.Id });
                await NotifyAsync(n => n.NotifyStaffAsync(appointment.DoctorId,
                    new NotificationContent(NotificationConstants.Text.PatientReassignedTitle, NotificationConstants.Text.PatientReassignedMessage,
                        NotificationConstants.Reference.Appointment, appointment.Id.ToString()), cancellationToken));
                // The patient booked another doctor: they are told where they are seen instead, then their number
                await NotifyMovedToDoctorAsync(appointment, entry, room, cancellationToken);
            }
            await NotifyCheckedInAsync(appointment, entry, room, cancellationToken);

            var response = MapToResponse(appointment);
            response.DoctorId = appointment.DoctorId;
            response.DoctorName = doctorName;
            response.RoomId = room?.Id;
            response.RoomName = room?.RoomName;
            response.QueueNumber = entry?.QueueNumber;
            return response;
        }

        // Puts the exam fee of a visit on its invoice at check-in (paid after the visit). True while it is not paid.
        private async Task<bool> OpenExamFeeAsync(Appointment appointment, CancellationToken cancellationToken)
        {
            if (_cashierRepository == null)
            {
                return false;
            }

            var exam = await _serviceRepository.GetByCodeAsync(await GetStringConfigAsync(ConfigKeyConstants.GeneralExamServiceCode));
            return exam != null && await ExamFee.OpenAsync(_cashierRepository, appointment, exam, null, cancellationToken);
        }

        // A provisional record at check-in: linked to the existing record the receptionist picked (the provisional one is
        // removed), or made a real record with a real code. Null when the record was already real.
        private async Task<(object Before, object After)?> ResolveProvisionalPatientAsync(Appointment appointment, int? linkPatientId)
        {
            var provisional = appointment.Patient;
            if (provisional == null || !provisional.IsProvisional)
            {
                ConditionGuard.ThrowIf(linkPatientId.HasValue && linkPatientId != appointment.PatientId,
                    ErrorConstants.AppointmentMessage.PatientNotProvisional);
                return null;
            }

            var before = new { appointment.PatientId, provisional.PatientCode };
            if (linkPatientId.HasValue)
            {
                var target = await _appointmentRepository.GetPatientByIdAsync(linkPatientId.Value);
                ConditionGuard.Ensure<NotFoundException>(target != null && !target.IsProvisional, ErrorConstants.AppointmentMessage.PatientProfileNotFound);
                // A family member of an account is only linked to a record with no account of its own and no other holder
                var holder = provisional.ManagedByUserId;
                ConditionGuard.ThrowIf(holder != null && (target!.UserId != null || (target.ManagedByUserId != null && target.ManagedByUserId != holder)),
                    ErrorConstants.AppointmentMessage.DependentLinkInvalid);
                // The existing patient keeps the one-open-visit rule and the treatment-plan rule of any booking
                ConditionGuard.ThrowIf(await _appointmentRepository.HasUnfinishedAppointmentAsync(target!.Id, appointment.Id),
                    ErrorConstants.AppointmentMessage.PatientHasUnfinishedAppointment);
                if (!appointment.TreatmentPlanStageId.HasValue && !appointment.ParentAppointmentId.HasValue)
                {
                    await EnsureNoActiveTreatmentPlanAsync(target.Id);
                }

                appointment.PatientId = target.Id;
                appointment.Patient = target;
                if (holder != null)
                {
                    // The holder now books and follows the existing record
                    target.ManagedByUserId = holder;
                    target.Relationship = provisional.Relationship;
                    target.UpdatedAt = ClinicClock.UtcNow;
                    await _appointmentRepository.MovePatientAppointmentsAsync(provisional.Id, target.Id);
                }
                provisional.DeletedAt = ClinicClock.UtcNow;
                provisional.UpdatedAt = ClinicClock.UtcNow;
                return (before, new { appointment.PatientId, target.PatientCode, Linked = true });
            }

            // The booking's email may already be another record's: then that record is linked instead
            ConditionGuard.ThrowIf(!string.IsNullOrWhiteSpace(provisional.Email)
                    && await _registrationRepository.IsPatientEmailInUseAsync(provisional.Email, provisional.Id),
                ErrorConstants.PatientMessage.EmailExist);
            provisional.IsProvisional = false;
            provisional.PatientCode = await _registrationRepository.NextPatientCodeAsync();
            provisional.UpdatedAt = ClinicClock.UtcNow;
            return (before, new { appointment.PatientId, provisional.PatientCode, Linked = false });
        }

        // Existing real records with the phone of a provisional booking, for the receptionist to link at check-in
        public async Task<List<PatientLinkCandidateResponse>> GetLinkCandidatesAsync(long appointmentId, CancellationToken cancellationToken = default)
        {
            var appointment = await _appointmentRepository.GetByIdWithDetailsAsync(appointmentId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);
            var phone = appointment!.Patient?.PhoneNumber;
            if (appointment.Patient?.IsProvisional != true || string.IsNullOrWhiteSpace(phone))
            {
                return new List<PatientLinkCandidateResponse>();
            }

            var variants = PhoneNumberHelper.TryNormalize(phone, out var e164) ? PhoneNumberHelper.GetLookupVariants(e164) : new[] { phone };
            var name = appointment.Patient.FullName;
            var dependent = appointment.Patient.ManagedByUserId != null;
            return (await _registrationRepository.FindPatientsByPhoneAsync(variants) ?? new List<Patient>())
                .Where(p => !dependent || p.UserId == null)
                .OrderByDescending(p => StringHelper.SameName(p.FullName, name))
                .ThenBy(p => p.FullName)
                .Select(p => new PatientLinkCandidateResponse
                {
                    PatientId = p.Id,
                    PatientCode = p.PatientCode,
                    FullName = p.FullName,
                    PhoneNumber = p.PhoneNumber,
                    DateOfBirth = p.DateOfBirth,
                    Gender = p.Gender,
                    HasAccount = p.UserId != null,
                    SameName = StringHelper.SameName(p.FullName, name)
                })
                .ToList();
        }

        public async Task<List<long>> GetVisitsToCloseAsync(CancellationToken cancellationToken = default)
        {
            var value = await GetConfigValueAsync(ConfigKeyConstants.ClinicEndOfDayTime);
            if (!TimeOnly.TryParseExact(value?.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var closeAt))
            {
                closeAt = TimeOnly.ParseExact(AppointmentConstants.DefaultEndOfDayTime, "HH:mm", CultureInfo.InvariantCulture);
            }

            var today = DateOnly.FromDateTime(ClinicClock.Today);
            var lastDate = TimeOnly.FromDateTime(ClinicClock.Now) >= closeAt ? today : today.AddDays(-1);
            return await _appointmentRepository.GetOpenAppointmentIdsUntilAsync(lastDate, cancellationToken);
        }

        // End of day, for a visit no doctor started:
        //   PENDING                          → cancelled (never confirmed)
        //   CONFIRMED, never came            → NO_SHOW
        //   CONFIRMED, came but did not pay  → cancelled, the unpaid exam fee invoice too
        //   CHECKED_IN, paid but not seen    → cancelled, out of the queue; the desk refunds what was paid
        // The patient is told in the app.
        public async Task<bool> CloseAtEndOfDayAsync(long appointmentId, CancellationToken cancellationToken = default)
        {
            var appointment = await _appointmentRepository.GetByIdWithDetailsAsync(appointmentId, cancellationToken);
            if (appointment == null || appointment.Examination != null)
            {
                return false;
            }

            var oldStatus = appointment.Status;
            string? reason;
            if (oldStatus == AppointmentConstants.PendingStatus)
            {
                reason = AppointmentConstants.EndOfDayPendingReason;
            }
            else if (oldStatus == AppointmentConstants.ConfirmedStatus)
            {
                reason = appointment.CheckInAt.HasValue ? AppointmentConstants.EndOfDayUnpaidReason : null;
            }
            else if (oldStatus == AppointmentConstants.CheckedInStatus)
            {
                reason = AppointmentConstants.EndOfDayNotSeenReason;
            }
            else
            {
                return false;
            }

            var now = ClinicClock.UtcNow;
            if (reason == null)
            {
                appointment.Status = AppointmentConstants.NoShowStatus;
            }
            else
            {
                appointment.Status = AppointmentConstants.CancelledStatus;
                appointment.CancellationReason = reason;
                appointment.CancelledAt = now;
                // A follow-up that is cancelled frees the examination that booked it
                if (appointment.ParentAppointment?.Examination != null && appointment.ParentAppointment.Examination.FollowUpAppointmentId == appointment.Id)
                {
                    appointment.ParentAppointment.Examination.FollowUpAppointmentId = null;
                    appointment.ParentAppointment.Examination.UpdatedAt = now;
                }
            }
            appointment.UpdatedAt = now;
            await _appointmentRepository.UpdateAsync(appointment);

            // Checked in and never served by the end of the day: the queue entry is NO_SHOW (the visit is closed as above)
            if (oldStatus == AppointmentConstants.CheckedInStatus && _queueService != null)
            {
                await _queueService.UpdateStatusAsync(appointment.Id, QueueConstants.ExaminationType, QueueConstants.NoShow, cancellationToken);
            }
            var paid = await ExamFee.CloseUnpaidAsync(_cashierRepository, appointment.Id, cancellationToken);

            await _auditLogService.LogAsync(AuditConstants.AppointmentClosedEndOfDay, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                new { Status = oldStatus }, new { appointment.Status, Paid = paid }, reason ?? AppointmentConstants.NoShowStatus);

            var content = reason == null
                ? new NotificationContent(NotificationConstants.Text.EndOfDayNoShowTitle,
                    string.Format(NotificationConstants.Text.EndOfDayNoShowMessage, Hm(appointment.TimeSlotStart), Dmy(appointment.AppointmentDate)),
                    NotificationConstants.Reference.Appointment, appointment.Id.ToString())
                : new NotificationContent(NotificationConstants.Text.EndOfDayCancelledTitle,
                    string.Format(NotificationConstants.Text.EndOfDayCancelledMessage, Hm(appointment.TimeSlotStart), Dmy(appointment.AppointmentDate), reason),
                    NotificationConstants.Reference.Appointment, appointment.Id.ToString());
            await NotifyAsync(n => n.NotifyPatientAsync(appointment.PatientId, content, cancellationToken));

            // Money taken for a visit that did not happen: the desk decides how to give it back
            if (paid > 0)
            {
                await NotifyAsync(n => n.NotifyRolesAsync(new[] { RoleConstants.ReceptionistRole },
                    new NotificationContent(NotificationConstants.Text.EndOfDayRefundTitle,
                        string.Format(NotificationConstants.Text.EndOfDayRefundMessage,
                            Dmy(appointment.AppointmentDate), paid.ToString("N0", CultureInfo.GetCultureInfo("vi-VN"))),
                        NotificationConstants.Reference.CashierPatient, appointment.PatientId.ToString()), cancellationToken: cancellationToken));
            }
            return true;
        }

        public async Task<List<NeedsAttentionResponse>> GetNeedsAttentionAsync(CancellationToken cancellationToken = default)
        {
            var today = DateOnly.FromDateTime(ClinicClock.Today);
            var shifts = await _appointmentRepository.GetEndedShiftsAsync(today);
            if (shifts.Count == 0)
            {
                return new List<NeedsAttentionResponse>();
            }

            var doctorIds = shifts.Select(x => x.StaffProfileId).Distinct().ToList();
            var statuses = new[] { AppointmentConstants.PendingStatus, AppointmentConstants.ConfirmedStatus, AppointmentConstants.CheckedInStatus };
            var appointments = await _appointmentRepository.GetAppointmentsOfDoctorsAsync(today, doctorIds, statuses);

            var items = new List<NeedsAttentionResponse>();
            foreach (var appointment in appointments)
            {
                // The patient belongs to the shift the doctor ended, the same rule as when the shift was ended
                var shift = shifts.FirstOrDefault(s => s.StaffProfileId == appointment.DoctorId && ShiftTimeHelper.IsInShift(appointment, s));
                if (shift == null)
                {
                    continue;
                }

                string group;
                if (appointment.Status == AppointmentConstants.CheckedInStatus)
                {
                    group = AppointmentConstants.AttentionWaiting;
                }
                else if (appointment.TimeSlotStart.HasValue && shift.ActualEndTime.HasValue && appointment.TimeSlotStart.Value > shift.ActualEndTime.Value)
                {
                    // Booked for a time after the doctor left
                    group = AppointmentConstants.AttentionUpcoming;
                }
                else
                {
                    continue;
                }

                items.Add(new NeedsAttentionResponse
                {
                    AppointmentId = appointment.Id,
                    PatientId = appointment.PatientId,
                    PatientCode = appointment.Patient?.PatientCode ?? string.Empty,
                    PatientName = appointment.Patient?.FullName ?? string.Empty,
                    PatientPhoneNumber = appointment.Patient?.PhoneNumber ?? string.Empty,
                    AppointmentType = appointment.AppointmentType,
                    Status = appointment.Status,
                    Group = group,
                    TimeSlotStart = appointment.TimeSlotStart,
                    DoctorId = appointment.DoctorId,
                    DoctorName = appointment.Doctor?.FullName,
                    ShiftEndedAt = shift.ActualEndTime,
                    HasExamination = appointment.Examination != null
                });
            }

            // The ones in the clinic first, then the booked ones by time
            return items
                .OrderBy(x => x.Group == AppointmentConstants.AttentionWaiting ? 0 : 1)
                .ThenBy(x => x.TimeSlotStart)
                .ThenBy(x => x.AppointmentId)
                .ToList();
        }

        public async Task<List<PendingOverdueResponse>> GetPendingOverdueAsync(CancellationToken cancellationToken = default)
        {
            var confirmHours = await GetIntConfigAsync(ConfigKeyConstants.BookingPendingConfirmHours);
            var visitSoonHours = await GetIntConfigAsync(ConfigKeyConstants.BookingPendingVisitSoonHours);
            var now = ClinicClock.Now;

            var pending = await _appointmentRepository.GetPendingFromAsync(DateOnly.FromDateTime(ClinicClock.Today), cancellationToken);
            var items = new List<PendingOverdueResponse>();
            foreach (var appointment in pending)
            {
                // A reschedule by the patient puts the appointment back to PENDING, so the wait starts again from there
                var pendingSince = appointment.UpdatedAt ?? appointment.CreatedAt;
                var waitDeadline = ClinicClock.ToClinicTime(pendingSince).AddHours(confirmHours);
                // A booking without a time (should not happen for PENDING) counts from the start of its day
                var visitAt = appointment.AppointmentDate.ToDateTime(appointment.TimeSlotStart ?? TimeOnly.MinValue);
                var visitDeadline = visitAt.AddHours(-visitSoonHours);
                var deadline = waitDeadline < visitDeadline ? waitDeadline : visitDeadline;
                if (now < deadline)
                {
                    continue;
                }

                items.Add(new PendingOverdueResponse
                {
                    AppointmentId = appointment.Id,
                    PatientId = appointment.PatientId,
                    PatientCode = appointment.Patient?.PatientCode ?? string.Empty,
                    PatientName = appointment.Patient?.FullName ?? string.Empty,
                    PatientPhoneNumber = appointment.Patient?.PhoneNumber ?? string.Empty,
                    AppointmentDate = appointment.AppointmentDate,
                    TimeSlotStart = appointment.TimeSlotStart,
                    DoctorId = appointment.DoctorId,
                    DoctorName = appointment.Doctor?.FullName,
                    PendingSince = pendingSince,
                    ConfirmDeadline = deadline,
                    PendingHours = (int)Math.Floor((now - ClinicClock.ToClinicTime(pendingSince)).TotalHours),
                    HoursUntilVisit = (int)Math.Floor((visitAt - now).TotalHours),
                    Reason = now >= visitDeadline ? AppointmentConstants.PendingVisitSoon : AppointmentConstants.PendingWaitingTooLong
                });
            }

            // The visits closest in time first: those are the calls that cannot wait
            return items
                .OrderBy(x => x.Reason == AppointmentConstants.PendingVisitSoon ? 0 : 1)
                .ThenBy(x => x.AppointmentDate)
                .ThenBy(x => x.TimeSlotStart)
                .ThenBy(x => x.AppointmentId)
                .ToList();
        }

        public async Task<AppointmentResponse> ReassignDoctorAsync(long id, ReassignDoctorRequest request, CancellationToken cancellationToken = default)
        {
            var appointment = await _appointmentRepository.GetByIdWithExaminationAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);

            ConditionGuard.ThrowIf(appointment!.Status != AppointmentConstants.CheckedInStatus, ErrorConstants.AppointmentMessage.ReassignOnlyWaiting);
            // A patient the doctor has already examined (back from the X-ray) belongs to that examination
            ConditionGuard.ThrowIf(appointment.Examination != null, ErrorConstants.AppointmentMessage.ReassignAlreadyExamined);
            var today = DateOnly.FromDateTime(ClinicClock.Today);
            ConditionGuard.ThrowIf(appointment.AppointmentDate != today, ErrorConstants.AppointmentMessage.ReassignWrongDay);
            var newDoctorId = request.DoctorId!.Value;
            ConditionGuard.ThrowIf(appointment.DoctorId == newDoctorId, ErrorConstants.AppointmentMessage.ReassignSameDoctor);
            // The patient is told why they are moved
            var reason = request.Reason?.Trim();
            ConditionGuard.Ensure(!string.IsNullOrEmpty(reason), ErrorConstants.AppointmentMessage.ReassignReasonRequired);

            // The same rule as booking: a shift in the kind of room the services need
            var shift = await FindDoctorShiftAsync(newDoctorId, today, null,
                RoomTypeOf(appointment));
            ConditionGuard.Ensure(shift != null, ErrorConstants.AppointmentMessage.DoctorNoSuitableShiftToday);
            var room = shift!.Room;

            var oldDoctorId = appointment.DoctorId;
            appointment.DoctorId = newDoctorId;
            appointment.UpdatedAt = ClinicClock.UtcNow;
            await _appointmentRepository.UpdateAsync(appointment);

            // The same queue entry goes to the new doctor: the number, missed calls and priority stay, so the doctor calls the
            // number the patient holds. Only a patient without an open entry gets a new one
            QueueEntry? entry = null;
            if (_queueService != null)
            {
                entry = await _queueService.ReassignAsync(appointment.Id, QueueConstants.ExaminationType, room?.Id, newDoctorId, cancellationToken);
            }
            entry ??= await EnterExaminationQueueAsync(appointment, room, null, cancellationToken);

            await _auditLogService.LogAsync(AuditConstants.AppointmentDoctorReassigned, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                new { DoctorId = oldDoctorId }, new { DoctorId = newDoctorId, RoomId = room?.Id }, reason);
            await NotifyAsync(n => n.NotifyStaffAsync(newDoctorId,
                new NotificationContent(NotificationConstants.Text.PatientReassignedTitle, NotificationConstants.Text.PatientReassignedMessage,
                    NotificationConstants.Reference.Appointment, appointment.Id.ToString()), cancellationToken));
            await NotifyMovedToDoctorAsync(appointment, entry, room, cancellationToken, reason);

            var response = MapToResponse(appointment);
            response.DoctorId = newDoctorId;
            response.DoctorName = shift.StaffProfile?.FullName;
            response.QueueNumber = entry?.QueueNumber;
            response.RoomId = room?.Id;
            response.RoomName = room?.RoomName;
            return response;
        }

        // BR-SCH-10: what an extension of the visit would hold; reading it holds nothing
        public async Task<ExtendAppointmentCheckResponse> CheckExtensionAsync(long id, int extraMinutes, string doctorUserId, CancellationToken cancellationToken = default)
        {
            ConditionGuard.Ensure(extraMinutes is >= 1 and <= 240, ErrorConstants.AppointmentMessage.ExtendMinutesInvalid);
            var (appointment, doctorId) = await GetVisitToExtendAsync(id, doctorUserId, cancellationToken);
            return await EvaluateExtensionAsync(appointment, doctorId, extraMinutes);
        }

        // BR-SCH-10: holds the doctor longer for the visit being examined, when the added time is free and in the shift.
        // Checked again and saved in one serializable transaction, so a booking made meanwhile cannot be overlapped.
        public async Task<AppointmentResponse> ExtendAppointmentAsync(long id, ExtendAppointmentRequest request, string doctorUserId, CancellationToken cancellationToken = default)
        {
            var reason = request.Reason?.Trim();
            ConditionGuard.Ensure(!string.IsNullOrEmpty(reason), ErrorConstants.AppointmentMessage.ExtendReasonRequired);

            var (oldEnd, newEnd, appointment) = await _appointmentRepository.ExecuteSerializableAsync(async () =>
            {
                var (visit, doctorId) = await GetVisitToExtendAsync(id, doctorUserId, cancellationToken);
                var check = await EvaluateExtensionAsync(visit, doctorId, request.ExtraMinutes!.Value);
                ConditionGuard.Ensure(check.Needed, ErrorConstants.AppointmentMessage.ExtendNotNeeded);
                ConditionGuard.Ensure(check.CanExtend, ErrorConstants.AppointmentMessage.ExtendNotAvailable);

                var before = visit.TimeSlotEnd!.Value;
                visit.TimeSlotEnd = check.NewEnd;
                visit.UpdatedAt = ClinicClock.UtcNow;
                await _appointmentRepository.UpdateAsync(visit);
                return (before, check.NewEnd!.Value, visit);
            });

            // The booked time stays; only the end of the time held moves
            await _auditLogService.LogAsync(AuditConstants.AppointmentExtended, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                new { TimeSlotEnd = oldEnd }, new { TimeSlotEnd = newEnd }, reason);
            return MapToResponse(appointment);
        }

        // A visit for a plan session: the doctor of the visit, while examining it, chooses whether its exam fee is
        // collected (a long gap means the patient is checked again; a short one does not). The desk reads it at the end.
        public async Task<AppointmentResponse> SetExamFeeAsync(long id, bool charge, string doctorUserId, CancellationToken cancellationToken = default)
        {
            var doctorId = await _appointmentRepository.GetStaffProfileIdByUserIdAsync(doctorUserId);
            ConditionGuard.Ensure<NotFoundException>(doctorId != null, ErrorConstants.AppointmentMessage.DoctorProfileNotFound);
            var appointment = await _appointmentRepository.GetByIdWithDetailsAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);
            ConditionGuard.Ensure<ForbiddenException>(appointment!.DoctorId == doctorId, ErrorConstants.AppointmentMessage.NotAssignedDoctor);
            ConditionGuard.Ensure(appointment.TreatmentPlanStageId.HasValue, ErrorConstants.AppointmentMessage.ExamFeeOnlyPlanSession);
            ConditionGuard.Ensure(appointment.Status == AppointmentConstants.InServiceStatus, ErrorConstants.AppointmentMessage.ExamFeeOnlyInService);

            if (appointment.ChargeExamFee != charge)
            {
                appointment.ChargeExamFee = charge;
                appointment.UpdatedAt = ClinicClock.UtcNow;
                await _appointmentRepository.UpdateAsync(appointment);
                await _auditLogService.LogAsync(AuditConstants.AppointmentExamFeeChanged, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                    new { ChargeExamFee = !charge }, new { ChargeExamFee = charge });
            }
            return MapToResponse(appointment);
        }

        // The visit the doctor is examining today, with a booked time
        private async Task<(Appointment Appointment, int DoctorId)> GetVisitToExtendAsync(long id, string doctorUserId, CancellationToken cancellationToken)
        {
            var doctorId = await _appointmentRepository.GetStaffProfileIdByUserIdAsync(doctorUserId);
            ConditionGuard.Ensure<NotFoundException>(doctorId != null, ErrorConstants.AppointmentMessage.DoctorProfileNotFound);
            var appointment = await _appointmentRepository.GetByIdWithDetailsAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);
            ConditionGuard.Ensure<ForbiddenException>(appointment!.DoctorId == doctorId, ErrorConstants.AppointmentMessage.NotAssignedDoctor);
            ConditionGuard.Ensure(appointment.Status == AppointmentConstants.InServiceStatus
                && appointment.AppointmentDate == DateOnly.FromDateTime(ClinicClock.Today), ErrorConstants.AppointmentMessage.ExtendOnlyInService);
            ConditionGuard.Ensure(appointment.TimeSlotStart.HasValue && appointment.TimeSlotEnd.HasValue, ErrorConstants.AppointmentMessage.ExtendNeedsBookedTime);
            return (appointment, doctorId!.Value);
        }

        // Section 6 of the scheduling spec: plannedFinish = now + the work left; within the time held nothing is extended;
        // otherwise the new end is rounded up to whole slots from the booked start and the added time must be in the shift,
        // free of the doctor's other bookings and of the patient's own
        private async Task<ExtendAppointmentCheckResponse> EvaluateExtensionAsync(Appointment appointment, int doctorId, int extraMinutes)
        {
            var date = appointment.AppointmentDate;
            var start = appointment.TimeSlotStart!.Value;
            var end = appointment.TimeSlotEnd!.Value;
            var now = TimeOnly.FromDateTime(ClinicClock.Now);
            var from = now > start ? now : start;
            var finishMinutes = from.Hour * 60 + from.Minute + extraMinutes;
            var result = new ExtendAppointmentCheckResponse { CurrentEnd = end };
            // Past midnight never fits a shift
            if (finishMinutes >= 24 * 60)
            {
                result.PlannedFinish = new TimeOnly(23, 59);
                result.Needed = true;
                return result;
            }

            var plannedFinish = new TimeOnly(finishMinutes / 60, finishMinutes % 60);
            result.PlannedFinish = plannedFinish;
            result.Needed = plannedFinish > end;
            if (!result.Needed)
            {
                return result;
            }

            var slotMinutes = await GetIntConfigAsync(ConfigKeyConstants.SlotDurationMinutes);
            var held = SlotTimeHelper.HeldMinutes((int)(plannedFinish - start).TotalMinutes, slotMinutes);
            var newEndMinutes = start.Hour * 60 + start.Minute + held;
            if (newEndMinutes >= 24 * 60)
            {
                return result;
            }
            var newEnd = new TimeOnly(newEndMinutes / 60, newEndMinutes % 60);
            result.NewEnd = newEnd;

            var shift = (await _appointmentRepository.GetDoctorShiftsInRangeAsync(date, date, doctorId) ?? new List<StaffSchedule>())
                .FirstOrDefault(x => x.ShiftStart <= start && start < x.ShiftEnd);
            result.ShiftEnd = shift?.ShiftEnd;
            result.WithinShift = shift != null && newEnd <= shift.ShiftEnd;

            // Half-open [end, newEnd): a booking starting exactly at newEnd is not in the way
            var conflict = (await _appointmentRepository.GetActiveAppointmentsInRangeAsync(date, date, new[] { doctorId }))
                .Where(a => a.Id != appointment.Id
                    && a.Status != AppointmentConstants.CompletedStatus
                    && a.TimeSlotStart.HasValue && a.TimeSlotEnd.HasValue
                    && a.TimeSlotStart.Value < newEnd && end < a.TimeSlotEnd.Value)
                .OrderBy(a => a.TimeSlotStart)
                .FirstOrDefault();
            if (conflict != null)
            {
                result.ConflictStart = conflict.TimeSlotStart;
                result.ConflictPatientName = conflict.Patient?.FullName;
            }

            result.PatientOverlap = await _appointmentRepository.HasPatientOverlapAsync(appointment.PatientId, date, end, newEnd, appointment.Id);
            result.CanExtend = result.WithinShift && conflict == null && !result.PatientOverlap;
            return result;
        }

        // "Kết thúc & chuyển tiểu phẫu": the doctor finishes the examination as usual (record locked, prescription and
        // follow-up done) and sends the patient to the minor surgery room. The examination entry is COMPLETED and a minor
        // surgery entry is WAITING for the doctor on shift in that room today (started or not); the appointment stays
        // IN_SERVICE until the surgery is finished, so the visit is paid once at the desk after everything.
        public async Task<AppointmentResponse> ReferToMinorSurgeryAsync(long id, ReferMinorSurgeryRequest request, string doctorUserId, CancellationToken cancellationToken = default)
        {
            var doctorId = await _appointmentRepository.GetStaffProfileIdByUserIdAsync(doctorUserId);
            ConditionGuard.Ensure<NotFoundException>(doctorId != null, ErrorConstants.AppointmentMessage.DoctorProfileNotFound);

            var appointment = await _appointmentRepository.GetByIdWithExaminationAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);
            ConditionGuard.Ensure<ForbiddenException>(appointment!.DoctorId == doctorId, ErrorConstants.AppointmentMessage.NotAssignedDoctor);

            var examination = appointment.Examination;
            var today = DateOnly.FromDateTime(ClinicClock.Today);
            ConditionGuard.Ensure(appointment.Status == AppointmentConstants.InServiceStatus
                    && appointment.AppointmentDate == today
                    && examination != null
                    && examination.ExaminationStatus == ExaminationConstants.InProgress
                    && examination.DoctorId == doctorId,
                ErrorConstants.AppointmentMessage.ReferOnlyInExamination);
            if (_queueService != null)
            {
                ConditionGuard.ThrowIf(await _queueService.GetActiveEntryAsync(appointment.Id, QueueConstants.ImagingType, cancellationToken) != null,
                    ErrorConstants.AppointmentMessage.ReferWhileImaging);
                // Only after the examination: a patient paused at imaging (or not taken in) cannot be sent from here
                var examEntry = await _queueService.GetActiveEntryAsync(appointment.Id, QueueConstants.ExaminationType, cancellationToken);
                ConditionGuard.ThrowIf(examEntry != null && examEntry.Status != QueueConstants.InProgress, ErrorConstants.AppointmentMessage.ReferOnlyInExamination);
            }

            var shift = await FindSurgeryRoomShiftAsync(today, doctorId.Value);
            ConditionGuard.Ensure(shift != null, ErrorConstants.AppointmentMessage.ReferNoSurgeryShift);
            var surgeonId = shift!.StaffProfileId;
            ConditionGuard.ThrowIf(surgeonId == doctorId, ErrorConstants.AppointmentMessage.ReferSameDoctor);
            var room = shift.Room;

            // Same checks as "Kết thúc lượt khám": the examination is finished here, not in the surgery room
            await EnsureExaminationCanBeLockedAsync(appointment, examination!, cancellationToken);

            // "Chuyển từ Phòng khám · BS. Lê Thu Hà · <ghi chú>" in the surgery doctor's queue
            var fromRoom = (await _appointmentRepository.GetDoctorShiftsInRangeAsync(today, today, doctorId) ?? new List<StaffSchedule>())
                .FirstOrDefault(x => x.ActualStartTime != null && x.ActualEndTime == null)?.Room?.RoomName;
            var note = request.Note?.Trim();
            var queueNote = string.Join(" · ", new[] { $"Chuyển từ {fromRoom ?? "phòng khám"}", appointment.Doctor?.FullName, note }
                .Where(x => !string.IsNullOrWhiteSpace(x)));
            if (queueNote.Length > 500)
            {
                queueNote = queueNote[..500];
            }

            var now = ClinicClock.UtcNow;
            LockExamination(appointment, examination!, doctorUserId, now);
            // The visit goes on in the minor surgery room: still IN_SERVICE, with the doctor who examined the patient
            appointment.UpdatedAt = now;
            await _appointmentRepository.UpdateAsync(appointment);

            QueueEntry? entry = null;
            if (_queueService != null)
            {
                await _queueService.UpdateStatusAsync(appointment.Id, QueueConstants.ExaminationType, QueueConstants.Completed, cancellationToken);
                entry = await _queueService.EnqueueAsync(appointment.Id, QueueConstants.MinorSurgeryType, room?.Id, surgeonId,
                    appointment.Priority, queueNote, cancellationToken);
            }

            await _auditLogService.LogAsync(AuditConstants.AppointmentReferredMinorSurgery, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                new { appointment.Status, ExaminationStatus = ExaminationConstants.InProgress },
                new { appointment.Status, examination!.ExaminationStatus, SurgeonId = surgeonId, RoomId = room?.Id }, note);
            await NotifyAsync(n => n.NotifyStaffAsync(surgeonId,
                new NotificationContent(NotificationConstants.Text.PatientReferredTitle,
                    NotificationConstants.Text.PatientReferredMessage,
                    NotificationConstants.Reference.Appointment, appointment.Id.ToString()), cancellationToken));

            var response = MapToResponse(appointment);
            response.QueueNumber = entry?.QueueNumber;
            response.RoomId = room?.Id;
            response.RoomName = room?.RoomName;
            return response;
        }

        public async Task<AppointmentResponse> MarkNoShowAsync(long id, MarkNoShowRequest? request, CancellationToken cancellationToken = default)
        {
            var appointment = await _appointmentRepository.GetByIdWithExaminationAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);

            ConditionGuard.ThrowIf(appointment!.Status != AppointmentConstants.CheckedInStatus, ErrorConstants.AppointmentMessage.NoShowOnlyWaiting);
            // A patient the doctor has started on is finished by the doctor, not dropped
            ConditionGuard.ThrowIf(appointment.Examination != null, ErrorConstants.AppointmentMessage.NoShowAlreadyExamined);

            var oldStatus = appointment.Status;
            appointment.Status = AppointmentConstants.NoShowStatus;
            appointment.UpdatedAt = ClinicClock.UtcNow;
            await _appointmentRepository.UpdateAsync(appointment);

            if (_queueService != null)
            {
                await _queueService.UpdateStatusAsync(appointment.Id, QueueConstants.ExaminationType, QueueConstants.NoShow, cancellationToken);
            }

            await _auditLogService.LogAsync(AuditConstants.AppointmentNoShow, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                new { Status = oldStatus }, new { appointment.Status }, request?.Reason?.Trim());

            return MapToResponse(appointment);
        }

        private const string WalkInCancelReason = "Bệnh nhân đến trực tiếp, đã tiếp nhận vãng lai";

        public async Task<AppointmentResponse> CreateWalkInAsync(WalkInRequest request, string? createdByUserId, CancellationToken cancellationToken = default)
        {
            ConditionGuard.Ensure(PhoneNumberHelper.TryNormalize(request.PhoneNumber, out var phone), ErrorConstants.AuthMessage.InvalidPhone);

            var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
            ConditionGuard.ThrowIf(email != null && (email.Length > 256 || !new EmailAddressAttribute().IsValid(email)),
                ErrorConstants.AuthMessage.EmailInvalid);
            ConditionGuard.Ensure(PatientConstants.Gender.TryNormalize(request.Gender, out var gender), ErrorConstants.PatientMessage.InvalidGender);
            ConditionGuard.Ensure(request.DateOfBirth == null || request.DateOfBirth.Value <= DateOnly.FromDateTime(ClinicClock.Today),
                ErrorConstants.PatientMessage.InvalidDateOfBirth);
            ConditionGuard.Ensure(request.DateOfBirth == null || request.DateOfBirth.Value >= PatientConstants.EarliestDateOfBirth,
                ErrorConstants.PatientMessage.DateOfBirthTooEarly);
            ConditionGuard.Ensure(request.DateOfBirth == null || PatientConstants.IsOldEnoughToBook(request.DateOfBirth.Value, DateOnly.FromDateTime(ClinicClock.Today)),
                ErrorConstants.PatientMessage.TooYoungToBook);
            // Normal unless the desk says otherwise; above normal needs a reason, like at check-in
            var priority = request.Priority ?? PriorityConstants.Normal;
            EnsureValidPriority(priority, request.Reason);

            var lines = await ResolveBookingLinesAsync(request.ServiceId, request.VariantId);

            // The patient is seen by the doctor they asked for, in the room of that doctor's shift
            var today = DateOnly.FromDateTime(ClinicClock.Today);
            var shift = await FindDoctorShiftAsync(request.DoctorId!.Value, today, null,
                RoomTypeOf(lines.Select(l => l.Service.RequiredRoomType), planSession: false));
            ConditionGuard.Ensure(shift != null, ErrorConstants.AppointmentMessage.DoctorNoSuitableShiftToday);
            var room = shift!.Room;

            string? emergencyPhone = null;
            if (!string.IsNullOrWhiteSpace(request.EmergencyContactPhone))
            {
                ConditionGuard.Ensure(PhoneNumberHelper.TryNormalize(request.EmergencyContactPhone, out var normalized), ErrorConstants.AuthMessage.InvalidPhone);
                emergencyPhone = normalized;
            }
            var history = new List<(string RecordType, string Title)>();
            foreach (var item in request.MedicalHistory ?? new List<WalkInMedicalHistoryItem>())
            {
                if (string.IsNullOrWhiteSpace(item.Title))
                {
                    continue;
                }
                ConditionGuard.Ensure(PatientConstants.MedicalProfile.TryNormalizeRecordType(item.RecordType, out var recordType),
                    ErrorConstants.PatientMessage.InvalidRecordType);
                var title = item.Title.Trim();
                if (!history.Any(h => h.RecordType == recordType && string.Equals(h.Title, title, StringComparison.OrdinalIgnoreCase)))
                {
                    history.Add((recordType!, title));
                }
            }

            var slotMinutes = await GetIntConfigAsync(ConfigKeyConstants.SlotDurationMinutes);
            var phoneVariants = PhoneNumberHelper.GetLookupVariants(phone);
            var replacedPending = new HashSet<long>();

            var (appointment, patient) = await _appointmentRepository.ExecuteSerializableAsync(async () =>
            {
                // A phone that already has a record (with or without an account) is the same person: the record is used as it is
                var patients = await _registrationRepository.FindPatientsByPhoneAsync(phoneVariants);
                ConditionGuard.ThrowIf(patients.Count > 1, ErrorConstants.AuthMessage.MultiplePatientRecords);

                // A booking made without an account today (a provisional record of the phone) is the same person: that
                // booking is checked in, a walk-in would give them a second visit
                foreach (var guest in await _registrationRepository.FindProvisionalPatientsByPhoneAsync(phoneVariants) ?? new List<Patient>())
                {
                    var guestToday = await _appointmentRepository.GetPatientAppointmentsOnDateAsync(guest.Id, today) ?? new List<Appointment>();
                    ConditionGuard.ThrowIf(guestToday.Any(x => AppointmentConstants.GuestBlockingStatuses.Contains(x.Status)),
                        ErrorConstants.AppointmentMessage.WalkInGuestHasBookingToday);
                }

                var patient = patients.FirstOrDefault();
                // An existing record keeps the date of birth rules of any booking
                if (patient != null)
                {
                    EnsureBirthDateOnRecord(patient);
                }
                if (patient == null)
                {
                    // A new record needs the same details as any other form
                    ConditionGuard.Ensure(gender != null, ErrorConstants.AuthMessage.GenderRequired);
                    ConditionGuard.Ensure(request.DateOfBirth.HasValue, ErrorConstants.AuthMessage.DateOfBirthRequired);
                    // One email belongs to one patient record
                    ConditionGuard.ThrowIf(email != null && await _registrationRepository.IsPatientEmailInUseAsync(email),
                        ErrorConstants.PatientMessage.EmailExist);
                    patient = new Patient
                    {
                        PatientCode = await _registrationRepository.NextPatientCodeAsync(),
                        FullName = request.FullName.Trim(),
                        PhoneNumber = phone,
                        Email = email,
                        DateOfBirth = request.DateOfBirth,
                        Gender = gender,
                        EmergencyContactName = string.IsNullOrWhiteSpace(request.EmergencyContactName) ? null : request.EmergencyContactName.Trim(),
                        EmergencyContactPhone = emergencyPhone,
                        CreatedAt = ClinicClock.UtcNow,
                        MedicalProfiles = history.Select(h => new PatientMedicalProfile
                        {
                            RecordType = h.RecordType,
                            Title = h.Title,
                            Status = PatientConstants.MedicalProfile.AllowedStatuses[0],
                            CreatedByUserId = createdByUserId,
                            CreatedAt = ClinicClock.UtcNow
                        }).ToList()
                    };
                    await _appointmentRepository.AddPatientAsync(patient);
                }
                else
                {
                    // A patient in the middle of a treatment plan comes for its sessions, not as a new walk-in visit
                    await EnsureNoActiveTreatmentPlanAsync(patient.Id);

                    // Someone who walks in is received even with a booking on another day; that booking stays as it is.
                    // Today: already in the clinic, or a confirmed booking to check in instead, blocks; a pending one is cancelled.
                    var sameDay = await _appointmentRepository.GetPatientAppointmentsOnDateAsync(patient.Id, today) ?? new List<Appointment>();
                    ConditionGuard.ThrowIf(sameDay.Any(x => x.Status == AppointmentConstants.CheckedInStatus || x.Status == AppointmentConstants.InServiceStatus),
                        ErrorConstants.AppointmentMessage.WalkInPatientInClinic);
                    ConditionGuard.ThrowIf(sameDay.Any(x => x.Status == AppointmentConstants.ConfirmedStatus),
                        ErrorConstants.AppointmentMessage.WalkInPatientHasConfirmedToday);
                    foreach (var pending in sameDay.Where(x => x.Status == AppointmentConstants.PendingStatus))
                    {
                        pending.Status = AppointmentConstants.CancelledStatus;
                        pending.CancellationReason = WalkInCancelReason;
                        pending.CancelledAt = ClinicClock.UtcNow;
                        pending.CancelledByUserId = createdByUserId;
                        pending.UpdatedAt = ClinicClock.UtcNow;
                        replacedPending.Add(pending.Id);
                    }
                }

                // The walk-in takes the doctor's nearest free slot (the one running now counts), so online booking cannot
                // take that time any more; a fully booked shift leaves the walk-in without a time, waiting as before
                var heldSlot = await FindWalkInSlotAsync(shift, today, slotMinutes);

                var now = ClinicClock.UtcNow;
                var appointment = new Appointment
                {
                    Patient = patient,
                    DoctorId = request.DoctorId,
                    AppointmentType = AppointmentConstants.WalkInType,
                    AppointmentDate = today,
                    TimeSlotStart = heldSlot?.SlotStart,
                    TimeSlotEnd = heldSlot?.SlotEnd,
                    // The patient is at the desk, so there is nothing to confirm; checked in at once (paid after the visit)
                    Status = AppointmentConstants.CheckedInStatus,
                    Priority = priority,
                    PriorityReason = PriorityReasonOf(priority, request.Reason),
                    CheckInAt = now,
                    Notes = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
                    CreatedAt = now,
                    CreatedByUserId = createdByUserId,
                    ServiceItems = lines.Select(l => new AppointmentServiceItem
                    {
                        ServiceId = l.Service.Id,
                        VariantId = l.Variant?.Id,
                        DurationMinutes = l.GetMinutes(slotMinutes),
                        PriceAtBooking = l.Price,
                        CreatedAt = now
                    }).ToList()
                };
                await _appointmentRepository.AddAsync(appointment);
                await _appointmentRepository.SaveChangesAsync();

                return (appointment, patient);
            });

            // After the transaction: the queue gives out its numbers in a transaction of its own. The exam fee goes on the
            // visit invoice, paid after the visit like a booked one.
            await OpenExamFeeAsync(appointment, cancellationToken);
            var entry = await EnterExaminationQueueAsync(appointment, room, request.Reason?.Trim(), cancellationToken);

            await LogCreatedAsync(appointment, lines);
            await _auditLogService.LogAsync(AuditConstants.AppointmentCheckedIn,
                AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                null, new { appointment.Status, appointment.Priority }, request.Reason?.Trim());
            foreach (var id in replacedPending)
            {
                await _auditLogService.LogAsync(AuditConstants.AppointmentCancelled, AuditConstants.AppointmentEntity, id.ToString(),
                    new { Status = AppointmentConstants.PendingStatus }, new { Status = AppointmentConstants.CancelledStatus, WalkInAppointmentId = appointment.Id }, WalkInCancelReason);
            }

            // The slot the walk-in took; empty when the shift had none left
            var response = ToResponse(appointment, patient, new AvailableSlotResponse
            {
                DoctorId = shift.StaffProfileId,
                DoctorName = shift.StaffProfile?.FullName ?? string.Empty,
                Date = today,
                SlotStart = appointment.TimeSlotStart ?? default,
                SlotEnd = appointment.TimeSlotEnd ?? default
            }, lines);
            response.TimeSlotStart = appointment.TimeSlotStart;
            response.TimeSlotEnd = appointment.TimeSlotEnd;
            response.CheckInAt = appointment.CheckInAt;
            response.RoomId = room?.Id;
            response.RoomName = room?.RoomName;
            response.QueueNumber = entry?.QueueNumber;
            await NotifyCheckedInAsync(appointment, entry, room, cancellationToken);
            return response;
        }

        // First free slot of the shift from the one running now on, one slot long like an exam visit (BR-SCH-02).
        // Read inside the booking transaction so a booking made at the same moment cannot take it too.
        private async Task<AvailableSlotResponse?> FindWalkInSlotAsync(StaffSchedule shift, DateOnly today, int slotMinutes)
        {
            var booked = await _appointmentRepository.GetActiveAppointmentsInRangeAsync(today, today, new[] { shift.StaffProfileId })
                ?? new List<Appointment>();
            // A slot counts while it has not ended: it started less than one slot ago
            var rules = new SlotRules(today, today, slotMinutes, ClinicClock.Now.AddMinutes(-slotMinutes).AddTicks(1),
                TimeSpan.FromMinutes(slotMinutes), shift.Room?.RoomType ?? string.Empty);
            return BuildSlots(today, new List<StaffSchedule> { shift }, booked, rules).FirstOrDefault();
        }

        // The room of the doctor's shift: the one the booked slot belongs to, else the one running now, else the next one of the day.
        // A doctor who has ended the shift takes no more patients; a doctor without a shift today is left without a room.
        private async Task<Room?> FindDoctorRoomAsync(Appointment appointment)
        {
            if (appointment.DoctorId == null)
            {
                return null;
            }

            var shift = await FindDoctorShiftAsync(appointment.DoctorId.Value, appointment.AppointmentDate, appointment.TimeSlotStart,
                RoomTypeOf(appointment));
            return shift?.Room;
        }

        // The kind of room an appointment is held in. A booking or walk-in is an exam visit in a general treatment room,
        // whatever services the patient asked for: minor surgery is done later, when the doctor sends the patient there or
        // in a plan session the desk arranges; imaging is done in the imaging room when the doctor asks for it.
        // Only a plan session with a minor surgery service is held in a minor surgery room.
        private static string RoomTypeOf(IEnumerable<string?> roomTypes, bool planSession)
        {
            return planSession && roomTypes.Contains(RoomTypeConstants.MinorSurgery)
                ? RoomTypeConstants.MinorSurgery
                : RoomTypeConstants.GeneralTreatment;
        }

        private static string RoomTypeOf(Appointment appointment) =>
            RoomTypeOf(appointment.ServiceItems.Select(i => i.Service?.RequiredRoomType), appointment.TreatmentPlanStageId.HasValue);

        // The shift the patient is seen in, in the kind of room the services need; null when the doctor has none to offer today.
        // A booked patient belongs to the shift of the booked time even when arriving during an earlier shift.
        private async Task<StaffSchedule?> FindDoctorShiftAsync(int doctorId, DateOnly date, TimeOnly? slot, string requiredRoomType)
        {
            var shifts = (await _appointmentRepository.GetDoctorShiftsInRangeAsync(date, date, doctorId) ?? new List<StaffSchedule>())
                .Where(x => x.Room?.RoomType == requiredRoomType)
                .ToList();
            var now = TimeOnly.FromDateTime(ClinicClock.Now);
            var shift = shifts.FirstOrDefault(x => slot.HasValue && x.ShiftStart <= slot.Value && slot.Value < x.ShiftEnd)
                ?? shifts.FirstOrDefault(x => x.ShiftStart <= now && now < x.ShiftEnd)
                ?? shifts.FirstOrDefault(x => x.ShiftStart > now);
            if (shift == null)
            {
                var hasEnded = await _appointmentRepository.HasEndedShiftAsync(doctorId, date);
                ConditionGuard.ThrowIf(hasEnded, ErrorConstants.AppointmentMessage.CheckInDoctorShiftEnded);
            }

            return shift;
        }

        // Today's shift in the minor surgery room, whether or not it has started: the one going on now, else the next one,
        // else the first of the day. Another doctor's shift comes before the referring doctor's own.
        private async Task<StaffSchedule?> FindSurgeryRoomShiftAsync(DateOnly date, int referringDoctorId)
        {
            var shifts = (await _appointmentRepository.GetDoctorShiftsInRangeAsync(date, date, null) ?? new List<StaffSchedule>())
                .Where(x => x.Room?.RoomType == RoomTypeConstants.MinorSurgery)
                .OrderBy(x => x.StaffProfileId == referringDoctorId)
                .ThenBy(x => x.ShiftStart)
                .ToList();
            var now = TimeOnly.FromDateTime(ClinicClock.Now);
            return shifts.FirstOrDefault(x => x.ShiftStart <= now && now < x.ShiftEnd)
                ?? shifts.FirstOrDefault(x => x.ShiftStart > now)
                ?? shifts.FirstOrDefault();
        }

        // The patient waits for the doctor in the examination queue, in the room of the shift
        private async Task<QueueEntry?> EnterExaminationQueueAsync(Appointment appointment, Room? room, string? reason, CancellationToken cancellationToken)
        {
            return _queueService == null
                ? null
                : await _queueService.EnqueueAsync(appointment.Id, QueueConstants.ExaminationType, room?.Id, appointment.DoctorId,
                    appointment.Priority, reason, cancellationToken);
        }

        private static string QueueNumberText(int number) => number.ToString("D2");

        // " tại <room>", or empty without a room. An in-app text names the room, never the doctor
        private static string RoomSuffix(Room? room) =>
            string.IsNullOrWhiteSpace(room?.RoomName) ? string.Empty : string.Format(NotificationConstants.Text.RoomSuffix, room!.RoomName);

        // Moved to another doctor: the patient keeps the number, only the doctor and room change
        private Task NotifyMovedToDoctorAsync(Appointment appointment, QueueEntry? entry, Room? room, CancellationToken cancellationToken, string? reason = null)
        {
            var place = RoomSuffix(room);

            // Moved at check-in while the visit waits for its payment: no number yet
            var message = entry == null
                ? string.Format(NotificationConstants.Text.MovedToDoctorNoNumberMessage, place)
                : string.IsNullOrWhiteSpace(reason)
                ? string.Format(NotificationConstants.Text.MovedToDoctorMessage, place, QueueNumberText(entry.QueueNumber))
                : string.Format(NotificationConstants.Text.MovedToDoctorWithReasonMessage, place, QueueNumberText(entry.QueueNumber), reason);
            return NotifyAsync(n => n.NotifyPatientAsync(appointment.PatientId,
                new NotificationContent(NotificationConstants.Text.MovedToDoctorTitle, message, NotificationConstants.Reference.Appointment, appointment.Id.ToString()),
                cancellationToken));
        }

        // The patient learns the number given at the desk
        private Task NotifyCheckedInAsync(Appointment appointment, QueueEntry? entry, Room? room, CancellationToken cancellationToken)
        {
            if (entry == null)
            {
                return Task.CompletedTask;
            }

            var number = QueueNumberText(entry.QueueNumber);
            var message = string.IsNullOrWhiteSpace(room?.RoomName)
                ? string.Format(NotificationConstants.Text.CheckedInMessage, number)
                : string.Format(NotificationConstants.Text.CheckedInWithPlaceMessage, number, room!.RoomName);
            return NotifyAsync(n => n.NotifyPatientAsync(appointment.PatientId,
                new NotificationContent(NotificationConstants.Text.CheckedInTitle, message, NotificationConstants.Reference.Appointment, appointment.Id.ToString()),
                cancellationToken));
        }

        // The room the waiting patient was sent to at check-in
        private static Room? GetCurrentRoom(Appointment appointment)
        {
            return appointment.QueueEntries
                .Where(q => q.QueueType == QueueConstants.ExaminationType && QueueConstants.ActiveStatuses.Contains(q.Status))
                .OrderByDescending(q => q.CreatedAt)
                .Select(q => q.Room)
                .FirstOrDefault();
        }

        public async Task<AppointmentResponse> SetPriorityAsync(long id, SetPriorityRequest request, CancellationToken cancellationToken = default)
        {
            var appointment = await _appointmentRepository.GetByIdWithDetailsAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);

            // Only someone who is checked in and still waiting has a place in the waiting list to change
            ConditionGuard.ThrowIf(appointment!.Status != AppointmentConstants.CheckedInStatus, ErrorConstants.AppointmentMessage.PriorityOnlyForWaiting);

            var priority = request.Priority!.Value;
            EnsureValidPriority(priority, request.Reason);

            var oldPriority = appointment.Priority;
            appointment.Priority = priority;
            // Back to normal clears the reason
            appointment.PriorityReason = PriorityReasonOf(priority, request.Reason);
            appointment.UpdatedAt = ClinicClock.UtcNow;

            await _appointmentRepository.UpdateAsync(appointment);

            // The queue board orders by its own copy of the priority, so it has to follow
            if (_queueService != null)
            {
                await _queueService.UpdatePriorityAsync(appointment.Id, QueueConstants.ExaminationType, priority, cancellationToken);
            }

            await _auditLogService.LogAsync(AuditConstants.AppointmentPriorityChanged, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                new { Priority = oldPriority }, new { appointment.Priority }, request.Reason?.Trim());

            return MapToResponse(appointment);
        }

        public async Task<StartExaminationResponse> StartExaminationAsync(long id, string doctorUserId, CancellationToken cancellationToken = default)
        {
            var doctorId = await _appointmentRepository.GetStaffProfileIdByUserIdAsync(doctorUserId);
            ConditionGuard.Ensure<NotFoundException>(doctorId != null, ErrorConstants.AppointmentMessage.DoctorProfileNotFound);

            var appointment = await _appointmentRepository.GetByIdWithExaminationAsync(id, cancellationToken)
                ?? await _appointmentRepository.GetByIdWithDetailsAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);

            // The waiting list of a doctor contains only that doctor's checked-in patients
            ConditionGuard.Ensure<ForbiddenException>(appointment!.DoctorId == doctorId, ErrorConstants.AppointmentMessage.NotAssignedDoctor);
            // A patient back from the X-ray room is still IN_SERVICE (same visit): the doctor resumes the examination
            // (an examination already finished, e.g. before minor surgery, is not reopened)
            var resuming = appointment.Status == AppointmentConstants.InServiceStatus
                && appointment.Examination?.ExaminationStatus == ExaminationConstants.InProgress;
            ConditionGuard.ThrowIf(appointment.Status != AppointmentConstants.CheckedInStatus && !resuming, ErrorConstants.AppointmentMessage.OnlyCheckedInCanBeStarted);
            ConditionGuard.ThrowIf(appointment.AppointmentDate != DateOnly.FromDateTime(ClinicClock.Today), ErrorConstants.AppointmentMessage.ExaminationWrongDay);

            // A doctor takes new patients only after starting the shift and until ending it; one already examined
            // (back from the X-ray) is still theirs
            if (appointment.Examination == null && _queueService != null)
            {
                ConditionGuard.ThrowIf(await _queueService.IsDoctorOffDutyAsync(doctorId!.Value, cancellationToken),
                    ErrorConstants.AppointmentMessage.DoctorNotOnShiftCannotStart);
            }

            // "Gọi" -> "Có mặt" -> "Bắt đầu khám": a queued patient is started only once marked present in the room
            if (_queueService != null)
            {
                var entry = await _queueService.GetActiveEntryAsync(appointment.Id, QueueConstants.ExaminationType, cancellationToken);
                ConditionGuard.ThrowIf(entry != null && entry.Status != QueueConstants.Attended && entry.Status != QueueConstants.InProgress,
                    ErrorConstants.QueueMessage.AttendBeforeStart);
            }

            // One patient at a time: the doctor must finish the current examination first
            var isExamining = await _appointmentRepository.HasAppointmentInServiceAsync(doctorId!.Value, appointment.AppointmentDate, appointment.Id);
            ConditionGuard.ThrowIf(isExamining, ErrorConstants.AppointmentMessage.DoctorAlreadyExamining);

            var now = ClinicClock.UtcNow;
            var oldStatus = appointment.Status;
            appointment.Status = AppointmentConstants.InServiceStatus;
            appointment.UpdatedAt = now;

            Examination examination;
            if (appointment.Examination != null)
            {
                // Resuming an existing examination (e.g. returning from X-ray / lab)
                examination = appointment.Examination;
                examination.UpdatedAt = now;
                await _appointmentRepository.UpdateAsync(appointment);
            }
            else
            {
                examination = new Examination
                {
                    PatientId = appointment.PatientId,
                    DoctorId = doctorId!.Value,
                    // The reason left when booking; the doctor corrects it during the examination
                    ChiefComplaint = appointment.Notes,
                    ExaminationStatus = ExaminationConstants.InProgress,
                    CreatedAt = now
                };

                await _appointmentRepository.SaveStartedExaminationAsync(appointment, examination, cancellationToken);
            }

            if (_queueService != null)
            {
                await _queueService.UpdateStatusAsync(appointment.Id, QueueConstants.ExaminationType, QueueConstants.InProgress, cancellationToken);
            }

            await _auditLogService.LogAsync(AuditConstants.AppointmentExaminationStarted, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                new { Status = oldStatus }, new { appointment.Status, ExaminationId = examination.Id, examination.ExaminationStatus });

            return new StartExaminationResponse
            {
                ExaminationId = examination.Id,
                AppointmentId = appointment.Id,
                PatientId = appointment.PatientId,
                DoctorId = examination.DoctorId,
                ExaminationStatus = examination.ExaminationStatus,
                AppointmentStatus = appointment.Status,
                ChiefComplaint = examination.ChiefComplaint
            };
        }

        public async Task<AppointmentResponse> CompleteExaminationAsync(long id, string doctorUserId, CancellationToken cancellationToken = default)
        {
            var doctorId = await _appointmentRepository.GetStaffProfileIdByUserIdAsync(doctorUserId);
            ConditionGuard.Ensure<NotFoundException>(doctorId != null, ErrorConstants.AppointmentMessage.DoctorProfileNotFound);

            var appointment = await _appointmentRepository.GetByIdWithExaminationAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null && appointment.DoctorId == doctorId,
                ErrorConstants.AppointmentMessage.AppointmentNotFound);

            ConditionGuard.ThrowIf(appointment!.Status != AppointmentConstants.InServiceStatus,
                ErrorConstants.AppointmentMessage.OnlyInServiceCanBeCompleted);
            var examination = appointment.Examination;
            ConditionGuard.ThrowIf(examination == null, ErrorConstants.AppointmentMessage.ExaminationNotFound);
            ConditionGuard.ThrowIf(examination!.ExaminationStatus != ExaminationConstants.InProgress,
                ErrorConstants.AppointmentMessage.ExaminationAlreadyLocked);

            await EnsureExaminationCanBeLockedAsync(appointment, examination, cancellationToken);

            var now = ClinicClock.UtcNow;
            var oldStatus = appointment.Status;
            LockExamination(appointment, examination, doctorUserId, now);

            appointment.Status = AppointmentConstants.CompletedStatus;
            appointment.UpdatedAt = now;

            await _appointmentRepository.UpdateAsync(appointment);

            if (_queueService != null)
            {
                await _queueService.UpdateStatusAsync(appointment.Id, QueueConstants.ExaminationType, QueueConstants.Completed, cancellationToken);
            }

            await _auditLogService.LogAsync(AuditConstants.AppointmentCompleted, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                new { Status = oldStatus }, new { appointment.Status, ExaminationId = examination.Id, examination.ExaminationStatus });
            // Money left on the visit (or a session done in it): the desk collects it before the patient leaves
            await DeskPaymentNotice.SendAsync(_cashierRepository, _notifications, appointment.PatientId, cancellationToken);

            await NotifyAsync(n => n.NotifyPatientAsync(appointment.PatientId,
                new NotificationContent(NotificationConstants.Text.ExaminationCompletedTitle,
                    string.Format(NotificationConstants.Text.ExaminationCompletedMessage, Dmy(appointment.AppointmentDate)),
                    NotificationConstants.Reference.Examination, examination.Id.ToString()), cancellationToken));

            // AD-9: never block clinical completion; attach soft payment warnings for the patient.
            var response = MapToResponse(appointment);
            response.PaymentWarnings = await TryBuildPaymentWarningsAsync(appointment.PatientId, cancellationToken);
            return response;
        }

        // A locked record cannot be filled in later: it must say something, and a prescription with medications must be
        // final, otherwise it would stay a draft for ever. The patient agrees to the plan (and is treated or booked) or
        // rejects it before the examination ends. Empty draft prescriptions are dropped.
        private async Task EnsureExaminationCanBeLockedAsync(Appointment appointment, Examination examination, CancellationToken cancellationToken)
        {
            var (diagnoses, draftPrescriptions) = await _appointmentRepository.GetExaminationCompletionCountsAsync(examination.Id, cancellationToken);
            // An examination (not a visit for a planned session) starts with asking the patient about the symptoms
            ConditionGuard.Ensure(appointment.TreatmentPlanStageId != null || ExaminationService.HasSymptoms(examination),
                ErrorConstants.ExaminationMessage.SymptomsRequiredToFinish);
            ConditionGuard.ThrowIf(diagnoses == 0 && string.IsNullOrWhiteSpace(examination.ClinicalNotes),
                ErrorConstants.ExaminationMessage.NothingRecorded);
            ConditionGuard.ThrowIf(draftPrescriptions > 0, ErrorConstants.ExaminationMessage.PrescriptionNotFinalized);
            ConditionGuard.ThrowIf(await _appointmentRepository.HasUndecidedPlanAsync(examination.Id, cancellationToken),
                ErrorConstants.ExaminationMessage.PlanNotDecided);
            await _appointmentRepository.RemoveEmptyDraftPrescriptionsAsync(examination.Id, cancellationToken);
        }

        // The examination is finished: the record is locked (follow-up and periodic recall set as usual)
        private static void LockExamination(Appointment appointment, Examination examination, string doctorUserId, DateTimeOffset now)
        {
            examination.ExaminationStatus = "Locked";
            examination.LockedAt = now;
            examination.LockedByUserId = doctorUserId;
            examination.UpdatedAt = now;
            ApplyPeriodicRecall(appointment, examination);
        }

        // BR-CRM-03: when the doctor set no follow-up, a service done today with a recall interval sets one
        // (the shortest interval wins, e.g. scaling every 6 months). The receptionist then reminds it like any follow-up.
        private static void ApplyPeriodicRecall(Appointment appointment, Examination examination)
        {
            if (examination.FollowUpDate != null || examination.FollowUpAppointmentId != null)
            {
                return;
            }

            var recalled = appointment.ServiceItems
                .Where(x => x.Service?.RecallIntervalMonths is > 0)
                .ToList();
            if (recalled.Count == 0)
            {
                return;
            }

            var months = recalled.Min(x => x.Service.RecallIntervalMonths!.Value);
            var names = string.Join(", ", recalled
                .Where(x => x.Service.RecallIntervalMonths == months)
                .Select(x => x.Service.ServiceName)
                .Distinct());
            examination.FollowUpDate = DateOnly.FromDateTime(ClinicClock.Today).AddMonths(months);
            var notes = $"Nhắc định kỳ {months} tháng: {names}";
            examination.FollowUpNotes = notes.Length <= 500 ? notes : notes[..500];
            examination.FollowUpIsRecall = true;
        }

        private async Task<List<PaymentWarning>> TryBuildPaymentWarningsAsync(
            int patientId,
            CancellationToken cancellationToken)
        {
            try
            {
                return await BuildPaymentWarningsAsync(patientId, cancellationToken);
            }
            catch (Exception ex)
            {
                // Clinical complete already persisted — warnings must not fail the HTTP response.
                _logger.LogWarning(ex, "Failed to build payment warnings for patient {PatientId} after examination complete.", patientId);
                return new List<PaymentWarning>();
            }
        }

        private async Task<List<PaymentWarning>> BuildPaymentWarningsAsync(
            int patientId,
            CancellationToken cancellationToken)
        {
            var warnings = new List<PaymentWarning>();
            if (_invoiceRepository is null)
            {
                return warnings;
            }

            var outstanding = await _invoiceRepository.GetOutstandingForPatientAsync(patientId, cancellationToken);
            foreach (var invoice in outstanding)
            {
                var remaining = MoneyHelper.Round(Math.Max(0m, invoice.FinalAmount - invoice.PaidAmount));
                if (remaining <= 0)
                {
                    continue;
                }

                warnings.Add(new PaymentWarning
                {
                    Code = PaymentConstants.WarningCode.OutstandingBalance,
                    Message = ErrorConstants.PaymentWarningMessage.OutstandingBalance,
                    InvoiceId = invoice.Id,
                    InvoiceNumber = invoice.InvoiceNumber,
                    RemainingAmount = remaining
                });
            }

            return warnings;
        }

        // Anything above normal needs a reason, so the order of the waiting list can be explained later
        private static void EnsureValidPriority(int priority, string? reason)
        {
            ConditionGuard.Ensure(PriorityConstants.AllowedLevels.Contains(priority), ErrorConstants.AppointmentMessage.PriorityInvalid);
            ConditionGuard.Ensure(priority == PriorityConstants.Normal || !string.IsNullOrWhiteSpace(reason),
                ErrorConstants.AppointmentMessage.PriorityReasonRequired);
        }

        // The reason is kept only while the patient is above normal priority
        private static string? PriorityReasonOf(int priority, string? reason)
        {
            if (priority == PriorityConstants.Normal || string.IsNullOrWhiteSpace(reason))
            {
                return null;
            }

            var trimmed = reason.Trim();
            return trimmed.Length > PriorityReasonMaxLength ? trimmed[..PriorityReasonMaxLength] : trimmed;
        }

        private const int PriorityReasonMaxLength = 500;

        private Task LogCreatedAsync(Appointment appointment, List<BookingLine> lines) =>
            _auditLogService.LogAsync(AuditConstants.AppointmentCreated, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                newValues: new
                {
                    appointment.Status,
                    appointment.AppointmentDate,
                    appointment.TimeSlotStart,
                    appointment.TimeSlotEnd,
                    appointment.DoctorId,
                    Services = lines.Select(l => l.DisplayName)
                });


        // In-app notifications are optional so unit tests can build the service without them
        private Task NotifyAsync(Func<INotificationService, Task> send) => _notifications == null ? Task.CompletedTask : send(_notifications);

        private static string Hm(TimeOnly? time) => time?.ToString("HH:mm") ?? string.Empty;
        private static string Dmy(DateOnly date) => date.ToString("dd/MM/yyyy");

        // A notification about one appointment: {0} time, {1} date. No patient or doctor name and no code; the
        // notification opens the appointment for the details
        private static NotificationContent Content(string title, string template, Appointment appointment)
        {
            var message = string.Format(template, Hm(appointment.TimeSlotStart), Dmy(appointment.AppointmentDate));
            return new NotificationContent(title, message, NotificationConstants.Reference.Appointment, appointment.Id.ToString());
        }

        // A new PENDING booking made online: every receptionist, so someone calls the patient back
        private Task NotifyNewOnlineBookingAsync(Appointment appointment) =>
            NotifyAsync(n => n.NotifyRolesAsync(new[] { RoleConstants.ReceptionistRole },
                Content(NotificationConstants.Text.NewOnlineBookingTitle, NotificationConstants.Text.NewOnlineBookingMessage, appointment)));

        // The doctor learns about a visit the clinic arranged (booked or moved by the desk, a follow-up once confirmed);
        // never about a booking the patient made online
        private Task NotifyDoctorOfNewAppointmentAsync(Appointment appointment) =>
            NotifyAsync(n => n.NotifyStaffAsync(appointment.DoctorId,
                Content(NotificationConstants.Text.NewAppointmentForDoctorTitle, NotificationConstants.Text.NewAppointmentForDoctorMessage, appointment)));

        // A patient whose treatment plan is approved or running gets no new visit until the plan is cancelled
        private async Task EnsureNoActiveTreatmentPlanAsync(int patientId)
        {
            ConditionGuard.ThrowIf(await _appointmentRepository.HasActiveTreatmentPlanAsync(patientId),
                ErrorConstants.AppointmentMessage.PatientHasActiveTreatmentPlan);
        }

        // A patient can only cancel or reschedule while the appointment is further away than the cutoff.
        // A cutoff of 0 means no limit: until check-in, even after the booked time
        private async Task EnsureBeforeCutoffAsync(Appointment appointment, string errorMessage)
        {
            var cutoffHours = await GetIntConfigAsync(ConfigKeyConstants.BookingCancelCutoffHours);
            if (cutoffHours <= 0)
            {
                return;
            }

            var startsAt = appointment.AppointmentDate.ToDateTime(appointment.TimeSlotStart ?? default);
            ConditionGuard.ThrowIf(startsAt - ClinicClock.Now < TimeSpan.FromHours(cutoffHours), errorMessage);
        }

        // Only an appointment that has not started yet can be cancelled or checked in
        private static bool IsOpen(Appointment appointment) =>
            appointment.Status == AppointmentConstants.PendingStatus || appointment.Status == AppointmentConstants.ConfirmedStatus;

        // A null owner means staff access. A patient only reaches their own appointments and their family members';
        // anyone else's looks like "not found"
        private static void EnsureOwnedBy(Appointment appointment, string? ownerUserId)
        {
            if (ownerUserId == null)
            {
                return;
            }

            ConditionGuard.Ensure<NotFoundException>(
                appointment.Patient != null && (appointment.Patient.UserId == ownerUserId || appointment.Patient.ManagedByUserId == ownerUserId),
                ErrorConstants.AppointmentMessage.AppointmentNotFound);
        }

        // Every booking is for someone whose record has a date of birth at least 3 years ago
        private static void EnsureBirthDateOnRecord(Patient patient)
        {
            ConditionGuard.Ensure(patient.DateOfBirth.HasValue, ErrorConstants.PatientMessage.DateOfBirthMissing);
            ConditionGuard.Ensure(PatientConstants.IsOldEnoughToBook(patient.DateOfBirth!.Value, DateOnly.FromDateTime(ClinicClock.Today)),
                ErrorConstants.PatientMessage.TooYoungToBook);
        }

        private async Task EnsurePatientPhoneVerifiedAsync(string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            ConditionGuard.Ensure<NotFoundException>(user != null, ErrorConstants.AppointmentMessage.PatientProfileNotFound);
            ConditionGuard.Ensure(
                user!.PhoneNumberConfirmed && !string.IsNullOrWhiteSpace(user.PhoneNumber),
                ErrorConstants.AppointmentMessage.PhoneNotVerified);
        }

        // Booked by the receptionist after agreeing the time with the patient: confirmed at once
        public Task<AppointmentResponse> ScheduleFollowUpAsync(
            long appointmentId, ScheduleFollowUpRequest request, string userId, CancellationToken cancellationToken = default)
            => ScheduleFollowUpCoreAsync(appointmentId, request, userId, false, cancellationToken);

        // Set by the doctor at the end of the visit: in the doctor's own shift, waiting for the receptionist to confirm it with the patient
        public Task<AppointmentResponse> ScheduleFollowUpByDoctorAsync(
            long appointmentId, ScheduleFollowUpRequest request, string doctorUserId, CancellationToken cancellationToken = default)
            => ScheduleFollowUpCoreAsync(appointmentId, request, doctorUserId, true, cancellationToken);

        private async Task<AppointmentResponse> ScheduleFollowUpCoreAsync(
            long appointmentId, ScheduleFollowUpRequest request, string userId, bool byDoctor, CancellationToken cancellationToken)
        {
            ConditionGuard.Ensure(request.Date.HasValue, ErrorConstants.AppointmentMessage.DateRequired);
            ConditionGuard.Ensure(request.SlotStart.HasValue, ErrorConstants.AppointmentMessage.SlotRequired);

            var originalAppointment = await _appointmentRepository.GetByIdWithExaminationAsync(appointmentId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(originalAppointment != null, ErrorConstants.AppointmentMessage.AppointmentNotFound);
            ConditionGuard.Ensure(originalAppointment!.Examination != null, ErrorConstants.AppointmentMessage.ExaminationNotFoundForAppointment);

            // Allow re-scheduling if the previously linked follow-up appointment was cancelled or marked no-show
            var existingFollowUp = originalAppointment.Examination!.FollowUpAppointment;
            var hasActiveFollowUp = existingFollowUp != null
                ? (existingFollowUp.Status != AppointmentConstants.CancelledStatus
                   && existingFollowUp.Status != AppointmentConstants.NoShowStatus)
                : originalAppointment.Examination.FollowUpAppointmentId != null;
            ConditionGuard.ThrowIf(hasActiveFollowUp, ErrorConstants.AppointmentMessage.FollowUpAlreadyScheduled);

            ConditionGuard.Ensure(request.Date!.Value > originalAppointment.AppointmentDate, ErrorConstants.ExaminationMessage.FollowUpDateMustBeFuture);

            var doctorId = request.DoctorId ?? originalAppointment.DoctorId;
            if (byDoctor)
            {
                doctorId = await _appointmentRepository.GetStaffProfileIdByUserIdAsync(userId);
                ConditionGuard.Ensure<ForbiddenException>(doctorId.HasValue, ErrorConstants.AppointmentMessage.DoctorProfileNotFound);
            }
            var lines = await ResolveBookingLinesAsync(request.ServiceId, request.VariantId);

            var (appointment, patient, slot) = await CreateBookingAsync(
                lines, request.Date!.Value, request.SlotStart!.Value, doctorId, request.Notes, userId,
                () => Task.FromResult(originalAppointment.Patient),
                excludeAppointmentId: originalAppointment.Id,
                parentAppointmentId: originalAppointment.Id);

            // Set by the doctor: waits for the receptionist to agree the time with the patient.
            // Booked by the receptionist: they already agreed it with the patient, so it is confirmed at once
            appointment.Status = byDoctor ? AppointmentConstants.PendingStatus : AppointmentConstants.ConfirmedStatus;
            appointment.UpdatedAt = ClinicClock.UtcNow;

            originalAppointment.Examination.FollowUpAppointmentId = appointment.Id;
            originalAppointment.Examination.FollowUpDate = appointment.AppointmentDate;
            if (!string.IsNullOrWhiteSpace(request.Notes))
            {
                originalAppointment.Examination.FollowUpNotes = request.Notes.Trim();
            }
            originalAppointment.Examination.UpdatedAt = ClinicClock.UtcNow;

            await _appointmentRepository.SaveChangesAsync();
            await NotifyAsync(n => n.NotifyPatientAsync(originalAppointment.PatientId,
                byDoctor
                    ? Content(NotificationConstants.Text.FollowUpProposedTitle, NotificationConstants.Text.FollowUpProposedMessage, appointment)
                    : Content(NotificationConstants.Text.AppointmentConfirmedTitle, NotificationConstants.Text.AppointmentConfirmedMessage, appointment), cancellationToken));
            if (!byDoctor)
            {
                // Confirmed at once: email the patient and tell the doctor, as when a booking is confirmed
                var confirmed = await _appointmentRepository.GetByIdWithDetailsAsync(appointment.Id, cancellationToken);
                if (confirmed != null)
                {
                    await SendConfirmationEmailAsync(confirmed);
                    await NotifyDoctorOfNewAppointmentAsync(confirmed);
                }
            }

            await _auditLogService.LogAsync(
                AuditConstants.AppointmentFollowUpScheduled,
                AuditConstants.AppointmentEntity,
                appointment.Id.ToString(),
                newValues: new
                {
                    ParentAppointmentId = originalAppointment.Id,
                    ExaminationId = originalAppointment.Examination.Id,
                    appointment.AppointmentDate,
                    appointment.TimeSlotStart,
                    DoctorId = doctorId,
                    appointment.Status
                });

            return ToResponse(appointment, patient, slot, lines);
        }

        private static AppointmentResponse MapToResponse(Appointment appointment)
        {
            var firstItem = appointment.ServiceItems.FirstOrDefault();
            // Room and queue number while the patient is in the clinic for this visit (only when the queue entries are loaded)
            var inClinic = appointment.Status == AppointmentConstants.CheckedInStatus || appointment.Status == AppointmentConstants.InServiceStatus;
            // After the examination, a patient sent to minor surgery holds the number of the minor surgery room
            var entry = inClinic
                ? appointment.QueueEntries?
                    .Where(q => (q.QueueType == QueueConstants.ExaminationType || q.QueueType == QueueConstants.MinorSurgeryType)
                        && QueueConstants.ActiveStatuses.Contains(q.Status))
                    .OrderByDescending(q => q.CreatedAt)
                    .FirstOrDefault()
                : null;
            return new AppointmentResponse
            {
                Id = appointment.Id,
                RoomId = entry?.RoomId,
                RoomName = entry?.Room?.RoomName,
                QueueNumber = entry?.QueueNumber,
                Priority = appointment.Priority,
                PatientId = appointment.PatientId,
                PatientCode = appointment.Patient?.PatientCode ?? string.Empty,
                PatientName = appointment.Patient?.FullName ?? string.Empty,
                // A family member has no contact details of its own: the desk calls the account holder
                PatientPhoneNumber = appointment.Patient?.PhoneNumber ?? appointment.Patient?.ManagedBy?.PhoneNumber ?? string.Empty,
                PatientGender = appointment.Patient?.Gender,
                PatientDateOfBirth = appointment.Patient?.DateOfBirth,
                PatientAddress = appointment.Patient?.Address,
                PatientEmail = appointment.Patient?.Email ?? appointment.Patient?.ManagedBy?.Email,
                PatientProvisional = appointment.Patient?.IsProvisional == true,
                ManagedByName = appointment.Patient?.ManagedBy?.Patient?.FullName,
                DoctorId = appointment.DoctorId,
                DoctorName = appointment.Doctor?.FullName,
                ServiceId = firstItem?.ServiceId ?? 0,
                ServiceName = firstItem?.Service?.ServiceName ?? string.Empty,
                Services = appointment.ServiceItems.Select(item => new AppointmentServiceResponse
                {
                    ServiceId = item.ServiceId,
                    ServiceName = item.Service?.ServiceName ?? string.Empty,
                    VariantId = item.VariantId,
                    VariantName = item.Variant?.VariantName,
                    DurationMinutes = item.DurationMinutes,
                    PriceAtBooking = item.PriceAtBooking
                }).ToList(),
                RequiredRoomType = RoomTypeOf(appointment),
                AppointmentType = appointment.AppointmentType,
                AppointmentDate = appointment.AppointmentDate,
                TimeSlotStart = appointment.TimeSlotStart,
                TimeSlotEnd = appointment.TimeSlotEnd,
                Status = appointment.Status,
                CheckInAt = appointment.CheckInAt,
                CancellationReason = appointment.CancellationReason,
                Notes = appointment.Notes,
                CreatedAt = appointment.CreatedAt,
                ParentAppointmentId = appointment.ParentAppointmentId,
                BookedByPatient = AppointmentOwnershipHelper.IsBookedByPatient(appointment),
                PlanSession = ToPlanSession(appointment.TreatmentPlanStage),
                ChargeExamFee = appointment.ChargeExamFee,
                ExaminationId = appointment.Examination?.Id,
                ExaminationStatus = appointment.Examination?.ExaminationStatus,
                FollowUp = appointment.Examination.ToFollowUpSummary()
            };
        }
    }
}
