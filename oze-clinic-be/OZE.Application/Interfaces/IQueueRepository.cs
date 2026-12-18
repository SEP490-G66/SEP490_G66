using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OZE.Domain.Entities;

namespace OZE.Application.Interfaces
{
    public interface IQueueRepository
    {
        // Gives the entry the next number of its queue for that day and saves it; two callers never get the same number
        Task<QueueEntry> AddWithNextNumberAsync(QueueEntry entry, DateOnly date, CancellationToken cancellationToken = default);
        Task<QueueEntry?> GetByIdAsync(long id, CancellationToken cancellationToken = default);
        Task<QueueEntry?> GetActiveByAppointmentAndTypeAsync(long appointmentId, string queueType, CancellationToken cancellationToken = default);
        // Entries of today still on the board: the highest priority first; inside a priority, patients who were called and
        // not there come after everyone who was not (the more times, the later), then the queue number (QueueOrder).
        // The examination queue is ordered again by QueueService with the waiting-list order (WaitingOrder).
        // A room also shows the entries not yet assigned to any room.
        Task<List<QueueEntry>> GetActiveEntriesAsync(string? queueType, int? roomId, int? assignedStaffId, CancellationToken cancellationToken = default);
        // Entries of this type finished today for one staff member, latest first
        Task<List<QueueEntry>> GetCompletedTodayAsync(string queueType, int assignedStaffId, CancellationToken cancellationToken = default);
        // Procedures recorded in these minor surgery turns, in their order
        Task<List<MinorSurgeryProcedure>> GetMinorSurgeryProceduresAsync(IReadOnlyCollection<long> queueEntryIds, CancellationToken cancellationToken = default);
        // Services booked on these appointments, with their service and variant
        Task<List<AppointmentServiceItem>> GetServiceItemsAsync(IReadOnlyCollection<long> appointmentIds, CancellationToken cancellationToken = default);
        // Marks a waiting (or skipped) entry as called, by staffId when given; false when someone else called it first
        Task<bool> TryMarkCalledAsync(long id, int? roomId, int? staffId, DateTimeOffset calledAt, CancellationToken cancellationToken = default);
        // Sets the priority (and why) of an entry still waiting (WAITING or SKIPPED); false when it was called meanwhile
        Task<bool> TryUpdatePriorityAsync(long id, int priority, string? reason, CancellationToken cancellationToken = default);
        // The visit keeps the priority of its examination entry, so the waiting list orders it the same way
        Task UpdateAppointmentPriorityAsync(long appointmentId, int priority, string? reason, DateTimeOffset at, CancellationToken cancellationToken = default);
        // "Có mặt": a called patient is in the room; false when the entry is no longer in the called state. With clockAt,
        // the examination clock starts then, the first time only (back from imaging it waits for "Tiếp tục khám")
        Task<bool> TryMarkAttendedAsync(long id, DateTimeOffset? clockAt = null, CancellationToken cancellationToken = default);
        // A called patient who is not there: SKIPPED behind the others (missed calls + 1), or NO_SHOW when noShow;
        // false when the entry is no longer in the called state
        Task<bool> TryMoveBackAsync(long id, bool noShow, DateTimeOffset at, CancellationToken cancellationToken = default);
        // The patient is taken in; false when the entry is no longer open (or paused at imaging)
        // Records the numbers a call passed over on these entries
        Task SetCalledAheadOfAsync(IReadOnlyCollection<long> ids, string numbers, CancellationToken cancellationToken = default);
        Task<bool> TryMarkStartedAsync(long id, DateTimeOffset startedAt, CancellationToken cancellationToken = default);
        // A patient not examined yet who never came when called: the visit becomes NO_SHOW. False when the visit is no
        // longer only checked in (examined, or closed by someone else)
        Task<bool> TryMarkAppointmentNoShowAsync(long appointmentId, DateTimeOffset at, CancellationToken cancellationToken = default);
        // True unless the doctor has started a shift of that day and not ended it yet
        Task<bool> IsOffDutyAsync(int staffId, DateOnly date, CancellationToken cancellationToken = default);
        // Room of the staff member's shift that day: the shift worked now first, else the earliest one with a room
        Task<Room?> GetShiftRoomAsync(int staffId, DateOnly date, CancellationToken cancellationToken = default);
        // The active room of that type when the clinic has only one (null when none or several)
        Task<Room?> GetOnlyRoomOfTypeAsync(string roomType, CancellationToken cancellationToken = default);
        Task<int?> GetStaffProfileIdByUserIdAsync(string userId, CancellationToken cancellationToken = default);
        Task UpdateAsync(QueueEntry entry, CancellationToken cancellationToken = default);
        // Stops tracking an entry whose row was already updated in the database, so a later save leaves it alone
        void Detach(QueueEntry entry);
        // Value of a SystemConfigurations key, null when the key is missing
        // Visits among these with an X-ray already taken (the patient comes back from the imaging room)
        Task<HashSet<long>> GetAppointmentsWithImagingTakenAsync(IReadOnlyCollection<long> appointmentIds, CancellationToken cancellationToken = default);

        Task<string?> GetConfigValueAsync(string configKey, CancellationToken cancellationToken = default);
    }
}
