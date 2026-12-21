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
    public class TreatmentPlanService : ITreatmentPlanService
    {
        private readonly ITreatmentPlanRepository _treatmentPlanRepository;
        private readonly IStaffRepository _staffRepository;
        private readonly IMedicalRecordRepository _medicalRecordRepository;
        private readonly IServiceRepository _serviceRepository;
        private readonly INotificationService? _notifications;
        private readonly ICashierService? _cashier;
        private readonly IQueueService? _queueService;

        // Procedure names the doctor picks from; optional so unit tests can leave it out
        private readonly ICatalogRepository? _catalog;

        public TreatmentPlanService(
            ITreatmentPlanRepository treatmentPlanRepository,
            IStaffRepository staffRepository,
            IMedicalRecordRepository medicalRecordRepository,
            IServiceRepository serviceRepository,
            INotificationService? notifications = null,
            ICashierService? cashier = null,
            IQueueService? queueService = null,
            ICatalogRepository? catalog = null)
        {
            _catalog = catalog;
            _queueService = queueService;
            _treatmentPlanRepository = treatmentPlanRepository;
            _staffRepository = staffRepository;
            _medicalRecordRepository = medicalRecordRepository;
            _serviceRepository = serviceRepository;
            _notifications = notifications;
            _cashier = cashier;
        }

        // A finished session is linked to its visit and the plan invoice follows its cost (cashier pages). Optional so unit tests can skip it.
        private Task SessionChangedAsync(TreatmentPlan plan, TreatmentPlanStage stage, int doctorId, CancellationToken cancellationToken) =>
            _cashier == null ? Task.CompletedTask : _cashier.OnSessionChangedAsync(plan.Id, stage.Id, doctorId, cancellationToken);


        // In-app notifications are optional so unit tests can build the service without them
        private Task NotifyAsync(Func<INotificationService, Task> send) => _notifications == null ? Task.CompletedTask : send(_notifications);

        // A doctor works only on the plans of patients they examine, like the medical record itself
        private async Task<StaffProfile> EnsureAccessAsync(string userId, TreatmentPlan plan)
        {
            var doctor = await _staffRepository.GetByUserIdAsync(userId);
            ConditionGuard.Ensure<NotFoundException>(doctor != null, ErrorConstants.DoctorScheduleMessage.DoctorNotFound);
            var hasAccess = plan.CreatedByDoctorId == doctor!.Id
                || await _medicalRecordRepository.HasDoctorAccessAsync(doctor.Id, plan.PatientId);
            ConditionGuard.Ensure<ForbiddenException>(hasAccess, ErrorConstants.TreatmentPlanMessage.NoAccess);
            return doctor;
        }

        public async Task<TreatmentPlanProgressResponse> CreateAsync(
            long examinationId,
            CreateTreatmentPlanRequest request,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var doctor = await _staffRepository.GetByUserIdAsync(userId);
            ConditionGuard.Ensure<NotFoundException>(doctor != null, ErrorConstants.DoctorScheduleMessage.DoctorNotFound);

            // Only the examining doctor plans, and only while the examination is still open
            var examination = await _treatmentPlanRepository.GetExaminationAsync(examinationId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(examination != null, ErrorConstants.MedicalRecordMessage.ExaminationNotFound);
            ConditionGuard.Ensure<ForbiddenException>(examination!.DoctorId == doctor!.Id, ErrorConstants.ExaminationMessage.NotExaminingDoctor);
            ConditionGuard.Ensure(examination.ExaminationStatus == ExaminationConstants.InProgress, ErrorConstants.ExaminationMessage.AlreadyLocked);

            var hasOpenPlan = await _treatmentPlanRepository.HasOpenPlanAsync(examinationId, cancellationToken);
            ConditionGuard.ThrowIf(hasOpenPlan, ErrorConstants.TreatmentPlanMessage.OpenPlanExists);

            var validStages = await ValidateStagesAsync(request.Stages, cancellationToken);

            var now = ClinicClock.UtcNow;
            var plan = new TreatmentPlan
            {
                ExaminationId = examination.Id,
                PatientId = examination.PatientId,
                CreatedByDoctorId = doctor.Id,
                PlanName = request.PlanName.Trim(),
                Description = Clean(request.Description),
                Status = TreatmentPlanConstants.Draft,
                CreatedAt = now
            };

            foreach (var validStage in validStages)
            {
                var stage = new TreatmentPlanStage
                {
                    StageStatus = TreatmentPlanConstants.StageStatus.Scheduled,
                    CreatedAt = now
                };
                ApplyStage(stage, validStage!, plan.Stages.Count + 1, plan.CreatedByDoctorId);
                plan.Stages.Add(stage);
            }

            SetTotals(plan);

            // Saving the examination row checks its row version: two plans created at once, or a plan racing
            // with "complete examination", end in 409 instead of slipping past the checks above
            examination.UpdatedAt = now;

            await _treatmentPlanRepository.AddAsync(plan, cancellationToken);
            await _treatmentPlanRepository.SaveChangesAsync(cancellationToken);

            // Read back with service names for the response
            var created = await _treatmentPlanRepository.GetByIdWithStagesAsync(plan.Id, cancellationToken);
            return ToProgressResponse(created!);
        }

        public async Task<TreatmentPlanProgressResponse> CreateAsync(
            CreateTreatmentPlanRequest request,
            string userId,
            CancellationToken cancellationToken = default)
        {
            ConditionGuard.Ensure(request.ExaminationId.HasValue, ErrorConstants.TreatmentPlanMessage.ExaminationIdRequired);
            return await CreateAsync(request.ExaminationId.Value, request, userId, cancellationToken);
        }

        // A plan the patient agreed to is changed during a visit by a new version: the sessions done (or cancelled) stay
        // in the old version as history, the sessions still to come move to the new one (same ids, so their bookings
        // and invoice lines follow) and can be changed there. The plan invoice and the payment option move along.
        public async Task<TreatmentPlanProgressResponse> CreateNewVersionAsync(
            long treatmentPlanId,
            UpdateTreatmentPlanRequest request,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var oldPlan = await _treatmentPlanRepository.GetTrackedByIdWithStagesAsync(treatmentPlanId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(oldPlan != null, ErrorConstants.TreatmentPlanMessage.PlanNotFound);
            var doctor = await EnsureAccessAsync(userId, oldPlan!);

            // Draft / Proposed are edited directly; only an agreed plan gets a new version
            var canCreateVersion = oldPlan!.Status == TreatmentPlanConstants.Approved
                || oldPlan.Status == TreatmentPlanConstants.InProgress;
            ConditionGuard.Ensure(canCreateVersion, ErrorConstants.TreatmentPlanMessage.CannotCreateNewVersion);

            // Something came up while examining or treating: the doctor changes the plan inside the visit
            var examining = (await _medicalRecordRepository.GetExaminationsAsync(oldPlan.PatientId) ?? new List<Examination>())
                .Any(e => e.ExaminationStatus == ExaminationConstants.InProgress && e.DoctorId == doctor.Id);
            ConditionGuard.Ensure(examining, ErrorConstants.TreatmentPlanMessage.PlanEditOnlyInExamination);
            ConditionGuard.Ensure(request.Stages != null && request.Stages.Count > 0, ErrorConstants.TreatmentPlanMessage.StagesRequired);

            var keptIds = request.Stages!.Where(s => s.Id.HasValue).Select(s => s.Id!.Value).ToList();
            ConditionGuard.Ensure(keptIds.Count == keptIds.Distinct().Count(), ErrorConstants.TreatmentPlanMessage.DuplicateStage);
            var oldStages = oldPlan.Stages.ToDictionary(s => s.Id);
            ConditionGuard.Ensure<NotFoundException>(keptIds.All(oldStages.ContainsKey), ErrorConstants.TreatmentPlanMessage.StageNotFound);
            var open = oldPlan.Stages
                .Where(s => s.StageStatus == TreatmentPlanConstants.StageStatus.Scheduled || s.StageStatus == TreatmentPlanConstants.StageStatus.InProgress)
                .ToList();
            ConditionGuard.Ensure(keptIds.All(id => open.Any(s => s.Id == id)), ErrorConstants.TreatmentPlanMessage.StageNotMovable);
            // A session being treated goes on in the new version as it is
            var inProgressIds = open.Where(s => s.StageStatus == TreatmentPlanConstants.StageStatus.InProgress).Select(s => s.Id).ToHashSet();
            ConditionGuard.Ensure(inProgressIds.All(keptIds.Contains), ErrorConstants.TreatmentPlanMessage.LockedStageChanged);
            var startedInOld = StartedIds(oldPlan.Stages,
                await _treatmentPlanRepository.GetInvoicedStageIdsAsync(oldPlan.Id, cancellationToken) ?? new List<long>());
            var startedElsewhere = await _treatmentPlanRepository.GetStartedInOtherVersionsAsync(oldPlan.ExaminationId, oldPlan.PatientId, oldPlan.Id,
                cancellationToken) ?? new List<TreatmentPlanStartedServiceResponse>();
            ConditionGuard.ThrowIf(DropsUnpaidRest(oldPlan.Stages, request.Stages, startedInOld, startedElsewhere),
                ErrorConstants.TreatmentPlanMessage.UnpaidRestRemoved);

            // Only the sessions that change are checked: one being treated keeps its (maybe past) date and its service
            bool Unchanged(UpdateTreatmentPlanStageRequest s) => s.Id.HasValue && inProgressIds.Contains(s.Id.Value);
            // The new version keeps the price agreed: each service line costs what its sessions still to do cost in the
            // old version (not the price list's price now), and a session kept with the same service keeps its share
            var previousLines = open
                .GroupBy(s => (s.ServiceId, s.ServiceVariantId))
                .ToDictionary(g => g.Key, g => new PreviousLine(g.Sum(s => s.EstimatedCost), g.Max(s => s.Quantity)));
            decimal? KeptShare(CreateTreatmentPlanStageRequest s) =>
                s is UpdateTreatmentPlanStageRequest { Id: { } id } && oldStages[id] is var old
                    && old.ServiceId == s.ServiceId && old.ServiceVariantId == s.ServiceVariantId && old.Quantity == (s.Quantity ?? 1)
                    ? old.EstimatedCost
                    : null;
            var validStages = await ValidateStagesAsync(request.Stages, cancellationToken,
                s => s is UpdateTreatmentPlanStageRequest u && Unchanged(u) ? oldStages[u.Id!.Value] : null,
                previousLines, KeptShare);

            var now = ClinicClock.UtcNow;

            var newPlan = new TreatmentPlan
            {
                ExaminationId = oldPlan.ExaminationId,
                PatientId = oldPlan.PatientId,
                CreatedByDoctorId = oldPlan.CreatedByDoctorId,
                PlanVersion = oldPlan.PlanVersion + 1,
                PlanName = request.PlanName.Trim(),
                Description = Clean(request.Description),
                // The patient agrees to the change in the visit, so the new version is agreed at once
                Status = inProgressIds.Count > 0 ? TreatmentPlanConstants.InProgress : TreatmentPlanConstants.Approved,
                ApprovedAt = now,
                CreatedAt = now
            };

            // Sessions of the new version are numbered after the ones that stay in the old version
            var firstNumber = oldPlan.Stages.Where(s => !open.Contains(s)).Select(s => s.StageNumber).DefaultIfEmpty(0).Max();
            for (var i = 0; i < request.Stages.Count; i++)
            {
                var stageId = request.Stages[i].Id;
                TreatmentPlanStage stage;
                if (stageId.HasValue)
                {
                    stage = oldStages[stageId.Value];
                    oldPlan.Stages.Remove(stage);
                    stage.UpdatedAt = now;
                }
                else
                {
                    stage = new TreatmentPlanStage
                    {
                        StageStatus = TreatmentPlanConstants.StageStatus.Scheduled,
                        CreatedAt = now
                    };
                }

                stage.TreatmentPlan = newPlan;
                newPlan.Stages.Add(stage);
                if (Unchanged(request.Stages[i]))
                {
                    stage.StageNumber = firstNumber + i + 1;
                    continue;
                }

                ApplyStage(stage, validStages[i]!, firstNumber + i + 1, newPlan.CreatedByDoctorId);
            }

            // Sessions left out stay in the old version as cancelled, with the visits booked for them
            var dropped = open.Where(s => !keptIds.Contains(s.Id)).ToList();
            foreach (var stage in dropped)
            {
                stage.StageStatus = TreatmentPlanConstants.StageStatus.Cancelled;
                stage.UpdatedAt = now;
            }

            if (dropped.Count > 0)
            {
                var appointments = await _treatmentPlanRepository.GetOpenSessionAppointmentsAsync(dropped.Select(s => s.Id).ToList(), cancellationToken);
                foreach (var appointment in appointments)
                {
                    appointment.Status = AppointmentConstants.CancelledStatus;
                    appointment.CancellationReason = TreatmentPlanConstants.SessionAppointmentCancelReason;
                    appointment.CancelledAt = now;
                    appointment.CancelledByUserId = userId;
                    appointment.UpdatedAt = now;
                }
            }

            SetTotals(newPlan);

            oldPlan.Status = TreatmentPlanConstants.Superseded;
            oldPlan.UpdatedAt = now;

            // What the patient paid on the plan goes on counting for the new version
            var invoices = await _treatmentPlanRepository.GetTrackedPlanInvoicesAsync(oldPlan.Id, cancellationToken) ?? new List<Invoice>();
            foreach (var invoice in invoices)
            {
                invoice.TreatmentPlan = newPlan;
                invoice.UpdatedAt = now;
            }

            await _treatmentPlanRepository.AddAsync(newPlan, cancellationToken);
            await _treatmentPlanRepository.SaveChangesAsync(cancellationToken);
            if (_cashier != null)
            {
                await _cashier.OnPlanChangedAsync(newPlan.Id, cancellationToken);
            }

            // The patient agreed to the change in the visit; the notification keeps a copy of it for them
            var sessions = newPlan.Stages.Count(s => s.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled);
            await NotifyAsync(n => n.NotifyPatientAsync(newPlan.PatientId,
                new NotificationContent(NotificationConstants.Text.TreatmentPlanUpdatedForPatientTitle,
                    string.Format(NotificationConstants.Text.TreatmentPlanUpdatedForPatientMessage,
                        newPlan.PlanName ?? string.Empty, newPlan.PlanVersion, sessions),
                    NotificationConstants.Reference.TreatmentPlan, newPlan.Id.ToString()), cancellationToken));

            var created = await _treatmentPlanRepository.GetByIdWithStagesAsync(newPlan.Id, cancellationToken);
            return await WithInvoicedAsync(ToProgressResponse(created!), cancellationToken);
        }

        public async Task<TreatmentPlanProgressResponse> UpdateAsync(
            long treatmentPlanId,
            UpdateTreatmentPlanRequest request,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var plan = await _treatmentPlanRepository.GetTrackedByIdWithStagesAsync(treatmentPlanId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(plan != null, ErrorConstants.TreatmentPlanMessage.PlanNotFound);
            var doctor = await EnsureAccessAsync(userId, plan!);

            // An agreed plan is changed with a new version (CreateNewVersionAsync)
            ConditionGuard.Ensure(plan!.Status == TreatmentPlanConstants.Draft || plan.Status == TreatmentPlanConstants.Proposed,
                ErrorConstants.TreatmentPlanMessage.PlanNotEditable);
            // A plan the patient agreed to changes only during a visit (something came up while examining or treating),
            // and the sessions already done, being done, booked or invoiced stay as they are
            var agreed = plan.Status == TreatmentPlanConstants.Approved || plan.Status == TreatmentPlanConstants.InProgress;
            var lockedIds = new HashSet<long>();
            if (agreed)
            {
                var examining = (await _medicalRecordRepository.GetExaminationsAsync(plan.PatientId) ?? new List<Examination>())
                    .Any(e => e.ExaminationStatus == ExaminationConstants.InProgress && e.DoctorId == doctor.Id);
                ConditionGuard.Ensure(examining, ErrorConstants.TreatmentPlanMessage.PlanEditOnlyInExamination);
                var invoicedIds = await _treatmentPlanRepository.GetInvoicedStageIdsAsync(plan.Id, cancellationToken) ?? new List<long>();
                lockedIds = plan.Stages
                    .Where(s => s.StageStatus != TreatmentPlanConstants.StageStatus.Scheduled || s.AppointmentId != null || invoicedIds.Contains(s.Id))
                    .Select(s => s.Id)
                    .ToHashSet();
            }
            else
            {
                var invoiced = await _treatmentPlanRepository.IsInvoicedAsync(plan.Id, cancellationToken);
                ConditionGuard.ThrowIf(invoiced, ErrorConstants.TreatmentPlanMessage.PlanInvoiced);
            }

            var validStages = await ValidateStagesAsync(request.Stages, cancellationToken,
                s => s is UpdateTreatmentPlanStageRequest u && u.Id.HasValue && lockedIds.Contains(u.Id.Value)
                    ? plan.Stages.FirstOrDefault(x => x.Id == u.Id.Value)
                    : null);

            // A stage sent with an id is kept and changed, one left out is removed, one without an id is new
            var keptIds = request.Stages.Where(s => s.Id.HasValue).Select(s => s.Id!.Value).ToList();
            ConditionGuard.Ensure(keptIds.Count == keptIds.Distinct().Count(), ErrorConstants.TreatmentPlanMessage.DuplicateStage);
            var existingStages = plan.Stages.ToDictionary(s => s.Id);
            ConditionGuard.Ensure<NotFoundException>(keptIds.All(existingStages.ContainsKey), ErrorConstants.TreatmentPlanMessage.StageNotFound);
            ConditionGuard.Ensure(lockedIds.All(keptIds.Contains), ErrorConstants.TreatmentPlanMessage.LockedStageChanged);
            if (agreed)
            {
                var started = StartedIds(plan.Stages,
                    await _treatmentPlanRepository.GetInvoicedStageIdsAsync(plan.Id, cancellationToken) ?? new List<long>());
                var startedElsewhere = await _treatmentPlanRepository.GetStartedInOtherVersionsAsync(plan.ExaminationId, plan.PatientId, plan.Id,
                    cancellationToken) ?? new List<TreatmentPlanStartedServiceResponse>();
                ConditionGuard.ThrowIf(DropsUnpaidRest(plan.Stages, request.Stages, started, startedElsewhere),
                    ErrorConstants.TreatmentPlanMessage.UnpaidRestRemoved);
            }

            foreach (var removedStage in plan.Stages.Where(s => !keptIds.Contains(s.Id)).ToList())
            {
                plan.Stages.Remove(removedStage);
            }

            var now = ClinicClock.UtcNow;
            for (var i = 0; i < validStages.Count; i++)
            {
                var stageId = request.Stages[i].Id;
                TreatmentPlanStage stage;
                if (stageId.HasValue && lockedIds.Contains(stageId.Value))
                {
                    // Kept as it is; only its place in the order follows the list
                    existingStages[stageId.Value].StageNumber = i + 1;
                    continue;
                }
                if (stageId.HasValue)
                {
                    stage = existingStages[stageId.Value];
                    stage.UpdatedAt = now;
                }
                else
                {
                    stage = new TreatmentPlanStage
                    {
                        StageStatus = TreatmentPlanConstants.StageStatus.Scheduled,
                        CreatedAt = now
                    };
                    plan.Stages.Add(stage);
                }

                ApplyStage(stage, validStages[i]!, i + 1, plan.CreatedByDoctorId);
            }

            plan.PlanName = request.PlanName.Trim();
            plan.Description = Clean(request.Description);
            SetTotals(plan);

            // A plan already shown to the patient goes back to draft: the patient has to see the new version
            if (plan.Status == TreatmentPlanConstants.Proposed)
            {
                plan.Status = TreatmentPlanConstants.Draft;
            }

            plan.UpdatedAt = now;

            await _treatmentPlanRepository.SaveChangesAsync(cancellationToken);

            var updated = await _treatmentPlanRepository.GetByIdWithStagesAsync(plan.Id, cancellationToken);
            return await WithInvoicedAsync(ToProgressResponse(updated!), cancellationToken);
        }

        public async Task DeleteAsync(
            long treatmentPlanId,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var plan = await _treatmentPlanRepository.GetTrackedByIdWithStagesAsync(treatmentPlanId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(plan != null, ErrorConstants.TreatmentPlanMessage.PlanNotFound);
            await EnsureAccessAsync(userId, plan!);

            // Only a draft is thrown away; a plan the patient has seen is cancelled instead, so its history stays
            ConditionGuard.Ensure(plan!.Status == TreatmentPlanConstants.Draft, ErrorConstants.TreatmentPlanMessage.OnlyDraftCanBeDeleted);
            var invoiced = await _treatmentPlanRepository.IsInvoicedAsync(plan.Id, cancellationToken);
            ConditionGuard.ThrowIf(invoiced, ErrorConstants.TreatmentPlanMessage.PlanInvoiced);

            _treatmentPlanRepository.Remove(plan);
            await _treatmentPlanRepository.SaveChangesAsync(cancellationToken);
        }

        // Draft -> Proposed: the doctor has finished the plan and shows it to the patient
        public async Task<TreatmentPlanProgressResponse> ProposeAsync(
            long treatmentPlanId,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var plan = await LoadForStatusChangeAsync(treatmentPlanId, userId, canViewAll: false, cancellationToken);
            ConditionGuard.Ensure(plan.Status == TreatmentPlanConstants.Draft, ErrorConstants.TreatmentPlanMessage.OnlyDraftCanBeProposed);
            ConditionGuard.Ensure(plan.Stages.Count > 0, ErrorConstants.TreatmentPlanMessage.StagesRequired);

            plan.Status = TreatmentPlanConstants.Proposed;
            plan.UpdatedAt = ClinicClock.UtcNow;

            await _treatmentPlanRepository.SaveChangesAsync(cancellationToken);
            return ToProgressResponse(plan);
        }

        // Proposed -> Approved: the doctor saved the plan as the one to follow (agreed with the patient in the room, outside
        // the system). From here the stages can be started and billed
        public async Task<TreatmentPlanProgressResponse> ApproveAsync(
            long treatmentPlanId,
            string userId,
            bool canViewAll,
            CancellationToken cancellationToken = default)
        {
            return await ApproveAsync(treatmentPlanId, null, userId, canViewAll, cancellationToken);
        }

        // The doctor ticks the services the patient agreed to; the sessions not ticked are cancelled and leave the bill
        public async Task<TreatmentPlanProgressResponse> ApproveAsync(
            long treatmentPlanId,
            ApproveTreatmentPlanRequest? request,
            string userId,
            bool canViewAll,
            CancellationToken cancellationToken = default)
        {
            var plan = await LoadForStatusChangeAsync(treatmentPlanId, userId, canViewAll, cancellationToken);
            return await ApproveLoadedAsync(plan, request?.AcceptedStageIds, cancellationToken);
        }

        private async Task<TreatmentPlanProgressResponse> ApproveLoadedAsync(
            TreatmentPlan plan,
            IReadOnlyCollection<long>? acceptedStageIds,
            CancellationToken cancellationToken)
        {
            ConditionGuard.Ensure(plan.Status == TreatmentPlanConstants.Proposed, ErrorConstants.TreatmentPlanMessage.OnlyProposedCanBeApproved);

            var now = ClinicClock.UtcNow;
            if (acceptedStageIds != null && acceptedStageIds.Count > 0)
            {
                var open = plan.Stages.Where(s => s.StageStatus == TreatmentPlanConstants.StageStatus.Scheduled).ToList();
                ConditionGuard.Ensure(
                    acceptedStageIds.All(id => open.Any(s => s.Id == id)),
                    ErrorConstants.TreatmentPlanMessage.AcceptedStageNotInPlan);
                foreach (var stage in open.Where(s => !acceptedStageIds.Contains(s.Id)))
                {
                    stage.StageStatus = TreatmentPlanConstants.StageStatus.Cancelled;
                    stage.Notes = TreatmentPlanConstants.DeclinedByPatientNote;
                    stage.UpdatedAt = now;
                }
                plan.EstimatedTotalCost = plan.Stages
                    .Where(s => s.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled)
                    .Sum(s => s.EstimatedCost);
            }
            else
            {
                ConditionGuard.Ensure(acceptedStageIds == null, ErrorConstants.TreatmentPlanMessage.NoStageAccepted);
            }

            plan.Status = TreatmentPlanConstants.Approved;
            plan.ApprovedAt = now;
            plan.UpdatedAt = now;

            await _treatmentPlanRepository.SaveChangesAsync(cancellationToken);
            await NotifyAsync(n => n.NotifyStaffAsync(plan.CreatedByDoctorId,
                new NotificationContent(NotificationConstants.Text.TreatmentPlanApprovedTitle,
                    string.Format(NotificationConstants.Text.TreatmentPlanApprovedMessage, plan.PlanName ?? string.Empty),
                    NotificationConstants.Reference.TreatmentPlan, plan.Id.ToString()), cancellationToken));
            // The patient finds the saved plan in "Kế hoạch điều trị" (drafts saved while planning are not shown to them)
            var sessions = plan.Stages.Count(s => s.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled);
            await NotifyAsync(n => n.NotifyPatientAsync(plan.PatientId,
                new NotificationContent(NotificationConstants.Text.TreatmentPlanCreatedForPatientTitle,
                    string.Format(NotificationConstants.Text.TreatmentPlanCreatedForPatientMessage, plan.PlanName ?? string.Empty, sessions),
                    NotificationConstants.Reference.TreatmentPlan, plan.Id.ToString()), cancellationToken));
            return ToProgressResponse(plan);
        }

        // Proposed / Approved / InProgress -> Cancelled: stages not done yet are cancelled, completed ones stay as history
        public async Task<TreatmentPlanProgressResponse> CancelAsync(
            long treatmentPlanId,
            CancelTreatmentPlanRequest request,
            string userId,
            bool canViewAll,
            CancellationToken cancellationToken = default)
        {
            var plan = await LoadForStatusChangeAsync(treatmentPlanId, userId, canViewAll, cancellationToken);
            var cancellable = plan.Status == TreatmentPlanConstants.Proposed
                || plan.Status == TreatmentPlanConstants.Approved
                || plan.Status == TreatmentPlanConstants.InProgress;
            ConditionGuard.Ensure(cancellable, ErrorConstants.TreatmentPlanMessage.PlanNotCancellable);

            var reason = Clean(request.Reason);
            ConditionGuard.Ensure(reason != null, ErrorConstants.TreatmentPlanMessage.CancelReasonRequired);

            // Stopping in the middle of a stage would leave the treatment record half written
            var stageInProgress = plan.Stages.Any(s => s.StageStatus == TreatmentPlanConstants.StageStatus.InProgress);
            ConditionGuard.ThrowIf(stageInProgress, ErrorConstants.TreatmentPlanMessage.StageStillInProgress);

            var now = ClinicClock.UtcNow;
            var cancelledStages = plan.Stages.Where(s => s.StageStatus == TreatmentPlanConstants.StageStatus.Scheduled).ToList();
            foreach (var stage in cancelledStages)
            {
                stage.StageStatus = TreatmentPlanConstants.StageStatus.Cancelled;
                stage.UpdatedAt = now;
            }

            // The visits booked for those sessions go too, so the patient can book a new visit at once
            if (cancelledStages.Count > 0)
            {
                var appointments = await _treatmentPlanRepository.GetOpenSessionAppointmentsAsync(cancelledStages.Select(s => s.Id).ToList(), cancellationToken);
                foreach (var appointment in appointments)
                {
                    appointment.Status = AppointmentConstants.CancelledStatus;
                    appointment.CancellationReason = TreatmentPlanConstants.SessionAppointmentCancelReason;
                    appointment.CancelledAt = now;
                    appointment.CancelledByUserId = userId;
                    appointment.UpdatedAt = now;
                }
            }

            plan.Status = TreatmentPlanConstants.Cancelled;
            plan.CancellationReason = reason;
            plan.CancelledAt = now;
            plan.CancelledByUserId = userId;
            plan.UpdatedAt = now;

            await _treatmentPlanRepository.SaveChangesAsync(cancellationToken);
            return ToProgressResponse(plan);
        }

        // Draft / Proposed -> Rejected: the patient did not agree in the visit. The plan stays on the examination with the
        // reason, the visit can end and the patient pays only for the examination.
        public async Task<TreatmentPlanProgressResponse> RejectAsync(
            long treatmentPlanId,
            CancelTreatmentPlanRequest request,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var plan = await LoadForStatusChangeAsync(treatmentPlanId, userId, canViewAll: false, cancellationToken);
            ConditionGuard.Ensure(TreatmentPlanConstants.UndecidedStatuses.Contains(plan.Status), ErrorConstants.TreatmentPlanMessage.PlanNotRejectable);

            var reason = Clean(request.Reason);
            ConditionGuard.Ensure(reason != null, ErrorConstants.TreatmentPlanMessage.RejectReasonRequired);

            // The decision is recorded in the visit where the plan was made
            var examination = await _treatmentPlanRepository.GetExaminationAsync(plan.ExaminationId, cancellationToken);
            ConditionGuard.Ensure(examination?.ExaminationStatus == ExaminationConstants.InProgress, ErrorConstants.ExaminationMessage.AlreadyLocked);

            var now = ClinicClock.UtcNow;
            plan.Status = TreatmentPlanConstants.Rejected;
            plan.CancellationReason = reason;
            plan.CancelledAt = now;
            plan.CancelledByUserId = userId;
            plan.UpdatedAt = now;

            await _treatmentPlanRepository.SaveChangesAsync(cancellationToken);
            return ToProgressResponse(plan);
        }

        // One session the patient will not do: it is cancelled with its open visit; sessions done keep their invoices.
        // When no session is left to do, the doctor says whether the plan reached its goal (Completed) or stops (Cancelled).
        public async Task<TreatmentPlanProgressResponse> CancelSessionAsync(
            long stageId,
            string reason,
            string? planOutcome,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var found = await _treatmentPlanRepository.GetByStageIdWithStagesAsync(stageId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(found != null, ErrorConstants.TreatmentPlanMessage.StageNotFound);
            var plan = await LoadForStatusChangeAsync(found!.Id, userId, canViewAll: false, cancellationToken);
            ConditionGuard.Ensure(plan.Status == TreatmentPlanConstants.Approved || plan.Status == TreatmentPlanConstants.InProgress,
                ErrorConstants.TreatmentPlanMessage.PlanNotCancellable);
            var stage = plan.Stages.FirstOrDefault(s => s.Id == stageId);
            ConditionGuard.Ensure<NotFoundException>(stage != null, ErrorConstants.TreatmentPlanMessage.StageNotFound);
            ConditionGuard.Ensure(stage!.StageStatus == TreatmentPlanConstants.StageStatus.Scheduled, ErrorConstants.TreatmentPlanMessage.StageNotCancellable);

            var cleanReason = Clean(reason);
            ConditionGuard.Ensure(cleanReason != null, ErrorConstants.TreatmentPlanMessage.CancelReasonRequired);
            var lastSession = !plan.Stages.Any(s => s.Id != stageId
                && s.StageStatus != TreatmentPlanConstants.StageStatus.Completed
                && s.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled);
            ConditionGuard.Ensure(!lastSession || planOutcome == TreatmentPlanConstants.Completed || planOutcome == TreatmentPlanConstants.Cancelled,
                ErrorConstants.TreatmentPlanMessage.PlanOutcomeRequired);

            var now = ClinicClock.UtcNow;
            stage.StageStatus = TreatmentPlanConstants.StageStatus.Cancelled;
            stage.UpdatedAt = now;

            foreach (var appointment in await _treatmentPlanRepository.GetOpenSessionAppointmentsAsync(new[] { stageId }, cancellationToken))
            {
                appointment.Status = AppointmentConstants.CancelledStatus;
                appointment.CancellationReason = cleanReason;
                appointment.CancelledAt = now;
                appointment.CancelledByUserId = userId;
                appointment.UpdatedAt = now;
            }

            if (lastSession)
            {
                plan.Status = planOutcome!;
                plan.UpdatedAt = now;
                if (planOutcome == TreatmentPlanConstants.Cancelled)
                {
                    plan.CancellationReason = cleanReason;
                    plan.CancelledAt = now;
                    plan.CancelledByUserId = userId;
                }
            }

            await _treatmentPlanRepository.SaveChangesAsync(cancellationToken);
            return ToProgressResponse(plan);
        }

        private async Task<TreatmentPlan> LoadForStatusChangeAsync(
            long treatmentPlanId,
            string userId,
            bool canViewAll,
            CancellationToken cancellationToken)
        {
            var plan = await _treatmentPlanRepository.GetTrackedByIdWithStagesAsync(treatmentPlanId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(plan != null, ErrorConstants.TreatmentPlanMessage.PlanNotFound);
            if (!canViewAll)
            {
                await EnsureAccessAsync(userId, plan!);
            }

            return plan!;
        }

        public async Task<TreatmentPlanProgressResponse> GetDetailAsync(
            long treatmentPlanId,
            string userId,
            bool canViewAll,
            CancellationToken cancellationToken = default)
        {
            var plan = await _treatmentPlanRepository.GetByIdWithStagesAsync(treatmentPlanId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(plan != null, ErrorConstants.TreatmentPlanMessage.PlanNotFound);
            if (!canViewAll)
            {
                await EnsureAccessAsync(userId, plan!);
            }

            return await WithInvoicedAsync(ToProgressResponse(plan!), cancellationToken);
        }

        // Marks the sessions already on an invoice, which the doctor cannot change any more
        private async Task<TreatmentPlanProgressResponse> WithInvoicedAsync(TreatmentPlanProgressResponse response, CancellationToken cancellationToken)
        {
            var invoiced = await _treatmentPlanRepository.GetInvoicedStageIdsAsync(response.TreatmentPlanId, cancellationToken) ?? new List<long>();
            response.Stages.ForEach(stage => stage.Invoiced = invoiced.Contains(stage.Id));
            var payments = await _treatmentPlanRepository.GetStagePaymentsAsync(response.TreatmentPlanId, cancellationToken)
                ?? new List<TreatmentPlanStagePaymentResponse>();
            foreach (var payment in payments)
            {
                var stage = response.Stages.FirstOrDefault(s => s.Id == payment.StageId);
                if (stage == null) continue;
                stage.PaymentStatus = payment.Due > 0 ? "Owing" : "Paid";
                stage.AmountDue = payment.Due;
                stage.AmountPaid = payment.Paid;
            }
            response.StartedInOtherVersions = await _treatmentPlanRepository.GetStartedInOtherVersionsAsync(response.ExaminationId,
                response.PatientId, response.TreatmentPlanId, cancellationToken) ?? new List<TreatmentPlanStartedServiceResponse>();
            return response;
        }

        public async Task<List<TreatmentPlanSummaryResponse>> GetByPatientAsync(
            int patientId,
            bool includeClosed,
            string userId,
            bool canViewAll,
            CancellationToken cancellationToken = default)
        {
            var patientExists = await _treatmentPlanRepository.PatientExistsAsync(patientId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(patientExists, ErrorConstants.MedicalRecordMessage.PatientNotFound);

            if (!canViewAll)
            {
                var doctor = await _staffRepository.GetByUserIdAsync(userId);
                ConditionGuard.Ensure<NotFoundException>(doctor != null, ErrorConstants.DoctorScheduleMessage.DoctorNotFound);
                var hasAccess = await _medicalRecordRepository.HasDoctorAccessAsync(doctor!.Id, patientId);
                ConditionGuard.Ensure<ForbiddenException>(hasAccess, ErrorConstants.TreatmentPlanMessage.NoAccess);
            }

            var plans = await _treatmentPlanRepository.GetByPatientAsync(patientId, includeClosed, cancellationToken);
            foreach (var plan in plans)
            {
                plan.ProgressPercent = ProgressPercent(plan.CompletedStages, plan.TotalStages - plan.CancelledStages);
            }

            return plans;
        }

        public async Task<PagedResult<TreatmentPlanSummaryResponse>> GetAllPlansAsync(
            TreatmentPlanQueryParameters query,
            string userId,
            bool canViewAll,
            CancellationToken cancellationToken = default)
        {
            if (!canViewAll)
            {
                var doctor = await _staffRepository.GetByUserIdAsync(userId);
                if (doctor != null)
                {
                    query.DoctorId = doctor.Id;
                }
            }

            return await _treatmentPlanRepository.GetAllAsync(query, cancellationToken);
        }

        public async Task<TreatmentPlanProgressResponse> GetProgressAsync(
            long treatmentPlanId,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var plan = await _treatmentPlanRepository.GetByIdWithStagesAsync(treatmentPlanId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(plan != null, ErrorConstants.TreatmentPlanMessage.PlanNotFound);
            await EnsureAccessAsync(userId, plan!);

            return ToProgressResponse(plan!);
        }

        public async Task<TreatmentPlanProgressResponse> StartStageAsync(
            long treatmentPlanId,
            long stageId,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var plan = await _treatmentPlanRepository.GetTrackedByIdWithStagesAsync(treatmentPlanId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(plan != null, ErrorConstants.TreatmentPlanMessage.PlanNotFound);
            await EnsureAccessAsync(userId, plan!);

            var stage = plan!.Stages.FirstOrDefault(s => s.Id == stageId);
            ConditionGuard.Ensure<NotFoundException>(stage != null, ErrorConstants.TreatmentPlanMessage.StageNotFound);

            var planCanStart = plan.Status == TreatmentPlanConstants.Approved
                || plan.Status == TreatmentPlanConstants.InProgress;
            ConditionGuard.Ensure(planCanStart, ErrorConstants.TreatmentPlanMessage.PlanNotApproved);

            ConditionGuard.Ensure(
                stage!.StageStatus == TreatmentPlanConstants.StageStatus.Scheduled,
                ErrorConstants.TreatmentPlanMessage.StageNotScheduled);

            // Sessions of one service go in order; other services of the plan can be done the same day
            ConditionGuard.ThrowIf(NextOpenOfLine(plan, stage)?.Id != stage.Id, ErrorConstants.TreatmentPlanMessage.EarlierStageNotCompleted);

            var now = ClinicClock.UtcNow;
            stage.StageStatus = TreatmentPlanConstants.StageStatus.InProgress;
            stage.UpdatedAt = now;

            if (plan.Status == TreatmentPlanConstants.Approved)
            {
                plan.Status = TreatmentPlanConstants.InProgress;
                plan.UpdatedAt = now;
            }

            await _treatmentPlanRepository.SaveChangesAsync(cancellationToken);
            return ToProgressResponse(plan);
        }

        // The patient chose to have the next session done now, in the examination going on. The doctor goes on; the
        // session is paid at the desk at the end of the visit, once it is done.
        public async Task<DoSessionTodayResponse> DoSessionTodayAsync(
            long treatmentPlanId,
            long stageId,
            DoSessionTodayRequest request,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var plan = await _treatmentPlanRepository.GetTrackedByIdWithStagesAsync(treatmentPlanId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(plan != null, ErrorConstants.TreatmentPlanMessage.PlanNotFound);
            var doctor = await EnsureAccessAsync(userId, plan!);

            var stage = plan!.Stages.FirstOrDefault(s => s.Id == stageId);
            ConditionGuard.Ensure<NotFoundException>(stage != null, ErrorConstants.TreatmentPlanMessage.StageNotFound);
            ConditionGuard.Ensure(
                plan.Status == TreatmentPlanConstants.Approved || plan.Status == TreatmentPlanConstants.InProgress,
                ErrorConstants.TreatmentPlanMessage.PlanNotApproved);
            ConditionGuard.Ensure(
                stage!.StageStatus == TreatmentPlanConstants.StageStatus.Scheduled,
                ErrorConstants.TreatmentPlanMessage.StageNotScheduled);
            // The next session of its own service: what the plan set for several services can be done in one visit
            ConditionGuard.Ensure(NextOpenOfLine(plan, stage)?.Id == stage.Id, ErrorConstants.TreatmentPlanMessage.SessionNotNext);

            var examination = await _treatmentPlanRepository.GetExaminationWithVisitAsync(request.ExaminationId, cancellationToken);
            ConditionGuard.Ensure(
                examination != null
                    && examination.DoctorId == doctor.Id
                    && examination.PatientId == plan.PatientId
                    && examination.ExaminationStatus == ExaminationConstants.InProgress
                    && examination.Appointment != null,
                ErrorConstants.TreatmentPlanMessage.SessionTodayNeedsExamination);

            // The visit the session is done in: the cashier does not collect its service again with the visit
            var now = ClinicClock.UtcNow;
            stage.AppointmentId = examination!.AppointmentId;
            stage.UpdatedAt = now;

            await _treatmentPlanRepository.SaveChangesAsync(cancellationToken);
            return new DoSessionTodayResponse { Plan = ToProgressResponse(plan) };
        }

        public async Task<TreatmentPlanProgressResponse> UpdateStageAsync(
            long treatmentPlanId,
            long stageId,
            UpdateTreatmentStageRequest request,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var plan = await _treatmentPlanRepository.GetTrackedByIdWithStagesAsync(treatmentPlanId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(plan != null, ErrorConstants.TreatmentPlanMessage.PlanNotFound);
            await EnsureAccessAsync(userId, plan!);

            var stage = plan!.Stages.FirstOrDefault(s => s.Id == stageId);
            ConditionGuard.Ensure<NotFoundException>(stage != null, ErrorConstants.TreatmentPlanMessage.StageNotFound);

            ConditionGuard.Ensure(
                stage!.StageStatus == TreatmentPlanConstants.StageStatus.InProgress,
                ErrorConstants.TreatmentPlanMessage.StageNotInProgress);

            // A field left out of the request keeps its value; an empty note clears it
            var notes = request.Notes == null ? stage.Notes : (string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim());
            var result = ResultOf(request.Result, stage.Result);
            var procedures = await ProceduresOfAsync(request.Procedures, stage, cancellationToken);
            // With procedures the session costs its share plus its extras (ReplaceProcedures); a cost typed by hand is for a session without any
            var actualCost = request.ActualCost ?? stage.ActualCost;
            var priced = (procedures ?? stage.Procedures.ToList()).Count > 0;

            if (request.ActualCost.HasValue)
            {
                ConditionGuard.Ensure(
                    request.ActualCost.Value >= 0 && request.ActualCost.Value <= TreatmentPlanConstants.MaxActualCost,
                    ErrorConstants.TreatmentPlanMessage.InvalidActualCost);
            }

            if (actualCost.HasValue && !priced)
            {
                var costDiffers = actualCost.Value != stage.EstimatedCost;
                ConditionGuard.ThrowIf(
                    costDiffers && notes == null,
                    ErrorConstants.TreatmentPlanMessage.NotesRequiredWhenCostDiffers);
            }

            var now = ClinicClock.UtcNow;

            if (request.NextStageScheduledDate.HasValue)
            {
                ApplyNextStageDate(plan, stage, request.NextStageScheduledDate.Value, now);
            }

            stage.Notes = notes;
            stage.Result = result;
            stage.ActualCost = actualCost;
            stage.UpdatedAt = now;
            ReplaceProcedures(stage, procedures);

            await _treatmentPlanRepository.SaveChangesAsync(cancellationToken);
            return ToProgressResponse(plan);
        }

        // null = keep what the stage has; empty = clear
        private static string? ResultOf(string? requested, string? current)
        {
            if (requested == null) return current;
            var result = string.IsNullOrWhiteSpace(requested) ? null : requested.Trim();
            ConditionGuard.Ensure(result == null || result.Length <= TreatmentPlanConstants.StageResultMaxLength, ErrorConstants.TreatmentPlanMessage.StageResultTooLong);
            return result;
        }

        // The procedures sent, checked; null when none were sent (the stage keeps its own). One whose name (or id) is an
        // active entry of the clinic's list takes the list's name. A procedure of the plan is only recorded (price 0: the
        // session's share covers it). An extra (phát sinh) of the list costs the list's price unless the doctor typed another
        // one with the reason; one the list lacks is priced by the doctor (0 if free). An entry turned off since stays on the
        // session that has it, at the price sent (or the one it had).
        // A procedure picked by its service and type: the type's price (the service's when it has no type), its name unless
        // the doctor wrote another. A service or type turned off since stays on the session that already has it, at the
        // price sent (or the one it had). An extra at another price than the list's needs the reason.
        private static TreatmentStageProcedure ServiceProcedure(
            TreatmentProcedureRequest request,
            IReadOnlyDictionary<int, Service> services,
            List<TreatmentStageProcedure> before,
            int index,
            string name,
            string? description,
            decimal? sentPrice,
            string? priceNote)
        {
            var serviceId = request.ServiceId!.Value;
            services.TryGetValue(serviceId, out var service);
            var serviceHad = before.Any(p => p.ServiceId == serviceId);
            var serviceInUse = service != null && service.IsActive && !service.IsArchived
                && service.RequiredRoomType != RoomTypeConstants.XRay;
            ConditionGuard.Ensure(service != null && (serviceInUse || serviceHad), ErrorConstants.TreatmentPlanMessage.ProcedureServiceUnknown);

            ServiceVariant? variant = null;
            if (request.ServiceVariantId.HasValue)
            {
                var variantId = request.ServiceVariantId.Value;
                variant = service!.Variants.FirstOrDefault(v => v.Id == variantId);
                ConditionGuard.Ensure(variant != null && (variant.IsActive || before.Any(p => p.ServiceVariantId == variantId)),
                    ErrorConstants.TreatmentPlanMessage.ProcedureServiceUnknown);
            }
            else
            {
                // A service with types in use is priced by the type picked
                ConditionGuard.Ensure(!service!.Variants.Any(v => v.IsActive) || serviceHad,
                    ErrorConstants.TreatmentPlanMessage.ProcedureServiceUnknown);
            }

            if (name.Length == 0) name = variant?.VariantName ?? service!.ServiceName;
            ConditionGuard.Ensure(name.Length <= TreatmentPlanConstants.ProcedureNameMaxLength, ErrorConstants.TreatmentPlanMessage.InvalidProcedure);

            decimal price = 0m;
            string? note = null;
            if (request.IsExtra)
            {
                var listed = variant != null ? variant.IsActive && serviceInUse : serviceInUse;
                var listPrice = variant?.ReferencePrice ?? service!.ReferencePrice;
                if (listed)
                {
                    price = sentPrice ?? listPrice;
                    if (price != listPrice)
                    {
                        ConditionGuard.Ensure(priceNote != null && priceNote.Length <= TreatmentPlanConstants.ProcedureDescriptionMaxLength,
                            ErrorConstants.TreatmentPlanMessage.ProcedurePriceNoteRequired);
                        note = priceNote;
                    }
                }
                else
                {
                    var had = before.FirstOrDefault(p => p.ServiceId == serviceId && p.ServiceVariantId == variant?.Id)?.UnitPrice;
                    var typed = sentPrice ?? had;
                    ConditionGuard.Ensure(typed.HasValue, ErrorConstants.TreatmentPlanMessage.ProcedurePriceRequired);
                    price = typed!.Value;
                }
            }

            return new TreatmentStageProcedure
            {
                SortOrder = index + 1,
                ServiceId = serviceId,
                ServiceVariantId = variant?.Id,
                Name = name,
                Unit = string.Empty,
                Quantity = request.Quantity,
                Description = description,
                UnitPrice = price,
                IsExtra = request.IsExtra,
                PriceNote = note
            };
        }

        private async Task<List<TreatmentStageProcedure>?> ProceduresOfAsync(
            List<TreatmentProcedureRequest>? requests,
            TreatmentPlanStage stage,
            CancellationToken cancellationToken)
        {
            if (requests == null) return null;
            var catalog = _catalog == null || requests.Count == 0
                ? new List<ProcedureCatalogItem>()
                : await _catalog.GetProceduresAsync(includeInactive: true, cancellationToken);
            var before = stage.Procedures.ToList();
            var serviceIds = requests.Where(r => r.ServiceId.HasValue).Select(r => r.ServiceId!.Value).Distinct().ToList();
            var services = serviceIds.Count == 0
                ? new Dictionary<int, Service>()
                : (await _serviceRepository.GetByIdsAsync(serviceIds, cancellationToken)).ToDictionary(x => x.Id);

            return requests.Select((request, index) =>
            {
                ConditionGuard.Ensure(request.Quantity >= 1 && request.Quantity <= TreatmentPlanConstants.ProcedureMaxQuantity,
                    ErrorConstants.TreatmentPlanMessage.InvalidProcedure);
                var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
                var sentPrice = request.IsExtra ? request.UnitPrice : null;
                ConditionGuard.Ensure(
                    (description?.Length ?? 0) <= TreatmentPlanConstants.ProcedureDescriptionMaxLength
                    && (!sentPrice.HasValue
                        || (sentPrice.Value >= 0 && sentPrice.Value <= TreatmentPlanConstants.ProcedureMaxUnitPrice
                            && sentPrice.Value == decimal.Truncate(sentPrice.Value))),
                    ErrorConstants.TreatmentPlanMessage.InvalidProcedure);
                var priceNote = string.IsNullOrWhiteSpace(request.PriceNote) ? null : request.PriceNote.Trim();

                var name = request.Name?.Trim() ?? string.Empty;
                if (request.ServiceId.HasValue)
                    return ServiceProcedure(request, services, before, index, name, description, sentPrice, priceNote);

                ProcedureCatalogItem? item;
                if (request.ProcedureId.HasValue && _catalog != null)
                {
                    var id = request.ProcedureId.Value;
                    item = catalog.FirstOrDefault(x => x.Id == id);
                    // One turned off since stays on the session that already has it
                    ConditionGuard.Ensure(item != null && (item.IsActive || before.Any(p => p.ProcedureCatalogItemId == id)),
                        ErrorConstants.CatalogMessage.ProcedureUnknown);
                }
                else
                {
                    item = catalog.FirstOrDefault(x => x.IsActive && SameProcedureName(x.Name, name));
                }

                var unit = item?.Unit ?? request.Unit?.Trim() ?? string.Empty;
                if (item == null)
                {
                    var valid = name.Length > 0 && name.Length <= TreatmentPlanConstants.ProcedureNameMaxLength
                        && (unit.Length == 0 || TreatmentPlanConstants.ProcedureUnits.Contains(unit));
                    ConditionGuard.Ensure(valid, ErrorConstants.TreatmentPlanMessage.InvalidProcedure);
                }

                decimal price = 0m;
                string? note = null;
                if (request.IsExtra)
                {
                    if (item != null && item.IsActive)
                    {
                        price = sentPrice ?? item.Price;
                        if (price != item.Price)
                        {
                            ConditionGuard.Ensure(priceNote != null && priceNote.Length <= TreatmentPlanConstants.ProcedureDescriptionMaxLength,
                                ErrorConstants.TreatmentPlanMessage.ProcedurePriceNoteRequired);
                            note = priceNote;
                        }
                    }
                    else
                    {
                        var had = item == null ? null : before.FirstOrDefault(p => p.ProcedureCatalogItemId == item.Id)?.UnitPrice;
                        var typed = sentPrice ?? had;
                        ConditionGuard.Ensure(typed.HasValue, ErrorConstants.TreatmentPlanMessage.ProcedurePriceRequired);
                        price = typed!.Value;
                    }
                }

                return new TreatmentStageProcedure
                {
                    SortOrder = index + 1,
                    ProcedureCatalogItemId = item?.Id,
                    Name = item?.Name ?? name,
                    Unit = unit,
                    Quantity = request.Quantity,
                    Description = description,
                    UnitPrice = price,
                    IsExtra = request.IsExtra,
                    PriceNote = note
                };
            }).ToList();
        }

        // A typed name is the list's entry when equal ignoring case and surrounding spaces; accents must match
        private static bool SameProcedureName(string listed, string typed) =>
            typed.Length > 0 && string.Equals(listed.Trim().Normalize(), typed.Normalize(), StringComparison.OrdinalIgnoreCase);

        // The session's procedures are replaced as a whole (the old rows are deleted with the stage's collection). A session
        // with procedures costs its share of the plan plus its extras (phát sinh); the plan's procedures are in the share
        private static void ReplaceProcedures(TreatmentPlanStage stage, List<TreatmentStageProcedure>? procedures)
        {
            if (procedures != null)
            {
                stage.Procedures.Clear();
                foreach (var procedure in procedures) stage.Procedures.Add(procedure);
            }
            if (stage.Procedures.Count > 0) stage.ActualCost = stage.EstimatedCost + ProcedureCost(stage.Procedures);
        }

        // A service line of the plan: the sessions in a row with the same service and type (as the plan page groups them).
        // Its first session not done or cancelled is the one that may be done next.
        internal static TreatmentPlanStage? NextOpenOfLine(TreatmentPlan plan, TreatmentPlanStage stage)
        {
            var ordered = plan.Stages.OrderBy(s => s.StageNumber).ToList();
            var index = ordered.FindIndex(s => s.Id == stage.Id);
            if (index < 0)
            {
                return null;
            }
            static bool SameLine(TreatmentPlanStage a, TreatmentPlanStage b) =>
                a.ServiceId == b.ServiceId && a.ServiceVariantId == b.ServiceVariantId;
            var start = index;
            while (start > 0 && SameLine(ordered[start - 1], stage))
            {
                start--;
            }
            return ordered.Skip(start)
                .TakeWhile(s => SameLine(s, stage))
                .FirstOrDefault(s => s.StageStatus != TreatmentPlanConstants.StageStatus.Completed
                    && s.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled);
        }

        // What the extras (phát sinh) add to the session; the plan's procedures cost nothing on top
        private static decimal ProcedureCost(IEnumerable<TreatmentStageProcedure> procedures) =>
            procedures.Where(p => p.IsExtra).Sum(p => p.UnitPrice * p.Quantity);

        private static void ApplyNextStageDate(
            TreatmentPlan plan,
            TreatmentPlanStage currentStage,
            DateOnly nextDate,
            DateTimeOffset now)
        {
            var today = DateOnly.FromDateTime(ClinicClock.Now);
            var dateIsValid = nextDate >= today
                && (!currentStage.ScheduledDate.HasValue || nextDate >= currentStage.ScheduledDate.Value);
            ConditionGuard.Ensure(dateIsValid, ErrorConstants.TreatmentPlanMessage.ScheduledDateInvalid);

            var nextStage = plan.Stages
                .Where(s => s.StageNumber > currentStage.StageNumber
                    && s.StageStatus == TreatmentPlanConstants.StageStatus.Scheduled)
                .OrderBy(s => s.StageNumber)
                .FirstOrDefault();
            ConditionGuard.Ensure<NotFoundException>(nextStage != null, ErrorConstants.TreatmentPlanMessage.NextStageNotFound);

            nextStage!.ScheduledDate = nextDate;
            nextStage.UpdatedAt = now;
        }

        public async Task<TreatmentPlanProgressResponse> CompleteStageAsync(
            long treatmentPlanId,
            long stageId,
            CompleteTreatmentStageRequest? request,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var plan = await _treatmentPlanRepository.GetTrackedByIdWithStagesAsync(treatmentPlanId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(plan != null, ErrorConstants.TreatmentPlanMessage.PlanNotFound);
            var doctor = await EnsureAccessAsync(userId, plan!);

            var stage = plan!.Stages.FirstOrDefault(s => s.Id == stageId);
            ConditionGuard.Ensure<NotFoundException>(stage != null, ErrorConstants.TreatmentPlanMessage.StageNotFound);

            ConditionGuard.Ensure(
                plan.Status == TreatmentPlanConstants.InProgress,
                ErrorConstants.TreatmentPlanMessage.PlanNotInProgress);
            ConditionGuard.Ensure(
                stage!.StageStatus == TreatmentPlanConstants.StageStatus.InProgress,
                ErrorConstants.TreatmentPlanMessage.StageNotInProgress);

            var notes = stage.Notes;
            if (request?.Notes != null)
            {
                notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
            }

            var actualCost = stage.ActualCost;
            if (request?.ActualCost != null)
            {
                ConditionGuard.Ensure(
                    request.ActualCost.Value >= 0 && request.ActualCost.Value <= TreatmentPlanConstants.MaxActualCost,
                    ErrorConstants.TreatmentPlanMessage.InvalidActualCost);
                actualCost = request.ActualCost;
            }
            var result = ResultOf(request?.Result, stage.Result);
            var procedures = await ProceduresOfAsync(request?.Procedures, stage, cancellationToken);

            var priced = (procedures ?? stage.Procedures.ToList()).Count > 0;
            var costDiffers = !priced && actualCost.HasValue && actualCost.Value != stage.EstimatedCost;
            ConditionGuard.ThrowIf(
                costDiffers && string.IsNullOrWhiteSpace(notes),
                ErrorConstants.TreatmentPlanMessage.NotesRequiredWhenCostDiffers);

            var now = ClinicClock.UtcNow;
            stage.Notes = notes;
            stage.Result = result;
            stage.ActualCost = actualCost;
            ReplaceProcedures(stage, procedures);
            stage.StageStatus = TreatmentPlanConstants.StageStatus.Completed;
            stage.ActualDate = DateOnly.FromDateTime(ClinicClock.Now);
            stage.CompletedAt = now;
            stage.PerformedByDoctorId = doctor.Id;
            stage.UpdatedAt = now;

            var hasOpenStage = plan.Stages.Any(s =>
                s.StageStatus != TreatmentPlanConstants.StageStatus.Completed
                && s.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled);
            if (!hasOpenStage)
            {
                plan.Status = TreatmentPlanConstants.Completed;
                plan.UpdatedAt = now;
            }

            await _treatmentPlanRepository.SaveChangesAsync(cancellationToken);
            await SessionChangedAsync(plan, stage, doctor.Id, cancellationToken);
            return ToProgressResponse(plan);
        }

        public async Task<TreatmentPlanProgressResponse> PerformSessionAsync(
            long stageId,
            PerformSessionRequest request,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var plan = await _treatmentPlanRepository.GetByStageIdWithStagesAsync(stageId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(plan != null, ErrorConstants.TreatmentPlanMessage.PlanNotFound);
            var doctor = await EnsureAccessAsync(userId, plan!);

            var stage = plan!.Stages.FirstOrDefault(s => s.Id == stageId);
            ConditionGuard.Ensure<NotFoundException>(stage != null, ErrorConstants.TreatmentPlanMessage.StageNotFound);

            var canPerformPlan = plan.Status == TreatmentPlanConstants.Approved
                || plan.Status == TreatmentPlanConstants.InProgress;
            ConditionGuard.Ensure(canPerformPlan, ErrorConstants.TreatmentPlanMessage.PlanNotApproved);

            ConditionGuard.Ensure(
                stage!.StageStatus != TreatmentPlanConstants.StageStatus.Completed,
                ErrorConstants.TreatmentPlanMessage.StageAlreadyCompleted);

            var notes = Clean(request.Notes) ?? stage.Notes;
            var actualCost = request.ActualCost ?? stage.ActualCost ?? stage.EstimatedCost;

            if (request.ActualCost.HasValue)
            {
                ConditionGuard.Ensure(
                    request.ActualCost.Value >= 0 && request.ActualCost.Value <= TreatmentPlanConstants.MaxActualCost,
                    ErrorConstants.TreatmentPlanMessage.InvalidActualCost);
            }

            var costDiffers = actualCost != stage.EstimatedCost;
            ConditionGuard.ThrowIf(
                costDiffers && string.IsNullOrWhiteSpace(notes),
                ErrorConstants.TreatmentPlanMessage.NotesRequiredWhenCostDiffers);

            var now = ClinicClock.UtcNow;
            stage.Notes = notes;
            stage.ActualCost = actualCost;
            stage.StageStatus = TreatmentPlanConstants.StageStatus.Completed;
            stage.ActualDate = DateOnly.FromDateTime(ClinicClock.Now);
            stage.CompletedAt = now;
            stage.PerformedByDoctorId = doctor.Id;
            stage.UpdatedAt = now;

            var hasOpenStage = plan.Stages.Any(s =>
                s.StageStatus != TreatmentPlanConstants.StageStatus.Completed
                && s.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled);

            if (!hasOpenStage)
            {
                plan.Status = TreatmentPlanConstants.Completed;
            }
            else if (plan.Status == TreatmentPlanConstants.Approved)
            {
                plan.Status = TreatmentPlanConstants.InProgress;
            }
            plan.UpdatedAt = now;

            await _treatmentPlanRepository.SaveChangesAsync(cancellationToken);
            await SessionChangedAsync(plan, stage, doctor.Id, cancellationToken);
            return ToProgressResponse(plan);
        }

        private sealed record ValidStage(CreateTreatmentPlanStageRequest Request, Service Service, ServiceVariant? Variant, int Quantity, decimal Cost);

        // A service line of an agreed plan, in the version being replaced: what its sessions still to do cost, and its quantity
        private sealed record PreviousLine(decimal Total, int Quantity);

        // A service of the plan already started (a session done or being done) or invoiced, with money still to collect on
        // sessions not done: the new sessions must keep at least one session of that service (not a started or invoiced
        // one) to collect it. Removing them all would drop the money left of the service.
        // startedElsewhere: the services started in the other versions of the plan (their done sessions stay there).
        private static bool DropsUnpaidRest(IEnumerable<TreatmentPlanStage> oldStages, IEnumerable<CreateTreatmentPlanStageRequest> requested,
            ISet<long> startedIds, IEnumerable<TreatmentPlanStartedServiceResponse> startedElsewhere)
        {
            var asked = requested.ToList();
            var elsewhere = startedElsewhere.Select(s => (s.ServiceId, s.ServiceVariantId)).ToHashSet();
            return oldStages
                .Where(s => s.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled)
                .GroupBy(s => (s.ServiceId, s.ServiceVariantId))
                .Any(line => (line.Any(s => startedIds.Contains(s.Id)) || elsewhere.Contains(line.Key))
                    && line.Where(s => !startedIds.Contains(s.Id)).Sum(s => s.EstimatedCost) > 0
                    && !asked.Any(r => r.ServiceId == line.Key.ServiceId && r.ServiceVariantId == line.Key.ServiceVariantId
                        && !(r is UpdateTreatmentPlanStageRequest { Id: { } id } && startedIds.Contains(id))));
        }

        private static HashSet<long> StartedIds(IEnumerable<TreatmentPlanStage> stages, IEnumerable<long> invoicedIds)
        {
            var invoiced = invoicedIds.ToHashSet();
            return stages
                .Where(s => s.StageStatus == TreatmentPlanConstants.StageStatus.Completed
                    || s.StageStatus == TreatmentPlanConstants.StageStatus.InProgress
                    || invoiced.Contains(s.Id))
                .Select(s => s.Id)
                .ToHashSet();
        }

        // Price of a line in a new version: the money agreed in the old version for the same quantity. Units added are
        // priced at today's price; units taken away take their share of the agreed money off
        private static decimal LinePriceOf(PreviousLine previous, int quantity, decimal unitPrice) =>
            quantity == previous.Quantity
                ? previous.Total
                : quantity > previous.Quantity
                    ? previous.Total + (quantity - previous.Quantity) * unitPrice
                    : decimal.Round(previous.Total * quantity / previous.Quantity, 0);

        // Checks every stage before anything changes: services and types exist and are active, quantities are 1-99,
        // dates are not in the past and do not go back before an earlier stage. The cost of each session comes from the
        // price list (PlanCostCalculator). keptAsIs: the stage a request keeps unchanged (being treated / locked); it is
        // not checked, keeps its cost, and gets no entry (null) in the result, which follows the order of the requests.
        private async Task<List<ValidStage?>> ValidateStagesAsync(
            IReadOnlyList<CreateTreatmentPlanStageRequest>? stageRequests,
            CancellationToken cancellationToken,
            Func<CreateTreatmentPlanStageRequest, TreatmentPlanStage?>? keptAsIs = null,
            IReadOnlyDictionary<(int? ServiceId, int? VariantId), PreviousLine>? previousLines = null,
            Func<CreateTreatmentPlanStageRequest, decimal?>? keptShare = null)
        {
            ConditionGuard.Ensure(stageRequests != null && stageRequests.Count > 0, ErrorConstants.TreatmentPlanMessage.StagesRequired);
            var kept = stageRequests!.Select(s => keptAsIs?.Invoke(s)).ToList();
            var toCheck = stageRequests!.Where((s, i) => kept[i] == null).ToList();
            ConditionGuard.Ensure<NotFoundException>(toCheck.All(s => s.ServiceId.HasValue), ErrorConstants.AppointmentMessage.ServiceNotFound);

            var services = (await _serviceRepository.GetByIdsAsync(toCheck.Select(s => s.ServiceId!.Value), cancellationToken))
                .ToDictionary(s => s.Id);

            // A session given to another doctor: that doctor must be an active doctor of the clinic
            var assignedIds = toCheck.Where(s => s.AssignedDoctorId.HasValue).Select(s => s.AssignedDoctorId!.Value).Distinct().ToList();
            if (assignedIds.Count > 0)
            {
                var doctors = await _treatmentPlanRepository.GetActiveDoctorIdsAsync(assignedIds, cancellationToken);
                ConditionGuard.Ensure(assignedIds.All(doctors.Contains), ErrorConstants.TreatmentPlanMessage.AssignedDoctorInvalid);
            }

            var today = DateOnly.FromDateTime(ClinicClock.Now);
            DateOnly? previousDate = null;
            var checkedStages = new List<(Service Service, ServiceVariant? Variant, int Quantity)?>();
            var slots = new List<PlanCostCalculator.Slot>();
            for (var i = 0; i < stageRequests!.Count; i++)
            {
                if (kept[i] is { } keptStage)
                {
                    checkedStages.Add(null);
                    slots.Add(new PlanCostCalculator.Slot(keptStage.ServiceId, keptStage.ServiceVariantId, 0m, keptStage.Quantity, keptStage.EstimatedCost));
                    continue;
                }

                var stageRequest = stageRequests[i];
                ConditionGuard.Ensure<NotFoundException>(services.TryGetValue(stageRequest.ServiceId!.Value, out var service),
                    ErrorConstants.AppointmentMessage.ServiceNotFound);
                ConditionGuard.Ensure(service!.IsActive, ErrorConstants.AppointmentMessage.ServiceInactive);

                ServiceVariant? variant = null;
                if (stageRequest.ServiceVariantId.HasValue)
                {
                    variant = service.Variants.FirstOrDefault(v => v.Id == stageRequest.ServiceVariantId.Value);
                    ConditionGuard.Ensure(variant != null && variant.IsActive, ErrorConstants.TreatmentPlanMessage.VariantNotOfService);
                }

                // How many times the type is done (teeth pulled, teeth filled...): cost = price x quantity
                var quantity = stageRequest.Quantity ?? 1;
                ConditionGuard.Ensure(quantity >= TreatmentPlanConstants.MinQuantity && quantity <= TreatmentPlanConstants.MaxQuantity,
                    ErrorConstants.TreatmentPlanMessage.QuantityInvalid);

                var date = stageRequest.ScheduledDate;
                if (date.HasValue)
                {
                    ConditionGuard.Ensure(date.Value >= today && (!previousDate.HasValue || date.Value >= previousDate.Value),
                        ErrorConstants.TreatmentPlanMessage.ScheduledDateInvalid);
                    previousDate = date;
                }

                checkedStages.Add((service, variant, quantity));
                var unitPrice = variant?.ReferencePrice ?? service.ReferencePrice;
                decimal? linePrice = previousLines != null && previousLines.TryGetValue((service.Id, variant?.Id), out var previous)
                    ? LinePriceOf(previous, quantity, unitPrice)
                    : null;
                var typed = stageRequest.Cost.HasValue ? decimal.Round(stageRequest.Cost.Value, 0) : (decimal?)null;
                var share = typed == null && linePrice != null ? keptShare?.Invoke(stageRequest) : null;
                slots.Add(new PlanCostCalculator.Slot(service.Id, variant?.Id, unitPrice, quantity,
                    RequestedCost: typed ?? share, LinePrice: linePrice, KeptShare: share != null));
            }

            // The doctor may move money between the sessions of a service, but not charge more than the service costs
            ConditionGuard.Ensure(!PlanCostCalculator.OverPrice(slots), ErrorConstants.TreatmentPlanMessage.SessionsOverPrice);
            ConditionGuard.Ensure(!PlanCostCalculator.UnderPrice(slots), ErrorConstants.TreatmentPlanMessage.SessionsUnderPrice);
            var costs = PlanCostCalculator.Split(slots);
            return checkedStages
                .Select((c, i) => c == null ? null : new ValidStage(stageRequests[i], c.Value.Service, c.Value.Variant, c.Value.Quantity, costs[i]))
                .ToList();
        }

        public Task<List<PendingPlanSessionResponse>> GetPendingSessionsAsync(CancellationToken cancellationToken = default) =>
            _treatmentPlanRepository.GetPendingSessionsAsync(cancellationToken);

        public async Task<List<PlanDoctorOptionResponse>> GetDoctorOptionsAsync(int? serviceId, CancellationToken cancellationToken = default)
        {
            var roomType = RoomTypeConstants.GeneralTreatment;
            if (serviceId.HasValue)
            {
                var service = (await _serviceRepository.GetByIdsAsync(new[] { serviceId.Value }, cancellationToken)).FirstOrDefault();
                ConditionGuard.Ensure<NotFoundException>(service != null, ErrorConstants.AppointmentMessage.ServiceNotFound);
                if (!string.IsNullOrWhiteSpace(service!.RequiredRoomType))
                {
                    roomType = service.RequiredRoomType;
                }
            }

            // Who worked or will work shifts in that kind of room around now
            var today = DateOnly.FromDateTime(ClinicClock.Today);
            return await _treatmentPlanRepository.GetDoctorOptionsAsync(roomType,
                today.AddDays(-TreatmentPlanConstants.DoctorSuggestionPastDays), today.AddDays(TreatmentPlanConstants.DoctorSuggestionFutureDays),
                cancellationToken);
        }

        // defaultDoctorId: the doctor of the plan, who does every session not given to another doctor
        private static void ApplyStage(TreatmentPlanStage stage, ValidStage validStage, int stageNumber, int defaultDoctorId)
        {
            stage.AssignedDoctorId = validStage.Request.AssignedDoctorId ?? defaultDoctorId;
            stage.StageNumber = stageNumber;
            // The treatment content is what the doctor typed; the service name is not used in its place
            stage.StageName = Clean(validStage.Request.StageName);
            stage.Description = Clean(validStage.Request.Description);
            stage.ServiceId = validStage.Service.Id;
            stage.ServiceVariantId = validStage.Variant?.Id;
            stage.Quantity = validStage.Quantity;
            stage.EstimatedCost = validStage.Cost;
            stage.ScheduledDate = validStage.Request.ScheduledDate;
            stage.DurationMinutes = validStage.Request.DurationMinutes;
        }

        // Totals are worked out by the server, never taken from the client
        private static void SetTotals(TreatmentPlan plan)
        {
            plan.TotalStages = plan.Stages.Count;
            plan.EstimatedTotalCost = plan.Stages.Sum(s => s.EstimatedCost);
        }

        private static string? Clean(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private static TreatmentPlanProgressResponse ToProgressResponse(TreatmentPlan plan)
        {
            var stages = plan.Stages
                .OrderBy(s => s.StageNumber)
                .ToList();

            var completedStages = stages.Count(s =>
                s.StageStatus == TreatmentPlanConstants.StageStatus.Completed);
            var cancelledStages = stages.Count(s =>
                s.StageStatus == TreatmentPlanConstants.StageStatus.Cancelled);
            var nonCancelledCount = stages.Count - cancelledStages;

            var nextStage = stages.FirstOrDefault(s =>
                s.StageStatus == TreatmentPlanConstants.StageStatus.InProgress
                || s.StageStatus == TreatmentPlanConstants.StageStatus.Scheduled);
            var completedCost = stages
                .Where(s => s.StageStatus == TreatmentPlanConstants.StageStatus.Completed)
                .Sum(s => s.ActualCost ?? s.EstimatedCost);

            return new TreatmentPlanProgressResponse
            {
                TreatmentPlanId = plan.Id,
                PlanName = plan.PlanName,
                Status = plan.Status,
                PlanVersion = plan.PlanVersion,
                Description = plan.Description,
                ExaminationId = plan.ExaminationId,
                PatientId = plan.PatientId,
                PatientName = plan.Patient?.FullName,
                CreatedByDoctorId = plan.CreatedByDoctorId,
                CreatedByDoctorName = plan.CreatedByDoctor?.FullName,
                EstimatedTotalCost = plan.EstimatedTotalCost,
                CompletedCost = completedCost,
                CreatedAt = plan.CreatedAt,
                ApprovedAt = plan.ApprovedAt,
                CancellationReason = plan.CancellationReason,
                CancelledAt = plan.CancelledAt,
                TotalStages = stages.Count,
                CompletedStages = completedStages,
                CancelledStages = cancelledStages,
                ProgressPercent = ProgressPercent(completedStages, nonCancelledCount),
                NextStage = nextStage == null ? null : ToStageResponse(nextStage, plan),
                Stages = stages.Select(s => ToStageResponse(s, plan)).ToList()
            };
        }

        // BR-134: completed / stages that are not cancelled
        private static decimal ProgressPercent(int completedStages, int nonCancelledCount)
        {
            return nonCancelledCount == 0
                ? 0m
                : Math.Round((decimal)completedStages / nonCancelledCount * 100m, 2);
        }

        private static TreatmentPlanStageResponse ToStageResponse(TreatmentPlanStage stage, TreatmentPlan plan)
        {
            // Sessions saved before a doctor could be chosen are done by the planning doctor
            var assignedToPlanDoctor = stage.AssignedDoctorId == null || stage.AssignedDoctorId == plan.CreatedByDoctorId;
            return new TreatmentPlanStageResponse
            {
                Id = stage.Id,
                StageNumber = stage.StageNumber,
                DurationMinutes = stage.DurationMinutes,
                StageName = stage.StageName,
                Description = stage.Description,
                ServiceId = stage.ServiceId,
                ServiceName = stage.Service?.ServiceName,
                ServiceVariantId = stage.ServiceVariantId,
                Quantity = stage.Quantity,
                EstimatedCost = stage.EstimatedCost,
                ActualCost = stage.ActualCost,
                StageStatus = stage.StageStatus,
                ScheduledDate = stage.ScheduledDate,
                ActualDate = stage.ActualDate,
                PerformedByDoctorId = stage.PerformedByDoctorId,
                AssignedDoctorId = stage.AssignedDoctorId ?? plan.CreatedByDoctorId,
                AssignedDoctorName = assignedToPlanDoctor ? plan.CreatedByDoctor?.FullName : stage.AssignedDoctor?.FullName,
                Notes = stage.Notes,
                Result = stage.Result,
                Procedures = stage.Procedures
                    .OrderBy(p => p.SortOrder)
                    .Select(p => new TreatmentProcedureResponse
                    {
                        Id = p.Id, ProcedureId = p.ProcedureCatalogItemId, ServiceId = p.ServiceId, ServiceVariantId = p.ServiceVariantId,
                        Name = p.Name, Unit = p.Unit, Quantity = p.Quantity,
                        Description = p.Description, UnitPrice = p.UnitPrice, Amount = p.UnitPrice * p.Quantity,
                        IsExtra = p.IsExtra, PriceNote = p.PriceNote
                    })
                    .ToList(),
                CompletedAt = stage.CompletedAt,
                AppointmentId = stage.AppointmentId
            };
        }
    }
}
