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
        // Entries of today still on the board. Patients who were called and not there come after everyone who was not
        // (the more times, the later); inside each group the highest priority goes first, then the queue number.
        // The examination queue is ordered again by QueueService with the waiting-list order (WaitingOrder).
        // A room also shows the entries not yet assigned to any room.
        Task<List<QueueEntry>> GetActiveEntriesAsync(string? queueType, int? roomId, int? assignedStaffId, CancellationToken cancellationToken = default);
        // Entries of this type finished today for one staff member, latest first
        Task<List<QueueEntry>> GetCompletedTodayAsync(string queueType, int assignedStaffId, CancellationToken cancellationToken = default);
        // Services booked on these appointments, with their service and variant
        Task<List<AppointmentServiceItem>> GetServiceItemsAsync(IReadOnlyCollection<long> appointmentIds, CancellationToken cancellationToken = default);
        // Marks a waiting entry as called; false when someone else called it first
        Task<bool> TryMarkCalledAsync(long id, int? roomId, int? roomUnitId, DateTimeOffset calledAt, CancellationToken cancellationToken = default);
        // A called patient who is not there goes back to waiting behind the others; false when the entry is no longer in the called state
        Task<bool> TryMoveBackAsync(long id, CancellationToken cancellationToken = default);
        // True unless the doctor has started a shift of that day and not ended it yet
        Task<bool> IsOffDutyAsync(int staffId, DateOnly date, CancellationToken cancellationToken = default);
        Task<int?> GetStaffProfileIdByUserIdAsync(string userId, CancellationToken cancellationToken = default);
        Task UpdateAsync(QueueEntry entry, CancellationToken cancellationToken = default);
        // Stops tracking an entry whose row was already updated in the database, so a later save leaves it alone
        void Detach(QueueEntry entry);
        // Value of a SystemConfigurations key, null when the key is missing
        // Visits with an imaging order waiting to be paid at the desk (the patient is away from the doctor's room)
        // Visits among these with an X-ray already taken (the patient comes back from the imaging room)
        Task<HashSet<long>> GetAppointmentsWithImagingTakenAsync(IReadOnlyCollection<long> appointmentIds, CancellationToken cancellationToken = default);

        Task<HashSet<long>> GetAppointmentsAwaitingImagingPaymentAsync(CancellationToken cancellationToken = default);
        Task<string?> GetConfigValueAsync(string configKey, CancellationToken cancellationToken = default);
    }
}
