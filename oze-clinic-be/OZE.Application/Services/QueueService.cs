using OZE.Application.Helpers;
using Microsoft.Extensions.Logging;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace OZE.Application.Services
{
    public class QueueService : IQueueService
    {
        // Queues whose patients belong to one doctor: the doctor calls, marks present / absent and serves them
        private static readonly string[] DoctorQueues = { QueueConstants.ExaminationType, QueueConstants.MinorSurgeryType };

        private readonly IQueueRepository _queueRepository;
        private readonly IRoomRepository _roomRepository;
        private readonly ILogger<QueueService> _logger;
        private readonly INotificationService? _notifications;
        // Closes the unpaid exam fee of a visit that becomes no-show; optional so unit tests can leave it out
        private readonly ICashierRepository? _cashierRepository;
        private readonly IAuditLogService? _auditLogService;

        // Notifications are optional so unit tests can build the service without them
        public QueueService(
            IQueueRepository queueRepository,
            IRoomRepository roomRepository,
            ILogger<QueueService> logger,
            INotificationService? notifications = null,
            ICashierRepository? cashierRepository = null,
            IAuditLogService? auditLogService = null)
        {
            _queueRepository = queueRepository;
            _roomRepository = roomRepository;
            _logger = logger;
            _notifications = notifications;
            _cashierRepository = cashierRepository;
            _auditLogService = auditLogService;
        }

        public async Task<QueueEntry> EnqueueAsync(
            long appointmentId,
            string queueType,
            int? roomId = null,
            int? assignedStaffId = null,
            int priority = 0,
            string? notes = null,
            CancellationToken cancellationToken = default)
        {
            var now = ClinicClock.UtcNow;
            // Imaging and minor surgery entries belong to a room from the start, so the board shows them under it
            roomId ??= (await ServiceRoomAsync(queueType, assignedStaffId, cancellationToken))?.Id;

            var entry = new QueueEntry
            {
                AppointmentId = appointmentId,
                QueueType = queueType,
                RoomId = roomId,
                AssignedStaffId = assignedStaffId,
                Priority = priority,
                Status = QueueConstants.Waiting,
                Notes = notes,
                CreatedAt = now
            };

            // The number is given by the repository, together with saving, so desks checking in together never share one
            var created = await _queueRepository.AddWithNextNumberAsync(entry, DateOnly.FromDateTime(ClinicClock.Today), cancellationToken);
            _logger.LogInformation("Enqueued appointment {AppointmentId} to {QueueType} queue as number {QueueNumber}",
                appointmentId, queueType, created.QueueNumber);

            return created;
        }

        public async Task<QueueEntry?> UpdateStatusAsync(
            long appointmentId,
            string queueType,
            string newStatus,
            CancellationToken cancellationToken = default)
        {
            var entry = await _queueRepository.GetActiveByAppointmentAndTypeAsync(appointmentId, queueType, cancellationToken);
            if (entry == null)
            {
                _logger.LogWarning("No active queue entry found for appointment {AppointmentId} and type {QueueType}", appointmentId, queueType);
                return null;
            }

            var now = ClinicClock.UtcNow;
            entry.Status = newStatus;

            if (newStatus == QueueConstants.Called)
            {
                entry.CalledAt = now;
            }
            else if (newStatus == QueueConstants.InProgress)
            {
                // "Bắt đầu" / "Tiếp tục" keeps the first start and runs the clock again after a pause (every room)
                StartClock(entry, now);
            }
            else if (newStatus == QueueConstants.Paused || newStatus == QueueConstants.Waiting || newStatus == QueueConstants.Skipped)
            {
                // Sent to imaging (or back to the waiting list): the time away is not examination time
                StopClock(entry, now);
            }
            else if (newStatus == QueueConstants.Completed || newStatus == QueueConstants.NoShow || newStatus == QueueConstants.Cancelled)
            {
                StopClock(entry, now);
                entry.CompletedAt = now;
            }

            await _queueRepository.UpdateAsync(entry, cancellationToken);
            _logger.LogInformation("Updated queue entry {QueueId} for appointment {AppointmentId} to {Status}",
                entry.Id, appointmentId, newStatus);

            return entry;
        }

        public async Task<QueueEntry?> UpdatePriorityAsync(
            long appointmentId,
            string queueType,
            int priority,
            CancellationToken cancellationToken = default)
        {
            var entry = await _queueRepository.GetActiveByAppointmentAndTypeAsync(appointmentId, queueType, cancellationToken);
            if (entry == null)
            {
                _logger.LogWarning("No active queue entry found for appointment {AppointmentId} and type {QueueType}", appointmentId, queueType);
                return null;
            }

            entry.Priority = priority;
            // The reason is the appointment's from now on (QueueEntryResponse falls back to it)
            entry.PriorityReason = null;
            await _queueRepository.UpdateAsync(entry, cancellationToken);
            return entry;
        }

        public async Task<QueueEntryResponse> ChangePriorityAsync(
            long queueEntryId,
            SetPriorityRequest request,
            bool byReceptionist,
            CancellationToken cancellationToken = default)
        {
            ConditionGuard.Ensure<ForbiddenException>(byReceptionist, ErrorConstants.QueueMessage.PriorityOnlyReceptionist);

            var entry = await _queueRepository.GetByIdAsync(queueEntryId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(entry != null, ErrorConstants.QueueMessage.EntryNotFound);
            ConditionGuard.Ensure(DateOnly.FromDateTime(ClinicClock.ToClinicTime(entry!.CreatedAt)) == DateOnly.FromDateTime(ClinicClock.Today),
                ErrorConstants.QueueMessage.NotInTodayQueue);
            // Only someone still in line has a place to change; called, in the room, at imaging (PAUSED) or done do not
            ConditionGuard.Ensure(QueueConstants.CallableStatuses.Contains(entry.Status), ErrorConstants.QueueMessage.PriorityOnlyWaiting);

            var priority = request?.Priority ?? -1;
            ConditionGuard.Ensure(PriorityConstants.AllowedLevels.Contains(priority), ErrorConstants.AppointmentMessage.PriorityInvalid);
            var reason = request!.Reason?.Trim() ?? string.Empty;
            ConditionGuard.Ensure(reason.Length > 0, ErrorConstants.QueueMessage.PriorityChangeReasonRequired);
            ConditionGuard.Ensure(reason.Length <= PriorityReasonMaxLength, ErrorConstants.QueueMessage.PriorityReasonTooLong);

            // Back to normal keeps no reason on the row (the audit log keeps it)
            var shownReason = priority == PriorityConstants.Normal ? null : reason;
            ConditionGuard.Ensure(await _queueRepository.TryUpdatePriorityAsync(entry.Id, priority, shownReason, cancellationToken),
                ErrorConstants.QueueMessage.PriorityOnlyWaiting);
            _queueRepository.Detach(entry);

            // The imaging queue holds one entry per order of the visit and serves them together: they all move as one
            if (entry.QueueType == QueueConstants.ImagingType)
            {
                var others = (await _queueRepository.GetActiveEntriesAsync(QueueConstants.ImagingType, null, null, cancellationToken) ?? new List<QueueEntry>())
                    .Where(x => x.AppointmentId == entry.AppointmentId && x.Id != entry.Id && QueueConstants.CallableStatuses.Contains(x.Status));
                foreach (var other in others)
                {
                    await _queueRepository.TryUpdatePriorityAsync(other.Id, priority, shownReason, cancellationToken);
                }
            }

            // The waiting list and "call next" of the examination queue order by the visit's priority
            if (entry.QueueType == QueueConstants.ExaminationType)
            {
                await _queueRepository.UpdateAppointmentPriorityAsync(entry.AppointmentId, priority, shownReason, ClinicClock.UtcNow, cancellationToken);
            }

            var old = new { entry.Priority, entry.PriorityReason };
            entry.Priority = priority;
            entry.PriorityReason = shownReason;
            if (_auditLogService != null)
            {
                await _auditLogService.LogAsync(AuditConstants.QueuePriorityChanged, AuditConstants.QueueEntryEntity, entry.Id.ToString(),
                    new { old.Priority, Reason = old.PriorityReason, entry.QueueType, entry.AppointmentId },
                    new { entry.Priority, Reason = shownReason, entry.QueueType, entry.AppointmentId }, reason);
            }

            _logger.LogInformation("Queue entry {QueueId} ({QueueType}) priority changed from {Old} to {New}", entry.Id, entry.QueueType, old.Priority, priority);
            var response = MapToResponse(entry, includePatientDetails: true);
            response.PriorityReason = shownReason;
            return response;
        }

        private const int PriorityReasonMaxLength = 500;

        public async Task<List<QueueEntryResponse>> GetQueueEntriesAsync(
            string? queueType = null,
            int? roomId = null,
            bool includePatientDetails = false,
            CancellationToken cancellationToken = default)
        {
            var entries = await _queueRepository.GetActiveEntriesAsync(queueType, roomId, null, cancellationToken);
            entries = await OrderForCallingAsync(entries, queueType, cancellationToken);
            var responses = entries.Select(x => MapToResponse(x, includePatientDetails)).ToList();
            await FillServiceRoomsAsync(entries, responses, cancellationToken);
            return responses;
        }

        // Queues served in a room of their own kind (not the doctor's exam room)
        private static readonly Dictionary<string, string> RoomTypeOfQueue = new()
        {
            [QueueConstants.ImagingType] = RoomTypeConstants.XRay,
            [QueueConstants.MinorSurgeryType] = RoomTypeConstants.MinorSurgery
        };

        // The room an imaging / minor surgery entry is served in: the room of the staff member's shift today, else the only
        // room of that kind. Null for the examination queue (its room is given by the caller) or when it cannot be told.
        private async Task<Room?> ServiceRoomAsync(string queueType, int? staffId, CancellationToken cancellationToken)
        {
            if (!RoomTypeOfQueue.TryGetValue(queueType, out var roomType))
            {
                return null;
            }

            var today = DateOnly.FromDateTime(ClinicClock.Today);
            var shiftRoom = staffId.HasValue ? await _queueRepository.GetShiftRoomAsync(staffId.Value, today, cancellationToken) : null;
            return shiftRoom?.RoomType == roomType ? shiftRoom : await _queueRepository.GetOnlyRoomOfTypeAsync(roomType, cancellationToken);
        }

        // Entries saved before their room was recorded show the room they are served in
        private async Task FillServiceRoomsAsync(List<QueueEntry> entries, List<QueueEntryResponse> responses, CancellationToken cancellationToken)
        {
            var found = new Dictionary<string, Room?>();
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry.RoomId != null || !RoomTypeOfQueue.ContainsKey(entry.QueueType))
                {
                    continue;
                }

                var key = $"{entry.QueueType}:{entry.AssignedStaffId}";
                if (!found.TryGetValue(key, out var room))
                {
                    room = await ServiceRoomAsync(entry.QueueType, entry.AssignedStaffId, cancellationToken);
                    found[key] = room;
                }

                if (room != null)
                {
                    responses[i].RoomId = room.Id;
                    responses[i].RoomName = room.RoomName;
                }
            }
        }

        public async Task<QueueEntryResponse?> CallNextAsync(
            string queueType,
            int? roomId = null,
            string? doctorUserId = null,
            CancellationToken cancellationToken = default)
        {
            // Patients of the examination and minor surgery queues belong to one doctor, so a doctor only calls those
            int? assignedStaffId = null;
            var offDuty = false;
            if (doctorUserId != null && DoctorQueues.Contains(queueType))
            {
                assignedStaffId = await _queueRepository.GetStaffProfileIdByUserIdAsync(doctorUserId, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(assignedStaffId != null, ErrorConstants.AppointmentMessage.DoctorProfileNotFound);
                offDuty = await IsDoctorOffDutyAsync(assignedStaffId!.Value, cancellationToken);
                await EnsureDoctorIsFreeAsync(assignedStaffId.Value, cancellationToken);
            }

            var entries = await _queueRepository.GetActiveEntriesAsync(queueType, roomId, assignedStaffId, cancellationToken);
            entries = await OrderForCallingAsync(entries, queueType, cancellationToken);
            // A doctor off duty (shift not started, or ended) is only handed patients already examined (back from the X-ray,
            // or sent to minor surgery). A patient at imaging is PAUSED, not waiting, so the next one is called instead
            foreach (var next in entries.Where(x => QueueConstants.CallableStatuses.Contains(x.Status)
                && (!offDuty || queueType != QueueConstants.ExaminationType || x.Appointment?.Examination != null)))
            {
                var targetRoomId = roomId ?? next.RoomId;
                await EnsureRoomHasFreeSlotAsync(targetRoomId, cancellationToken);

                var calledAt = ClinicClock.UtcNow;
                // Someone else may have called this patient a moment ago, then the next one in line is ours
                if (!await _queueRepository.TryMarkCalledAsync(next.Id, roomId, null, calledAt, cancellationToken))
                {
                    continue;
                }

                // Saved by the update above; the copy below only builds the answer and must not be saved again
                _queueRepository.Detach(next);

                next.Status = QueueConstants.Called;
                next.CalledAt = calledAt;
                if (roomId.HasValue)
                {
                    next.RoomId = roomId.Value;
                }

                var called = MapToResponse(next, includePatientDetails: true);
                await NotifyCalledAsync(next, called, cancellationToken);
                return called;
            }

            return null;
        }

        public async Task<QueueEntryResponse> CallAsync(
            long queueEntryId,
            int? roomId = null,
            string? doctorUserId = null,
            bool force = false,
            CancellationToken cancellationToken = default)
        {
            var entry = await _queueRepository.GetByIdAsync(queueEntryId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(entry != null, ErrorConstants.QueueMessage.EntryNotFound);

            var staffId = await EnsureOwnPatientAsync(entry!, doctorUserId, ErrorConstants.QueueMessage.NotYourPatientToCall, cancellationToken);
            if (staffId != null && entry!.QueueType == QueueConstants.ExaminationType)
            {
                ConditionGuard.ThrowIf(entry.Appointment?.Examination == null && await IsDoctorOffDutyAsync(staffId.Value, cancellationToken),
                    ErrorConstants.QueueMessage.DoctorNotOnShift);
            }

            // Numbers of earlier days are history, they cannot be called any more
            ConditionGuard.Ensure(DateOnly.FromDateTime(ClinicClock.ToClinicTime(entry!.CreatedAt)) == DateOnly.FromDateTime(ClinicClock.Today), ErrorConstants.QueueMessage.NotInTodayQueue);
            // A patient at imaging is PAUSED: only in the imaging queue until the result is sent
            ConditionGuard.ThrowIf(entry.Status == QueueConstants.Paused, ErrorConstants.QueueMessage.PatientAtImaging);
            ConditionGuard.Ensure(QueueConstants.CallableStatuses.Contains(entry.Status), ErrorConstants.QueueMessage.OnlyWaitingCanBeCalled);

            if (staffId != null)
            {
                await EnsureDoctorIsFreeAsync(staffId.Value, cancellationToken);
            }

            var targetRoomId = roomId ?? entry.RoomId;
            await EnsureRoomHasFreeSlotAsync(targetRoomId, cancellationToken);

            // Others waiting ahead: refused until the caller confirms (force), then recorded as a call out of order
            var ahead = await NumbersAheadAsync(entry, cancellationToken);
            if (!force && ahead.Count > 0)
            {
                throw new ConflictException(
                    string.Format(ErrorConstants.QueueMessage.CalledOutOfOrder, string.Join(", ", ahead), entry.QueueNumber),
                    QueueConstants.CallOutOfOrderCode);
            }

            var calledAt = ClinicClock.UtcNow;
            // Checked again in the update itself: someone else may have called this number a moment ago
            ConditionGuard.Ensure(await _queueRepository.TryMarkCalledAsync(entry.Id, roomId, null, calledAt, cancellationToken),
                ErrorConstants.QueueMessage.OnlyWaitingCanBeCalled);
            // Saved by the update above; the copy below only builds the answer and must not be saved again
            _queueRepository.Detach(entry);

            entry.Status = QueueConstants.Called;
            entry.CalledAt = calledAt;
            if (roomId.HasValue)
            {
                entry.RoomId = roomId.Value;
            }
            await MarkCalledAheadAsync(new[] { entry }, ahead, cancellationToken);

            var response = MapToResponse(entry, includePatientDetails: true);
            await NotifyCalledAsync(entry, response, cancellationToken);
            return response;
        }

        public async Task<QueueEntryResponse> AttendAsync(
            long queueEntryId,
            string? doctorUserId = null,
            CancellationToken cancellationToken = default)
        {
            var entry = await _queueRepository.GetByIdAsync(queueEntryId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(entry != null, ErrorConstants.QueueMessage.EntryNotFound);
            await EnsureOwnPatientAsync(entry!, doctorUserId, ErrorConstants.QueueMessage.NotYourPatientToMark, cancellationToken);
            ConditionGuard.Ensure(entry!.Status == QueueConstants.Called, ErrorConstants.QueueMessage.OnlyCalledCanAttend);

            // Checked again in the update itself: the entry may have been marked absent at this very moment
            // Every room: the clock runs from the moment the patient is present (again after imaging)
            var now = ClinicClock.UtcNow;
            ConditionGuard.Ensure(await _queueRepository.TryMarkAttendedAsync(entry.Id, now, cancellationToken), ErrorConstants.QueueMessage.OnlyCalledCanAttend);
            _queueRepository.Detach(entry);

            entry.Status = QueueConstants.Attended;
            StartClock(entry, now);
            _logger.LogInformation("Queue entry {QueueId} of appointment {AppointmentId} is present in the room", entry.Id, entry.AppointmentId);
            return MapToResponse(entry, includePatientDetails: true);
        }

        public async Task<QueueEntryResponse> SkipAsync(
            long queueEntryId,
            string? doctorUserId = null,
            CancellationToken cancellationToken = default)
        {
            var entry = await _queueRepository.GetByIdAsync(queueEntryId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(entry != null, ErrorConstants.QueueMessage.EntryNotFound);
            await EnsureOwnPatientAsync(entry!, doctorUserId, ErrorConstants.QueueMessage.NotYourPatient, cancellationToken);

            ConditionGuard.Ensure(entry!.Status == QueueConstants.Called, ErrorConstants.QueueMessage.OnlyCalledCanBeSkipped);

            // Only a patient who has not been examined yet can be dropped from the visit; one in the middle of it (back from
            // the X-ray) stays SKIPPED and is called again
            var noShow = entry.QueueType == QueueConstants.ExaminationType
                && entry.Appointment?.Examination == null
                && entry.Appointment?.Status == AppointmentConstants.CheckedInStatus
                && entry.SkipCount + 1 > await GetMaxSkipsAsync(cancellationToken);

            var now = ClinicClock.UtcNow;
            // Checked again in the update itself: the patient may have walked in at this very moment
            ConditionGuard.Ensure(await _queueRepository.TryMoveBackAsync(entry.Id, noShow, now, cancellationToken),
                ErrorConstants.QueueMessage.OnlyCalledCanBeSkipped);
            // Saved by the update above; the copy below only builds the answer and must not be saved again
            _queueRepository.Detach(entry);

            entry.Status = noShow ? QueueConstants.NoShow : QueueConstants.Skipped;
            entry.CalledAt = null;
            entry.SkipCount++;
            if (noShow)
            {
                entry.CompletedAt = now;
            }
            _logger.LogInformation("Queue entry {QueueId} of appointment {AppointmentId} was called and not there ({SkipCount} time(s)), now {Status}",
                entry.Id, entry.AppointmentId, entry.SkipCount, entry.Status);

            if (noShow)
            {
                await CloseAsNoShowAsync(entry, now, cancellationToken);
            }
            else
            {
                await NotifySkippedAsync(entry, cancellationToken);
            }
            return MapToResponse(entry, includePatientDetails: true);
        }

        // The visit ends as no-show, like the receptionist's "Không đến": the unpaid exam fee is dropped and the patient told
        private async Task CloseAsNoShowAsync(QueueEntry entry, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (!await _queueRepository.TryMarkAppointmentNoShowAsync(entry.AppointmentId, now, cancellationToken))
            {
                return;
            }

            await ExamFee.CloseUnpaidAsync(_cashierRepository, entry.AppointmentId, cancellationToken);
            if (_auditLogService != null)
            {
                await _auditLogService.LogAsync(AuditConstants.QueueNoShow, AuditConstants.AppointmentEntity, entry.AppointmentId.ToString(),
                    new { Status = AppointmentConstants.CheckedInStatus }, new { Status = AppointmentConstants.NoShowStatus, entry.SkipCount });
            }

            var patientId = entry.Appointment?.PatientId;
            if (_notifications != null && patientId != null)
            {
                await NotifyPatientOfEntryAsync(entry, patientId.Value, NotificationConstants.Text.NoShowAfterMissedCallsTitle,
                    NotificationConstants.Text.NoShowAfterMissedCallsMessage, cancellationToken);
            }
        }

        private async Task<int> GetMaxSkipsAsync(CancellationToken cancellationToken)
        {
            var value = await _queueRepository.GetConfigValueAsync(ConfigKeyConstants.QueueMaxSkips, cancellationToken);
            return int.TryParse(value, out var max) && max >= 0 ? max : QueueConstants.DefaultMaxSkips;
        }

        // A doctor acts only on own patients of the examination and minor surgery queues. Returns the doctor's staff id
        // (null when the caller is reception, a manager, or the queue is not a doctor's)
        private async Task<int?> EnsureOwnPatientAsync(QueueEntry entry, string? doctorUserId, string notOwnMessage, CancellationToken cancellationToken)
        {
            if (doctorUserId == null || !DoctorQueues.Contains(entry.QueueType))
            {
                return null;
            }

            var staffId = await _queueRepository.GetStaffProfileIdByUserIdAsync(doctorUserId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(staffId != null, ErrorConstants.AppointmentMessage.DoctorProfileNotFound);
            ConditionGuard.Ensure<ForbiddenException>(entry.AssignedStaffId == staffId, notOwnMessage);
            return staffId;
        }

        // A doctor sees one patient at a time, in the examination and the minor surgery room alike: the next one is called
        // only after the current one was marked absent or finished. A patient sent to the X-ray is PAUSED and does not
        // keep the doctor busy.
        private async Task EnsureDoctorIsFreeAsync(int staffId, CancellationToken cancellationToken)
        {
            foreach (var queueType in DoctorQueues)
            {
                var own = await _queueRepository.GetActiveEntriesAsync(queueType, null, staffId, cancellationToken) ?? new List<QueueEntry>();
                ConditionGuard.ThrowIf(own.Any(x => QueueConstants.BusyStatuses.Contains(x.Status)), ErrorConstants.QueueMessage.DoctorAlreadyHasPatient);
            }
        }

        // The numbers still waiting ahead of this one in its line ("call next" would take them first). The line of the
        // examination and minor surgery queues is the doctor's own.
        private async Task<List<int>> NumbersAheadAsync(QueueEntry entry, CancellationToken cancellationToken)
        {
            var staffId = DoctorQueues.Contains(entry.QueueType) ? entry.AssignedStaffId : null;
            var line = await _queueRepository.GetActiveEntriesAsync(entry.QueueType, null, staffId, cancellationToken) ?? new List<QueueEntry>();
            if (!line.Any(x => x.Id != entry.Id && QueueConstants.CallableStatuses.Contains(x.Status)))
            {
                return new List<int>();
            }

            // A doctor off duty is only handed patients already examined, so the others are not ahead of anyone
            var offDuty = entry.QueueType == QueueConstants.ExaminationType && staffId.HasValue
                && await IsDoctorOffDutyAsync(staffId.Value, cancellationToken);
            return (await OrderForCallingAsync(line, entry.QueueType, cancellationToken))
                .TakeWhile(x => x.Id != entry.Id)
                .Where(x => QueueConstants.CallableStatuses.Contains(x.Status) && (!offDuty || x.Appointment?.Examination != null))
                .Select(x => x.QueueNumber)
                .ToList();
        }

        public async Task MarkCalledAheadAsync(IReadOnlyCollection<QueueEntry> called, IReadOnlyCollection<int> passedOver, CancellationToken cancellationToken = default)
        {
            if (called.Count == 0 || passedOver.Count == 0)
            {
                return;
            }

            var numbers = string.Join(", ", passedOver);
            await _queueRepository.SetCalledAheadOfAsync(called.Select(x => x.Id).ToList(), numbers, cancellationToken);
            foreach (var entry in called)
            {
                entry.CalledAheadOf = numbers;
            }

            var first = called.First();
            if (_auditLogService != null)
            {
                await _auditLogService.LogAsync(AuditConstants.QueueCalledOutOfOrder, AuditConstants.QueueEntryEntity, first.Id.ToString(),
                    null, new { first.QueueType, first.AppointmentId, first.QueueNumber, PassedOver = numbers });
            }
            _logger.LogInformation("Queue number {QueueNumber} ({QueueType}) was called ahead of {PassedOver}", first.QueueNumber, first.QueueType, numbers);
        }

        public async Task<List<QueueEntry>> CallAppointmentAsync(long appointmentId, string queueType, string? technicianUserId = null, CancellationToken cancellationToken = default)
        {
            var entries = await GetOpenEntriesOfAppointmentAsync(appointmentId, queueType, cancellationToken);
            // Already called or in the room: calling again would only repeat the notification
            ConditionGuard.Ensure(entries.All(x => QueueConstants.CallableStatuses.Contains(x.Status)), ErrorConstants.QueueMessage.OnlyWaitingCanBeCalled);

            // One patient at a time in the technician's room: the one called, present or being imaged comes first
            int? technicianId = null;
            if (technicianUserId != null)
            {
                technicianId = await _queueRepository.GetStaffProfileIdByUserIdAsync(technicianUserId, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(technicianId != null, ErrorConstants.QueueMessage.TechnicianNotFound);
                var all = await _queueRepository.GetActiveEntriesAsync(queueType, null, technicianId, cancellationToken) ?? new List<QueueEntry>();
                ConditionGuard.ThrowIf(all.Any(x => x.AppointmentId != appointmentId && QueueConstants.BusyStatuses.Contains(x.Status)),
                    ErrorConstants.QueueMessage.TechnicianAlreadyHasPatient);
            }

            // The patient goes to the room of the technician's shift
            var roomId = technicianId.HasValue ? (await ServiceRoomAsync(queueType, technicianId, cancellationToken))?.Id : null;
            var calledAt = ClinicClock.UtcNow;
            var called = new List<QueueEntry>();
            foreach (var entry in entries)
            {
                // Checked again in the update itself: another technician may have called the patient a moment ago
                if (await _queueRepository.TryMarkCalledAsync(entry.Id, roomId, technicianId, calledAt, cancellationToken))
                {
                    entry.Status = QueueConstants.Called;
                    entry.CalledAt = calledAt;
                    entry.RoomId = roomId ?? entry.RoomId;
                    entry.AssignedStaffId = technicianId ?? entry.AssignedStaffId;
                    called.Add(entry);
                }
            }

            ConditionGuard.Ensure(called.Count > 0, ErrorConstants.QueueMessage.OnlyWaitingCanBeCalled);
            _logger.LogInformation("Called appointment {AppointmentId} in the {QueueType} queue ({Count} entries)", appointmentId, queueType, called.Count);

            var patientId = called[0].Appointment?.PatientId;
            if (_notifications != null && patientId != null)
            {
                await NotifyPatientOfEntryAsync(called[0], patientId.Value, NotificationConstants.Text.YourTurnTitle,
                    NotificationConstants.Text.YourTurnImagingMessage, cancellationToken);
            }

            return called;
        }

        public async Task<List<QueueEntry>> AttendAppointmentAsync(long appointmentId, string queueType, CancellationToken cancellationToken = default)
        {
            var entries = await GetOpenEntriesOfAppointmentAsync(appointmentId, queueType, cancellationToken);
            var now = ClinicClock.UtcNow;
            var attended = new List<QueueEntry>();
            foreach (var entry in entries.Where(x => x.Status == QueueConstants.Called))
            {
                if (await _queueRepository.TryMarkAttendedAsync(entry.Id, now, cancellationToken))
                {
                    entry.Status = QueueConstants.Attended;
                    StartClock(entry, now);
                    attended.Add(entry);
                }
            }

            ConditionGuard.Ensure(attended.Count > 0, ErrorConstants.QueueMessage.OnlyCalledCanAttend);
            _logger.LogInformation("Appointment {AppointmentId} is present in the {QueueType} room", appointmentId, queueType);
            return attended;
        }

        public async Task<List<QueueEntry>> SkipAppointmentAsync(long appointmentId, string queueType, CancellationToken cancellationToken = default)
        {
            var entries = await GetOpenEntriesOfAppointmentAsync(appointmentId, queueType, cancellationToken);
            var now = ClinicClock.UtcNow;
            var skipped = new List<QueueEntry>();
            foreach (var entry in entries.Where(x => x.Status == QueueConstants.Called))
            {
                // Checked again in the update itself: the patient may have been received at this very moment. The patient is
                // in the middle of the visit (examined already), so the entry is never closed as no-show here
                if (await _queueRepository.TryMoveBackAsync(entry.Id, false, now, cancellationToken))
                {
                    entry.Status = QueueConstants.Skipped;
                    entry.CalledAt = null;
                    entry.SkipCount++;
                    skipped.Add(entry);
                }
            }

            ConditionGuard.Ensure(skipped.Count > 0, ErrorConstants.QueueMessage.OnlyCalledCanBeSkipped);
            _logger.LogInformation("Appointment {AppointmentId} was called in the {QueueType} queue and not there", appointmentId, queueType);

            var patientId = skipped[0].Appointment?.PatientId;
            if (_notifications != null && patientId != null)
            {
                await NotifyPatientOfEntryAsync(skipped[0], patientId.Value, NotificationConstants.Text.MissedTurnTitle,
                    NotificationConstants.Text.MissedImagingTurnMessage, cancellationToken);
            }

            return skipped;
        }

        public async Task<bool> IsInRoomAsync(long appointmentId, string queueType, CancellationToken cancellationToken = default)
        {
            var entries = await _queueRepository.GetActiveEntriesAsync(queueType, null, null, cancellationToken) ?? new List<QueueEntry>();
            return entries.Any(x => x.AppointmentId == appointmentId && (x.Status == QueueConstants.Attended || x.Status == QueueConstants.InProgress));
        }

        public async Task StartAppointmentAsync(long appointmentId, string queueType, CancellationToken cancellationToken = default)
        {
            var entries = await _queueRepository.GetActiveEntriesAsync(queueType, null, null, cancellationToken) ?? new List<QueueEntry>();
            var startedAt = ClinicClock.UtcNow;
            foreach (var entry in entries.Where(x => x.AppointmentId == appointmentId
                && x.Status != QueueConstants.InProgress && x.Status != QueueConstants.Paused))
            {
                await _queueRepository.TryMarkStartedAsync(entry.Id, startedAt, cancellationToken);
            }
        }

        // Open entries of one visit in a queue today; the imaging queue holds one per order
        private async Task<List<QueueEntry>> GetOpenEntriesOfAppointmentAsync(long appointmentId, string queueType, CancellationToken cancellationToken)
        {
            var entries = (await _queueRepository.GetActiveEntriesAsync(queueType, null, null, cancellationToken) ?? new List<QueueEntry>())
                .Where(x => x.AppointmentId == appointmentId)
                .ToList();
            ConditionGuard.Ensure<NotFoundException>(entries.Count > 0, ErrorConstants.QueueMessage.NotInImagingQueue);
            return entries;
        }

        // The patient learns at once that it is their turn; a failed notification never undoes the call
        private async Task NotifyCalledAsync(QueueEntry entry, QueueEntryResponse called, CancellationToken cancellationToken)
        {
            var patientId = entry.Appointment?.PatientId;
            if (_notifications == null || patientId == null)
            {
                return;
            }

            var number = called.QueueNumber.ToString("D2");
            var message = string.IsNullOrWhiteSpace(called.RoomName)
                ? string.Format(NotificationConstants.Text.YourTurnAtDeskMessage, number)
                : string.Format(NotificationConstants.Text.YourTurnMessage, number, called.RoomName);
            await NotifyPatientOfEntryAsync(entry, patientId.Value, NotificationConstants.Text.YourTurnTitle, message, cancellationToken);
        }

        // Called and not there: the patient keeps the number and is called again later
        private async Task NotifySkippedAsync(QueueEntry entry, CancellationToken cancellationToken)
        {
            var patientId = entry.Appointment?.PatientId;
            if (_notifications == null || patientId == null)
            {
                return;
            }

            var message = string.Format(NotificationConstants.Text.MissedTurnMessage, entry.QueueNumber.ToString("D2"));
            await NotifyPatientOfEntryAsync(entry, patientId.Value, NotificationConstants.Text.MissedTurnTitle, message, cancellationToken);
        }

        // A notification never fails the queue action it reports
        private async Task NotifyPatientOfEntryAsync(QueueEntry entry, int patientId, string title, string message, CancellationToken cancellationToken)
        {
            try
            {
                await _notifications!.NotifyPatientAsync(patientId,
                    new NotificationContent(title, message, NotificationConstants.Reference.Appointment, entry.AppointmentId.ToString()), cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not notify the patient of queue entry {QueueEntryId}", entry.Id);
            }
        }

        // The examination queue uses the waiting-list order, so "call next" calls the patient shown on top of the
        // waiting list. Other queues: priority, then missed calls, then queue number (QueueOrder).
        private async Task<List<QueueEntry>> OrderForCallingAsync(List<QueueEntry> entries, string? queueType, CancellationToken cancellationToken)
        {
            if (queueType != QueueConstants.ExaminationType)
            {
                return QueueOrder.Sort(entries);
            }

            var value = await _queueRepository.GetConfigValueAsync(ConfigKeyConstants.CheckInLateMinutes, cancellationToken);
            ConditionGuard.Ensure(int.TryParse(value, out var lateMinutes),
                string.Format(ErrorConstants.AppointmentMessage.ConfigMissing, ConfigKeyConstants.CheckInLateMinutes));

            return WaitingOrder.Sort(entries, e => e.Appointment, e => e.SkipCount, lateMinutes);
        }

        public async Task<QueueEntry?> ReassignAsync(
            long appointmentId,
            string queueType,
            int? roomId,
            int? assignedStaffId,
            CancellationToken cancellationToken = default)
        {
            var entry = await _queueRepository.GetActiveByAppointmentAndTypeAsync(appointmentId, queueType, cancellationToken);
            if (entry == null)
            {
                return null;
            }

            entry.RoomId = roomId;
            entry.AssignedStaffId = assignedStaffId;
            // Called (or present) for the doctor who left: waiting again, now for the new doctor
            if (entry.Status == QueueConstants.Called || entry.Status == QueueConstants.Attended)
            {
                StopClock(entry, ClinicClock.UtcNow);
                entry.Status = QueueConstants.Waiting;
                entry.CalledAt = null;
            }

            await _queueRepository.UpdateAsync(entry, cancellationToken);
            _logger.LogInformation("Queue entry {QueueId} of appointment {AppointmentId} moved to staff {StaffId}, keeping number {QueueNumber}",
                entry.Id, appointmentId, assignedStaffId, entry.QueueNumber);
            return entry;
        }

        public Task<QueueEntry?> GetActiveEntryAsync(long appointmentId, string queueType, CancellationToken cancellationToken = default)
        {
            return _queueRepository.GetActiveByAppointmentAndTypeAsync(appointmentId, queueType, cancellationToken);
        }

        public async Task<bool> IsDoctorOffDutyAsync(int staffId, CancellationToken cancellationToken = default)
        {
            return await _queueRepository.IsOffDutyAsync(staffId, DateOnly.FromDateTime(ClinicClock.Today), cancellationToken);
        }

        private async Task EnsureRoomHasFreeSlotAsync(int? roomId, CancellationToken cancellationToken)
        {
            if (!roomId.HasValue)
            {
                return;
            }

            var room = await _roomRepository.GetByIdAsync(roomId.Value, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(room != null, ErrorConstants.RoomMessage.RoomNotFound);
            var occupied = await _roomRepository.CountOccupiedAsync(roomId.Value, cancellationToken);
            ConditionGuard.ThrowIf(occupied >= room!.SlotCount, ErrorConstants.RoomMessage.NoFreeSlot);
        }

        private static QueueEntryResponse MapToResponse(QueueEntry x, bool includePatientDetails) => new()
        {
            Id = x.Id,
            AppointmentId = x.AppointmentId,
            QueueType = x.QueueType,
            RoomId = x.RoomId,
            RoomName = x.Room?.RoomName,
            AssignedStaffId = x.AssignedStaffId,
            StaffName = x.AssignedStaff?.FullName,
            PatientName = includePatientDetails
                ? x.Appointment?.Patient?.FullName ?? string.Empty
                : MaskName(x.Appointment?.Patient?.FullName),
            PatientCode = includePatientDetails ? x.Appointment?.Patient?.PatientCode ?? string.Empty : string.Empty,
            QueueNumber = x.QueueNumber,
            Priority = x.Priority,
            // The patient may learn they are prioritized, not why (Law on Medical Examination and Treatment 2023, art. 3.2)
            PriorityReason = includePatientDetails ? QueueOrder.PriorityReasonOf(x) : null,
            SkipCount = x.SkipCount,
            Status = x.Status,
            CalledAt = x.CalledAt,
            CalledAheadOf = includePatientDetails ? x.CalledAheadOf : null,
            StartedAt = x.StartedAt,
            ElapsedSeconds = x.ElapsedSeconds,
            RunningSince = x.RunningSince,
            CompletedAt = x.CompletedAt,
            Notes = includePatientDetails ? x.Notes : null,
            CreatedAt = x.CreatedAt
        };

        // Room clock: the first start stays; the clock runs again from now (no-op while already running)
        internal static void StartClock(QueueEntry entry, DateTimeOffset now)
        {
            entry.StartedAt ??= now;
            entry.RunningSince ??= now;
        }

        // Adds the running stretch to the time counted and stops the clock (no-op when it is not running)
        internal static void StopClock(QueueEntry entry, DateTimeOffset now)
        {
            if (entry.RunningSince is not { } since)
            {
                return;
            }
            entry.ElapsedSeconds += Math.Max(0, (int)(now - since).TotalSeconds);
            entry.RunningSince = null;
        }

        // "Nguyen Van An" -> "N*** V*** A***": enough for a patient to recognise the name, not for a stranger to learn it
        private static string MaskName(string? fullName)
        {
            var words = (fullName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return string.Join(' ', words.Select(word => word[0] + new string(QueueConstants.MaskCharacter, QueueConstants.MaskedLength)));
        }
    }
}
