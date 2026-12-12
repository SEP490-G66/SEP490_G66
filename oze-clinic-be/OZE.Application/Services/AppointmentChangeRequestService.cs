using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    // "Xin đổi / huỷ lịch": the patient asks about a visit the clinic arranged (a booked session or follow-up, or a
    // session with no appointment yet). The visit stays as it is; the front desk calls back, changes it with its usual
    // tools and records here what it did. Confirming a request to cancel a booked visit cancels that visit only: the
    // treatment session stays in the plan (BR-C01). When the patient does not want the session any more, the doctor in
    // charge is told and decides on the plan (BR-C03).
    public class AppointmentChangeRequestService : IAppointmentChangeRequestService
    {
        private static readonly string[] OpenAppointmentStatuses = { AppointmentConstants.PendingStatus, AppointmentConstants.ConfirmedStatus };
        private static readonly string[] OpenStageStatuses = { TreatmentPlanConstants.StageStatus.Scheduled, TreatmentPlanConstants.StageStatus.InProgress };

        private readonly IAppointmentChangeRequestRepository _repository;
        private readonly IPatientRepository _patientRepository;
        private readonly IAppointmentService _appointments;
        private readonly ITreatmentPlanService _treatmentPlans;
        private readonly IStaffRepository _staffRepository;
        private readonly INotificationService? _notifications;

        public AppointmentChangeRequestService(
            IAppointmentChangeRequestRepository repository,
            IPatientRepository patientRepository,
            IAppointmentService appointments,
            ITreatmentPlanService treatmentPlans,
            IStaffRepository staffRepository,
            INotificationService? notifications = null)
        {
            _repository = repository;
            _patientRepository = patientRepository;
            _appointments = appointments;
            _treatmentPlans = treatmentPlans;
            _staffRepository = staffRepository;
            _notifications = notifications;
        }

        public async Task<AppointmentChangeRequestResponse> CreateAsync(string patientUserId, CreateAppointmentChangeRequest request, CancellationToken cancellationToken = default)
        {
            // The account acts for its own profile or a family member's: whoever the visit belongs to
            Patient? patient = null;

            var type = request?.Type?.Trim() ?? string.Empty;
            var reason = request?.Reason?.Trim() ?? string.Empty;
            var note = request?.Note?.Trim() ?? string.Empty;
            var preferred = (request?.PreferredTimes ?? new List<string>()).Select(t => t?.Trim() ?? string.Empty).Where(t => t.Length > 0).ToList();
            ConditionGuard.Ensure(request!.AppointmentId.HasValue != request.TreatmentPlanStageId.HasValue, ErrorConstants.AppointmentChangeRequestMessage.TargetRequired);
            ConditionGuard.Ensure(AppointmentChangeRequestConstants.Types.Contains(type), ErrorConstants.AppointmentChangeRequestMessage.TypeInvalid);
            ConditionGuard.Ensure(reason.Length > 0, ErrorConstants.AppointmentChangeRequestMessage.ReasonRequired);
            ConditionGuard.Ensure(reason.Length <= AppointmentChangeRequestConstants.ReasonMaxLength, ErrorConstants.AppointmentChangeRequestMessage.ReasonInvalid);
            ConditionGuard.Ensure(note.Length <= AppointmentChangeRequestConstants.NoteMaxLength, ErrorConstants.AppointmentChangeRequestMessage.NoteInvalid);
            // Preferred times only matter when asking to move the visit
            if (type == AppointmentChangeRequestConstants.Type.Cancel)
            {
                preferred.Clear();
            }
            ConditionGuard.Ensure(
                preferred.Count <= AppointmentChangeRequestConstants.MaxPreferredTimes && preferred.All(t => t.Length <= AppointmentChangeRequestConstants.PreferredTimeMaxLength),
                ErrorConstants.AppointmentChangeRequestMessage.PreferredTimesInvalid);

            Appointment? appointment = null;
            TreatmentPlanStage? stage = null;
            if (request.AppointmentId is long appointmentId)
            {
                appointment = await _repository.GetAppointmentAsync(appointmentId, cancellationToken);
                patient = appointment == null ? null : await _patientRepository.GetAccessibleAsync(patientUserId ?? string.Empty, appointment.PatientId, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(patient != null, ErrorConstants.AppointmentChangeRequestMessage.VisitNotFound);
                ConditionGuard.Ensure(OpenAppointmentStatuses.Contains(appointment!.Status), ErrorConstants.AppointmentChangeRequestMessage.VisitNotOpen);
                // Their own booking they change directly
                ConditionGuard.Ensure(!AppointmentOwnershipHelper.IsBookedByPatient(appointment), ErrorConstants.AppointmentChangeRequestMessage.BookedByPatient);
            }
            else
            {
                stage = await _repository.GetStageAsync(request.TreatmentPlanStageId!.Value, cancellationToken);
                patient = stage == null ? null : await _patientRepository.GetAccessibleAsync(patientUserId ?? string.Empty, stage.TreatmentPlan.PatientId, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(patient != null, ErrorConstants.AppointmentChangeRequestMessage.VisitNotFound);
                ConditionGuard.Ensure(OpenStageStatuses.Contains(stage!.StageStatus), ErrorConstants.AppointmentChangeRequestMessage.VisitNotOpen);
            }

            // One open request per visit: the front desk calls back once
            ConditionGuard.Ensure(
                !await _repository.HasPendingAsync(appointment?.Id, appointment?.TreatmentPlanStageId ?? stage?.Id, cancellationToken),
                ErrorConstants.AppointmentChangeRequestMessage.AlreadyRequested);

            // "Không muốn làm buổi này nữa" only means something for a treatment session
            var isSession = appointment?.TreatmentPlanStageId != null || stage != null;
            var changeRequest = new AppointmentChangeRequest
            {
                PatientId = patient!.Id,
                AppointmentId = appointment?.Id,
                TreatmentPlanStageId = stage?.Id,
                RequestType = type,
                Reason = reason,
                PreferredTimes = preferred.Count > 0 ? string.Join('\n', preferred) : null,
                Note = note.Length > 0 ? note : null,
                Status = AppointmentChangeRequestConstants.Status.Pending,
                StopTreatment = request.StopTreatment && isSession && type == AppointmentChangeRequestConstants.Type.Cancel,
                CreatedAt = ClinicClock.UtcNow
            };
            _repository.Add(changeRequest);
            await _repository.SaveChangesAsync(cancellationToken);

            // The visit was read without tracking: hanging it on the saved (tracked) request made the next SaveChanges on
            // this DbContext (the receptionists' notification) meet a second copy of the patient and fail, so the
            // notification was lost. The response is built from a copy that EF does not see.
            var response = ToResponse(ForResponse(changeRequest, patient, appointment, stage));

            await NotifyAsync(n => n.NotifyRolesAsync(new[] { RoleConstants.ReceptionistRole },
                new NotificationContent(NotificationConstants.Text.ChangeRequestedTitle,
                    string.Format(NotificationConstants.Text.ChangeRequestedMessage, patient.FullName?.Trim() ?? string.Empty,
                        type == AppointmentChangeRequestConstants.Type.Reschedule ? "xin đổi" : "xin huỷ", VisitLabel(response), reason),
                    NotificationConstants.Reference.AppointmentChangeRequest, changeRequest.Id.ToString()), cancellationToken: cancellationToken));

            return response;
        }

        // patientId: one of the account's family members (null = its own profile)
        public async Task<List<AppointmentChangeRequestResponse>> GetMineAsync(string patientUserId, int? patientId = null, CancellationToken cancellationToken = default)
        {
            var patient = await _patientRepository.GetAccessibleAsync(patientUserId ?? string.Empty, patientId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(patient != null, ErrorConstants.AppointmentChangeRequestMessage.PatientNotFound);
            return (await _repository.GetByPatientAsync(patient!.Id, cancellationToken)).Select(ToResponse).ToList();
        }

        public async Task<AppointmentChangeRequestResponse> WithdrawAsync(string patientUserId, long id, CancellationToken cancellationToken = default)
        {
            var request = await _repository.GetTrackedAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(
                request != null && !string.IsNullOrEmpty(patientUserId)
                    && (request.Patient?.UserId == patientUserId || request.Patient?.ManagedByUserId == patientUserId),
                ErrorConstants.AppointmentChangeRequestMessage.RequestNotFound);
            ConditionGuard.Ensure(request!.Status == AppointmentChangeRequestConstants.Status.Pending, ErrorConstants.AppointmentChangeRequestMessage.NotPending);

            request.Status = AppointmentChangeRequestConstants.Status.Withdrawn;
            request.HandledAt = ClinicClock.UtcNow;
            await _repository.SaveChangesAsync(cancellationToken);
            return ToResponse(request);
        }

        public async Task<List<AppointmentChangeRequestResponse>> GetAllAsync(string? status, CancellationToken cancellationToken = default)
        {
            return (await _repository.GetAllAsync(string.IsNullOrWhiteSpace(status) ? null : status.Trim(), cancellationToken)).Select(ToResponse).ToList();
        }

        public async Task<AppointmentChangeRequestResponse> ResolveAsync(string staffUserId, long id, ResolveAppointmentChangeRequest request, CancellationToken cancellationToken = default)
        {
            var outcome = request?.Outcome?.Trim() ?? string.Empty;
            var note = request?.Note?.Trim() ?? string.Empty;
            ConditionGuard.Ensure(AppointmentChangeRequestConstants.Outcomes.Contains(outcome), ErrorConstants.AppointmentChangeRequestMessage.OutcomeInvalid);
            ConditionGuard.Ensure(note.Length <= AppointmentChangeRequestConstants.NoteMaxLength, ErrorConstants.AppointmentChangeRequestMessage.NoteInvalid);

            var changeRequest = await _repository.GetTrackedAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(changeRequest != null, ErrorConstants.AppointmentChangeRequestMessage.RequestNotFound);
            ConditionGuard.Ensure(changeRequest!.Status == AppointmentChangeRequestConstants.Status.Pending, ErrorConstants.AppointmentChangeRequestMessage.NotPending);

            // The patient asked to cancel and the front desk agrees: the booked visit is cancelled with the patient's
            // reason (audit, freed slot, doctor told). A visit already cancelled by hand is left as it is.
            if (outcome == AppointmentChangeRequestConstants.Status.Cancelled
                && changeRequest.RequestType == AppointmentChangeRequestConstants.Type.Cancel
                && changeRequest.Appointment != null
                && OpenAppointmentStatuses.Contains(changeRequest.Appointment.Status))
            {
                await _appointments.CancelAppointmentAsync(changeRequest.Appointment.Id, new CancelAppointmentRequest { Reason = changeRequest.Reason },
                    staffUserId, ownerUserId: null, cancellationToken);
                changeRequest.Appointment.Status = AppointmentConstants.CancelledStatus;
            }

            // The patient does not want the session any more: the visit is cancelled and the doctor in charge decides
            // about the session (BR-C03); the request stays open until then
            var session = changeRequest.Appointment?.TreatmentPlanStage ?? changeRequest.TreatmentPlanStage;
            var toDoctor = changeRequest.StopTreatment
                && outcome == AppointmentChangeRequestConstants.Status.Cancelled
                && changeRequest.RequestType == AppointmentChangeRequestConstants.Type.Cancel
                && session != null;

            changeRequest.Status = toDoctor ? AppointmentChangeRequestConstants.Status.WaitingDoctor : outcome;
            changeRequest.HandledByUserId = staffUserId;
            changeRequest.HandledAt = ClinicClock.UtcNow;
            changeRequest.HandlerNote = note.Length > 0 ? note : null;
            if (toDoctor)
            {
                changeRequest.ReviewDoctorId = session!.AssignedDoctorId ?? changeRequest.Appointment?.DoctorId ?? session.TreatmentPlan.CreatedByDoctorId;
            }
            await _repository.SaveChangesAsync(cancellationToken);

            var response = ToResponse(changeRequest);
            if (toDoctor)
            {
                await NotifyAsync(n => n.NotifyStaffAsync(changeRequest.ReviewDoctorId,
                    new NotificationContent(NotificationConstants.Text.StopTreatmentTitle,
                        string.Format(NotificationConstants.Text.StopTreatmentMessage, changeRequest.Patient?.FullName?.Trim() ?? string.Empty,
                            VisitLabel(response), session!.TreatmentPlan.PlanName, changeRequest.Reason),
                        NotificationConstants.Reference.AppointmentChangeRequest, changeRequest.Id.ToString()), cancellationToken));
            }

            var what = toDoctor
                ? "đã huỷ lịch hẹn, bác sĩ đang xem xét yêu cầu ngừng buổi điều trị"
                : outcome switch
                {
                    AppointmentChangeRequestConstants.Status.Rescheduled => "đã đổi lịch",
                    AppointmentChangeRequestConstants.Status.Cancelled => "đã huỷ lịch",
                    _ => "giữ nguyên lịch"
                };
            await NotifyAsync(n => n.NotifyPatientAsync(changeRequest.PatientId,
                new NotificationContent(NotificationConstants.Text.ChangeRequestHandledTitle,
                    string.Format(NotificationConstants.Text.ChangeRequestHandledMessage, VisitLabel(response), note.Length > 0 ? $"{what} ({note})" : what),
                    NotificationConstants.Reference.AppointmentChangeRequest, changeRequest.Id.ToString()), cancellationToken));
            return response;
        }

        public async Task<ChangeRequestFinanceResponse> GetFinanceAsync(long id, CancellationToken cancellationToken = default)
        {
            var changeRequest = await _repository.GetTrackedAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(changeRequest != null, ErrorConstants.AppointmentChangeRequestMessage.RequestNotFound);
            var session = changeRequest!.Appointment?.TreatmentPlanStage ?? changeRequest.TreatmentPlanStage;
            if (session == null)
            {
                return new ChangeRequestFinanceResponse();
            }
            var (paid, outstanding) = await _repository.GetPlanMoneyAsync(session.TreatmentPlanId, cancellationToken);
            return new ChangeRequestFinanceResponse { PaidAmount = paid, OutstandingAmount = outstanding };
        }

        public async Task<List<AppointmentChangeRequestResponse>> GetWaitingForDoctorAsync(string doctorUserId, CancellationToken cancellationToken = default)
        {
            var doctor = await _staffRepository.GetByUserIdAsync(doctorUserId ?? string.Empty);
            ConditionGuard.Ensure<NotFoundException>(doctor != null, ErrorConstants.DoctorScheduleMessage.DoctorNotFound);
            return (await _repository.GetWaitingForDoctorAsync(doctor!.Id, cancellationToken)).Select(ToResponse).ToList();
        }

        // The doctor in charge decides about the session the patient does not want any more: keep it (the front desk
        // books it again), cancel it alone, or stop the whole plan. Sessions done and their invoices never change.
        public async Task<AppointmentChangeRequestResponse> DecideAsync(string doctorUserId, long id, DecideAppointmentChangeRequest request, CancellationToken cancellationToken = default)
        {
            var decision = request?.Decision?.Trim() ?? string.Empty;
            var note = request?.Note?.Trim() ?? string.Empty;
            ConditionGuard.Ensure(AppointmentChangeRequestConstants.Decisions.Contains(decision), ErrorConstants.AppointmentChangeRequestMessage.DecisionInvalid);
            ConditionGuard.Ensure(note.Length > 0, ErrorConstants.AppointmentChangeRequestMessage.DoctorNoteRequired);
            ConditionGuard.Ensure(note.Length <= AppointmentChangeRequestConstants.NoteMaxLength, ErrorConstants.AppointmentChangeRequestMessage.NoteInvalid);

            var doctor = await _staffRepository.GetByUserIdAsync(doctorUserId ?? string.Empty);
            ConditionGuard.Ensure<NotFoundException>(doctor != null, ErrorConstants.DoctorScheduleMessage.DoctorNotFound);
            var changeRequest = await _repository.GetTrackedAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(changeRequest != null, ErrorConstants.AppointmentChangeRequestMessage.RequestNotFound);
            ConditionGuard.Ensure(changeRequest!.Status == AppointmentChangeRequestConstants.Status.WaitingDoctor, ErrorConstants.AppointmentChangeRequestMessage.NotWaitingDoctor);
            ConditionGuard.Ensure<ForbiddenException>(changeRequest.ReviewDoctorId == doctor!.Id, ErrorConstants.AppointmentChangeRequestMessage.NotReviewDoctor);
            var session = changeRequest.Appointment?.TreatmentPlanStage ?? changeRequest.TreatmentPlanStage;
            ConditionGuard.Ensure<NotFoundException>(session != null, ErrorConstants.TreatmentPlanMessage.StageNotFound);

            if (decision == AppointmentChangeRequestConstants.Decision.CancelSession)
            {
                await _treatmentPlans.CancelSessionAsync(session!.Id, note, request!.PlanOutcome?.Trim(), doctorUserId!, cancellationToken);
            }
            else if (decision == AppointmentChangeRequestConstants.Decision.StopPlan)
            {
                await _treatmentPlans.CancelAsync(session!.TreatmentPlan?.Id ?? session.TreatmentPlanId, new CancelTreatmentPlanRequest { Reason = note }, doctorUserId!, canViewAll: false, cancellationToken);
            }

            changeRequest.Status = AppointmentChangeRequestConstants.Status.Cancelled;
            changeRequest.DoctorDecision = decision;
            changeRequest.DoctorNote = note;
            changeRequest.DoctorHandledAt = ClinicClock.UtcNow;
            await _repository.SaveChangesAsync(cancellationToken);

            // Read again: the plan and its sessions changed
            var response = ToResponse((await _repository.GetTrackedAsync(id, cancellationToken))!);
            var what = decision switch
            {
                AppointmentChangeRequestConstants.Decision.KeepSession => "giữ buổi điều trị, lễ tân sẽ gọi để xếp lịch mới",
                AppointmentChangeRequestConstants.Decision.CancelSession => "huỷ buổi điều trị này",
                _ => "ngừng kế hoạch điều trị"
            };
            var message = string.Format(NotificationConstants.Text.DoctorDecidedMessage, VisitLabel(response), what, note);
            await NotifyAsync(n => n.NotifyPatientAsync(changeRequest.PatientId,
                new NotificationContent(NotificationConstants.Text.DoctorDecidedTitle, message,
                    NotificationConstants.Reference.AppointmentChangeRequest, changeRequest.Id.ToString()), cancellationToken));
            await NotifyAsync(n => n.NotifyRolesAsync(new[] { RoleConstants.ReceptionistRole },
                new NotificationContent(NotificationConstants.Text.DoctorDecidedTitle, $"{changeRequest.Patient?.FullName?.Trim()}: {message}",
                    NotificationConstants.Reference.AppointmentChangeRequest, changeRequest.Id.ToString()), cancellationToken: cancellationToken));
            return response;
        }

        private static AppointmentChangeRequest ForResponse(AppointmentChangeRequest saved, Patient patient, Appointment? appointment, TreatmentPlanStage? stage) => new()
        {
            Id = saved.Id,
            PatientId = saved.PatientId,
            AppointmentId = saved.AppointmentId,
            TreatmentPlanStageId = saved.TreatmentPlanStageId,
            RequestType = saved.RequestType,
            Reason = saved.Reason,
            PreferredTimes = saved.PreferredTimes,
            Note = saved.Note,
            Status = saved.Status,
            StopTreatment = saved.StopTreatment,
            CreatedAt = saved.CreatedAt,
            Patient = patient,
            Appointment = appointment,
            TreatmentPlanStage = stage
        };

        private Task NotifyAsync(Func<INotificationService, Task> send) => _notifications == null ? Task.CompletedTask : send(_notifications);

        private static string VisitLabel(AppointmentChangeRequestResponse response)
        {
            var day = response.VisitDate?.ToString("dd/MM") ?? "buổi chưa có ngày";
            return $"{response.VisitTitle} ({day})";
        }

        private static AppointmentChangeRequestResponse ToResponse(AppointmentChangeRequest request)
        {
            var appointment = request.Appointment;
            // A request about a booked session reads its plan through the appointment
            var stage = request.TreatmentPlanStage ?? appointment?.TreatmentPlanStage;
            var plan = stage?.TreatmentPlan;
            var counted = plan?.Stages?.Where(s => s.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled).OrderBy(s => s.StageNumber).ToList();
            var position = counted != null && stage != null ? counted.FindIndex(s => s.Id == stage.Id) : -1;

            string title;
            if (appointment != null)
            {
                var names = appointment.ServiceItems.Select(i => i.Variant?.VariantName ?? i.Service?.ServiceName).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
                title = stage?.StageName ?? (names.Count > 0 ? string.Join(", ", names) : "Lịch hẹn");
            }
            else
            {
                title = stage?.StageName ?? "Buổi điều trị";
            }

            return new AppointmentChangeRequestResponse
            {
                Id = request.Id,
                Type = request.RequestType,
                Status = request.Status,
                Reason = request.Reason,
                PreferredTimes = string.IsNullOrEmpty(request.PreferredTimes) ? new List<string>() : request.PreferredTimes.Split('\n').ToList(),
                Note = request.Note,
                CreatedAt = request.CreatedAt,
                HandledAt = request.HandledAt,
                HandlerNote = request.HandlerNote,
                PatientId = request.PatientId,
                PatientCode = request.Patient?.PatientCode ?? string.Empty,
                PatientName = request.Patient?.FullName ?? string.Empty,
                PatientPhoneNumber = request.Patient?.PhoneNumber ?? string.Empty,
                AppointmentId = request.AppointmentId,
                AppointmentCode = request.AppointmentId is long id ? $"LH{id:D6}" : null,
                TreatmentPlanStageId = stage?.Id,
                VisitDate = appointment?.AppointmentDate ?? stage?.ScheduledDate,
                TimeSlotStart = appointment?.TimeSlotStart,
                TimeSlotEnd = appointment?.TimeSlotEnd,
                VisitTitle = title,
                DoctorName = appointment?.Doctor?.FullName ?? plan?.CreatedByDoctor?.FullName,
                PlanName = plan?.PlanName,
                StageNumber = position >= 0 ? position + 1 : stage?.StageNumber,
                TotalStages = counted?.Count ?? plan?.TotalStages,
                IsFollowUp = appointment?.ParentAppointmentId != null && stage == null,
                StopTreatment = request.StopTreatment,
                TreatmentPlanId = plan?.Id,
                PlanStatus = plan?.Status,
                PlanStages = plan?.Stages?.OrderBy(s => s.StageNumber)
                    .Select(s => new ChangeRequestPlanStage { Id = s.Id, StageNumber = s.StageNumber, StageName = s.StageName, Status = s.StageStatus })
                    .ToList() ?? new List<ChangeRequestPlanStage>(),
                // Who reviews a request to stop the session: chosen when the desk sends it, else who it would go to
                ReviewDoctorName = request.ReviewDoctor?.FullName ?? stage?.AssignedDoctor?.FullName ?? appointment?.Doctor?.FullName ?? plan?.CreatedByDoctor?.FullName,
                DoctorDecision = request.DoctorDecision,
                DoctorNote = request.DoctorNote,
                DoctorHandledAt = request.DoctorHandledAt
            };
        }
    }
}
