using OZE.Domain.Entities;

namespace OZE.Application.Interfaces
{
    public interface IRoomUnitRepository
    {
        Task<List<RoomUnit>> GetByRoomIdAsync(int roomId, CancellationToken cancellationToken = default);
        Task<RoomUnit?> GetByIdAsync(int roomId, int unitId, CancellationToken cancellationToken = default);
        Task<RoomUnit?> GetByIdAsync(int unitId, CancellationToken cancellationToken = default);
        Task<bool> IsCodeInUseAsync(string code, int? excludeUnitId = null, CancellationToken cancellationToken = default);
        Task<bool> IsUnitInUseAsync(int unitId, CancellationToken cancellationToken = default);
        Task<bool> HasQueueHistoryAsync(int unitId, CancellationToken cancellationToken = default);
        Task<int> CountActiveAsync(int roomId, CancellationToken cancellationToken = default);
        Task<Dictionary<int, int>> CountActiveByRoomIdsAsync(IEnumerable<int> roomIds, CancellationToken cancellationToken = default);
        // Unit ids currently occupied (CALLED or IN_PROGRESS) among the given set
        Task<HashSet<int>> GetOccupiedUnitIdsAsync(IEnumerable<int> unitIds, CancellationToken cancellationToken = default);
        Task<Dictionary<int, int>> CountOccupiedByRoomIdsAsync(IEnumerable<int> roomIds, CancellationToken cancellationToken = default);
        Task<bool> HasUnitsOfKindAsync(int roomId, string unitKind, CancellationToken cancellationToken = default);
        // First free Active unit in the room (null when none)
        Task<RoomUnit?> FindFirstFreeActiveAsync(int roomId, CancellationToken cancellationToken = default);
        Task AddAsync(RoomUnit unit, CancellationToken cancellationToken = default);
        Task AddRangeAsync(IEnumerable<RoomUnit> units, CancellationToken cancellationToken = default);
        void Remove(RoomUnit unit);
        Task SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
