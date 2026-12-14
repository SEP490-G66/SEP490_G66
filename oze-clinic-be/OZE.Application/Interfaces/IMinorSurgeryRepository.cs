using OZE.Domain.Entities;

namespace OZE.Application.Interfaces
{
    public interface IMinorSurgeryRepository
    {
        // The queue entry with its visit (patient, examination), tracked
        Task<QueueEntry?> GetTrackedEntryAsync(long queueEntryId, CancellationToken cancellationToken = default);
        // Procedures of the minor surgery turn, in their order, tracked
        Task<List<MinorSurgeryProcedure>> GetTrackedProceduresAsync(long queueEntryId, CancellationToken cancellationToken = default);
        Task AddProceduresAsync(IEnumerable<MinorSurgeryProcedure> procedures, CancellationToken cancellationToken = default);
        void RemoveProcedures(IEnumerable<MinorSurgeryProcedure> procedures);
        Task<int?> GetStaffProfileIdByUserIdAsync(string userId, CancellationToken cancellationToken = default);
        Task SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
