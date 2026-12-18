using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    // The minor surgery room. A patient comes here only after the examination is finished in the examination room
    // ("Kết thúc & chuyển tiểu phẫu", AppointmentService.ReferToMinorSurgeryAsync); the visit stays IN_SERVICE until the
    // surgery doctor finishes the surgery, then it is COMPLETED and paid once at the desk with the surgery on the same invoice.
    public class MinorSurgeryService : IMinorSurgeryService
    {
        private readonly IMinorSurgeryRepository _repository;
        private readonly IAuditLogService _auditLogService;
        // Optional so unit tests can leave them out
        private readonly ICatalogRepository? _catalog;
        private readonly ICashierService? _cashier;
        private readonly ICashierRepository? _cashierRepository;
        private readonly INotificationService? _notifications;

        public MinorSurgeryService(
            IMinorSurgeryRepository repository,
            IAuditLogService auditLogService,
            ICatalogRepository? catalog = null,
            ICashierService? cashier = null,
            ICashierRepository? cashierRepository = null,
            INotificationService? notifications = null)
        {
            _repository = repository;
            _auditLogService = auditLogService;
            _catalog = catalog;
            _cashier = cashier;
            _cashierRepository = cashierRepository;
            _notifications = notifications;
        }

        public async Task<MinorSurgeryResponse> StartAsync(long queueEntryId, string doctorUserId, CancellationToken cancellationToken = default)
        {
            var (entry, _) = await LoadOwnEntryAsync(queueEntryId, doctorUserId, cancellationToken);
            // "Gọi" -> "Có mặt" -> "Bắt đầu"
            ConditionGuard.Ensure(entry.Status == QueueConstants.Attended, ErrorConstants.QueueMessage.AttendBeforeStart);
            ConditionGuard.Ensure(entry.Appointment.Status == AppointmentConstants.InServiceStatus, ErrorConstants.MinorSurgeryMessage.VisitNotInService);

            entry.Status = QueueConstants.InProgress;
            QueueService.StartClock(entry, ClinicClock.UtcNow);
            await _repository.SaveChangesAsync(cancellationToken);

            return ToResponse(entry, await _repository.GetTrackedProceduresAsync(entry.Id, cancellationToken));
        }

        public async Task<MinorSurgeryResponse> SaveProceduresAsync(long queueEntryId, SaveMinorSurgeryProceduresRequest request, string doctorUserId,
            CancellationToken cancellationToken = default)
        {
            var (entry, staffId) = await LoadOwnEntryAsync(queueEntryId, doctorUserId, cancellationToken);
            ConditionGuard.Ensure(entry.Status == QueueConstants.InProgress, ErrorConstants.MinorSurgeryMessage.NotInProgress);

            var before = await _repository.GetTrackedProceduresAsync(entry.Id, cancellationToken);
            var procedures = await ResolveAsync(request?.Procedures ?? new List<TreatmentProcedureRequest>(), before, entry, staffId, cancellationToken);

            _repository.RemoveProcedures(before);
            await _repository.AddProceduresAsync(procedures, cancellationToken);
            await _repository.SaveChangesAsync(cancellationToken);

            return ToResponse(entry, procedures);
        }

        public async Task<MinorSurgeryResponse> CompleteAsync(long queueEntryId, string doctorUserId, CancellationToken cancellationToken = default)
        {
            var (entry, _) = await LoadOwnEntryAsync(queueEntryId, doctorUserId, cancellationToken);
            ConditionGuard.Ensure(entry.Status == QueueConstants.InProgress, ErrorConstants.MinorSurgeryMessage.NotInProgress);
            var appointment = entry.Appointment;
            ConditionGuard.Ensure(appointment.Status == AppointmentConstants.InServiceStatus, ErrorConstants.MinorSurgeryMessage.VisitNotInService);

            var procedures = await _repository.GetTrackedProceduresAsync(entry.Id, cancellationToken);
            ConditionGuard.Ensure(procedures.Count > 0, ErrorConstants.MinorSurgeryMessage.NoProcedures);

            var now = ClinicClock.UtcNow;
            entry.Status = QueueConstants.Completed;
            QueueService.StopClock(entry, now);
            entry.CompletedAt = now;
            var oldStatus = appointment.Status;
            appointment.Status = AppointmentConstants.CompletedStatus;
            appointment.UpdatedAt = now;

            // The procedures' prices join the visit invoice (saved together with the statuses above: one unit of work)
            if (_cashier != null)
            {
                await _cashier.AddMinorSurgeryChargesAsync(appointment.Id, appointment.PatientId, procedures, doctorUserId, cancellationToken);
            }
            await _repository.SaveChangesAsync(cancellationToken);

            var total = procedures.Sum(p => p.UnitPrice);
            await _auditLogService.LogAsync(AuditConstants.MinorSurgeryCompleted, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                new { Status = oldStatus }, new { appointment.Status, QueueEntryId = entry.Id, Procedures = procedures.Count, Total = total });

            // Money left on the visit: the desk collects it before the patient leaves
            await DeskPaymentNotice.SendAsync(_cashierRepository, _notifications, appointment.PatientId, cancellationToken);
            if (_notifications != null && appointment.Examination != null)
            {
                await _notifications.NotifyPatientAsync(appointment.PatientId,
                    new NotificationContent(NotificationConstants.Text.ExaminationCompletedTitle,
                        string.Format(NotificationConstants.Text.ExaminationCompletedMessage, appointment.AppointmentDate.ToString("dd/MM/yyyy")),
                        NotificationConstants.Reference.Examination, appointment.Examination.Id.ToString()), cancellationToken);
            }

            return ToResponse(entry, procedures);
        }

        // An entry of today's minor surgery queue assigned to the signed-in doctor
        private async Task<(QueueEntry Entry, int StaffId)> LoadOwnEntryAsync(long queueEntryId, string doctorUserId, CancellationToken cancellationToken)
        {
            var staffId = await _repository.GetStaffProfileIdByUserIdAsync(doctorUserId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(staffId != null, ErrorConstants.AppointmentMessage.DoctorProfileNotFound);

            var entry = await _repository.GetTrackedEntryAsync(queueEntryId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(entry != null, ErrorConstants.QueueMessage.EntryNotFound);
            ConditionGuard.Ensure(entry!.QueueType == QueueConstants.MinorSurgeryType, ErrorConstants.MinorSurgeryMessage.NotMinorSurgery);
            ConditionGuard.Ensure<ForbiddenException>(entry.AssignedStaffId == staffId, ErrorConstants.MinorSurgeryMessage.NotYourPatient);
            ConditionGuard.Ensure(DateOnly.FromDateTime(ClinicClock.ToClinicTime(entry.CreatedAt)) == DateOnly.FromDateTime(ClinicClock.Today),
                ErrorConstants.QueueMessage.NotInTodayQueue);
            return (entry, staffId!.Value);
        }

        // Same rules as the procedures of a treatment session: a name (or id) of the clinic's list takes the list's name and
        // price, whatever price was sent; a name the list lacks is typed with its price (0 if free). An entry turned off since
        // stays on the surgery that already has it, at the price it had.
        private async Task<List<MinorSurgeryProcedure>> ResolveAsync(
            List<TreatmentProcedureRequest> requests,
            List<MinorSurgeryProcedure> before,
            QueueEntry entry,
            int staffId,
            CancellationToken cancellationToken)
        {
            var catalog = _catalog == null || requests.Count == 0
                ? new List<ProcedureCatalogItem>()
                : await _catalog.GetProceduresAsync(includeInactive: true, cancellationToken);
            var now = ClinicClock.UtcNow;

            return requests.Select((request, index) =>
            {
                var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
                var sentPrice = request.UnitPrice;
                ConditionGuard.Ensure(
                    (description?.Length ?? 0) <= TreatmentPlanConstants.ProcedureDescriptionMaxLength
                    && (!sentPrice.HasValue
                        || (sentPrice.Value >= 0 && sentPrice.Value <= TreatmentPlanConstants.ProcedureMaxUnitPrice
                            && sentPrice.Value == decimal.Truncate(sentPrice.Value))),
                    ErrorConstants.MinorSurgeryMessage.InvalidProcedure);

                var name = request.Name?.Trim() ?? string.Empty;
                ProcedureCatalogItem? item;
                if (request.ProcedureId.HasValue && _catalog != null)
                {
                    var id = request.ProcedureId.Value;
                    item = catalog.FirstOrDefault(x => x.Id == id);
                    ConditionGuard.Ensure(item != null && (item.IsActive || before.Any(p => p.ProcedureCatalogItemId == id)),
                        ErrorConstants.CatalogMessage.ProcedureUnknown);
                }
                else
                {
                    item = catalog.FirstOrDefault(x => x.IsActive && SameName(x.Name, name));
                }

                decimal price;
                if (item != null)
                {
                    var known = item.IsActive ? item.Price : sentPrice ?? before.FirstOrDefault(p => p.ProcedureCatalogItemId == item.Id)?.UnitPrice;
                    ConditionGuard.Ensure(known.HasValue, ErrorConstants.TreatmentPlanMessage.ProcedurePriceRequired);
                    price = known!.Value;
                    name = item.Name;
                }
                else
                {
                    ConditionGuard.Ensure(name.Length > 0 && name.Length <= TreatmentPlanConstants.ProcedureNameMaxLength,
                        ErrorConstants.MinorSurgeryMessage.InvalidProcedure);
                    ConditionGuard.Ensure(sentPrice.HasValue, ErrorConstants.TreatmentPlanMessage.ProcedurePriceRequired);
                    price = sentPrice!.Value;
                }

                return new MinorSurgeryProcedure
                {
                    AppointmentId = entry.AppointmentId,
                    QueueEntryId = entry.Id,
                    StaffProfileId = staffId,
                    SortOrder = index + 1,
                    ProcedureCatalogItemId = item?.Id,
                    Name = name,
                    Description = description,
                    UnitPrice = price,
                    CreatedAt = now
                };
            }).ToList();
        }

        // A typed name is the list's entry when equal ignoring case and surrounding spaces; accents must match
        private static bool SameName(string listed, string typed) =>
            typed.Length > 0 && string.Equals(listed.Trim().Normalize(), typed.Normalize(), StringComparison.OrdinalIgnoreCase);

        private static MinorSurgeryResponse ToResponse(QueueEntry entry, List<MinorSurgeryProcedure> procedures) => new()
        {
            QueueEntryId = entry.Id,
            AppointmentId = entry.AppointmentId,
            Status = entry.Status,
            AppointmentStatus = entry.Appointment?.Status ?? string.Empty,
            Procedures = procedures.OrderBy(p => p.SortOrder).Select(p => new MinorSurgeryProcedureResponse
            {
                Id = p.Id,
                ProcedureId = p.ProcedureCatalogItemId,
                Name = p.Name,
                Description = p.Description,
                UnitPrice = p.UnitPrice,
                CreatedAt = p.CreatedAt
            }).ToList(),
            Total = procedures.Sum(p => p.UnitPrice)
        };
    }
}
