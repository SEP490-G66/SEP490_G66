using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Interfaces
{
    // Every queue (examination, imaging, minor surgery) goes WAITING -> CALLED -> ATTENDED -> IN_PROGRESS -> COMPLETED,
    // done by the room's own staff: "Gọi" -> "Có mặt" / "Vắng mặt" -> "Bắt đầu" -> "Hoàn thành" (QueueConstants).
    public interface IQueueService
    {
        Task<QueueEntry> EnqueueAsync(
            long appointmentId,
            string queueType,
            int? roomId = null,
            int? assignedStaffId = null,
            int priority = 0,
            string? notes = null,
            CancellationToken cancellationToken = default);

        // Moves the open entry of that queue to newStatus (timestamps follow); null when the visit is not in that queue
        Task<QueueEntry?> UpdateStatusAsync(
            long appointmentId,
            string queueType,
            string newStatus,
            CancellationToken cancellationToken = default);

        // Keeps the place in the queue in line with the priority of the appointment
        Task<QueueEntry?> UpdatePriorityAsync(
            long appointmentId,
            string queueType,
            int priority,
            CancellationToken cancellationToken = default);

        // The receptionist moves a patient waiting in a queue (WAITING or SKIPPED, any queue) to Thường / Ưu tiên / Khẩn cấp,
        // always with a reason. The examination queue keeps the visit's priority in line (waiting list order). Audited.
        Task<QueueEntryResponse> ChangePriorityAsync(
            long queueEntryId,
            SetPriorityRequest request,
            bool byReceptionist,
            CancellationToken cancellationToken = default);

        // Without patient details the board is safe to show on a public screen: masked name, no code, no notes
        Task<List<QueueEntryResponse>> GetQueueEntriesAsync(
            string? queueType = null,
            int? roomId = null,
            bool includePatientDetails = false,
            CancellationToken cancellationToken = default);

        // "Gọi": calls this very number instead of the first in line, e.g. when the patient first in line is not there.
        // A doctor can only call own patients of the examination and minor surgery queues, and only while no other patient
        // of theirs is called, present or being served. With others waiting ahead of the number, it is refused (code
        // QueueConstants.CallOutOfOrderCode) unless force says the caller confirmed it.
        Task<QueueEntryResponse> CallAsync(
            long queueEntryId,
            int? roomId = null,
            string? doctorUserId = null,
            bool force = false,
            CancellationToken cancellationToken = default);

        // "Có mặt": the called patient is in the room (ATTENDED); the room's staff starts when ready
        Task<QueueEntryResponse> AttendAsync(
            long queueEntryId,
            string? doctorUserId = null,
            CancellationToken cancellationToken = default);

        // "Vắng mặt": the patient was called but is not there. SKIPPED: keeps the number, goes behind everyone who was not
        // skipped and can be called again. A patient of the examination queue not examined yet who misses more calls than
        // Queue.MaxSkips becomes NO_SHOW, and so does the visit.
        Task<QueueEntryResponse> SkipAsync(
            long queueEntryId,
            string? doctorUserId = null,
            CancellationToken cancellationToken = default);

        // Moves the open entry to another doctor and room, keeping its number, missed calls and priority (null when not queued)
        Task<QueueEntry?> ReassignAsync(
            long appointmentId,
            string queueType,
            int? roomId,
            int? assignedStaffId,
            CancellationToken cancellationToken = default);

        // The open entry of that queue (null when not queued)
        Task<QueueEntry?> GetActiveEntryAsync(
            long appointmentId,
            string queueType,
            CancellationToken cancellationToken = default);

        // A doctor is on duty only between "start shift" and "end shift". Off duty (not started yet, or ended) there are no new
        // patients to call or to examine; the ones already examined are still theirs.
        Task<bool> IsDoctorOffDutyAsync(int staffId, CancellationToken cancellationToken = default);

        // A patient of the imaging queue holds one entry per order; these act on all the open entries of the visit at once.
        // Call: every entry waiting is called by the technician (technicianUserId) and the patient is told to come in.
        // A call confirmed while others waited ahead: records the numbers passed over on the entries called and in the audit log
        Task MarkCalledAheadAsync(IReadOnlyCollection<QueueEntry> called, IReadOnlyCollection<int> passedOver, CancellationToken cancellationToken = default);

        Task<List<QueueEntry>> CallAppointmentAsync(long appointmentId, string queueType, string? technicianUserId = null, CancellationToken cancellationToken = default);

        // "Có mặt": the called patient is in the room
        Task<List<QueueEntry>> AttendAppointmentAsync(long appointmentId, string queueType, CancellationToken cancellationToken = default);

        // Called and not there: the entries are SKIPPED behind the others (missed calls + 1) and the patient is told
        Task<List<QueueEntry>> SkipAppointmentAsync(long appointmentId, string queueType, CancellationToken cancellationToken = default);

        // True when the patient was marked present ("Có mặt") or is already being served in that queue
        Task<bool> IsInRoomAsync(long appointmentId, string queueType, CancellationToken cancellationToken = default);

        // The patient is taken in: every open entry of the visit becomes IN_PROGRESS
        Task StartAppointmentAsync(long appointmentId, string queueType, CancellationToken cancellationToken = default);

        // A doctor (doctorUserId) is only handed the patients assigned to that doctor
        Task<QueueEntryResponse?> CallNextAsync(
            string queueType,
            int? roomId = null,
            string? doctorUserId = null,
            CancellationToken cancellationToken = default);
    }
}
