using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;

namespace OZE.Persistence.Repositories
{
    public class RoomUnitRepository : IRoomUnitRepository
    {
        private static readonly string[] OccupyingStatuses = { QueueConstants.Called, QueueConstants.InProgress };

        private readonly AppIdentityDbContext _context;

        public RoomUnitRepository(AppIdentityDbContext context)
        {
            _context = context;
        }

        public Task<List<RoomUnit>> GetByRoomIdAsync(int roomId, CancellationToken cancellationToken = default)
        {
            return _context.RoomUnits
                .Where(x => x.RoomId == roomId)
                .OrderBy(x => x.Code)
                .ToListAsync(cancellationToken);
        }

        public Task<RoomUnit?> GetByIdAsync(int roomId, int unitId, CancellationToken cancellationToken = default)
        {
            return _context.RoomUnits.FirstOrDefaultAsync(x => x.Id == unitId && x.RoomId == roomId, cancellationToken);
        }

        public async Task<RoomUnit?> GetByIdAsync(int unitId, CancellationToken cancellationToken = default)
        {
            return await _context.RoomUnits.FindAsync(new object[] { unitId }, cancellationToken);
        }

        public Task<bool> IsCodeInUseAsync(string code, int? excludeUnitId = null, CancellationToken cancellationToken = default)
        {
            return _context.RoomUnits.AnyAsync(x => x.Code == code && x.Id != excludeUnitId, cancellationToken);
        }

        public Task<bool> IsUnitInUseAsync(int unitId, CancellationToken cancellationToken = default)
        {
            return _context.QueueEntries.AnyAsync(
                x => x.RoomUnitId == unitId && OccupyingStatuses.Contains(x.Status),
                cancellationToken);
        }

        public Task<bool> HasQueueHistoryAsync(int unitId, CancellationToken cancellationToken = default)
        {
            return _context.QueueEntries.AnyAsync(x => x.RoomUnitId == unitId, cancellationToken);
        }

        public Task<int> CountActiveAsync(int roomId, CancellationToken cancellationToken = default)
        {
            return _context.RoomUnits.CountAsync(
                x => x.RoomId == roomId && x.Status == RoomUnitConstants.ActiveStatus,
                cancellationToken);
        }

        public async Task<Dictionary<int, int>> CountActiveByRoomIdsAsync(
            IEnumerable<int> roomIds,
            CancellationToken cancellationToken = default)
        {
            var ids = roomIds.Distinct().ToList();
            if (ids.Count == 0)
            {
                return new Dictionary<int, int>();
            }

            return await _context.RoomUnits
                .AsNoTracking()
                .Where(x => ids.Contains(x.RoomId) && x.Status == RoomUnitConstants.ActiveStatus)
                .GroupBy(x => x.RoomId)
                .Select(g => new { RoomId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.RoomId, x => x.Count, cancellationToken);
        }

        public async Task<HashSet<int>> GetOccupiedUnitIdsAsync(
            IEnumerable<int> unitIds,
            CancellationToken cancellationToken = default)
        {
            var ids = unitIds.Distinct().ToList();
            if (ids.Count == 0)
            {
                return new HashSet<int>();
            }

            var occupied = await _context.QueueEntries
                .AsNoTracking()
                .Where(x => x.RoomUnitId != null && ids.Contains(x.RoomUnitId.Value) && OccupyingStatuses.Contains(x.Status))
                .Select(x => x.RoomUnitId!.Value)
                .Distinct()
                .ToListAsync(cancellationToken);
            return occupied.ToHashSet();
        }

        public async Task<Dictionary<int, int>> CountOccupiedByRoomIdsAsync(
            IEnumerable<int> roomIds,
            CancellationToken cancellationToken = default)
        {
            var ids = roomIds.Distinct().ToList();
            if (ids.Count == 0)
            {
                return new Dictionary<int, int>();
            }

            // Occupied = Active unit with a CALLED/IN_PROGRESS queue entry
            return await _context.RoomUnits
                .AsNoTracking()
                .Where(u => ids.Contains(u.RoomId) && u.Status == RoomUnitConstants.ActiveStatus)
                .Where(u => _context.QueueEntries.Any(q =>
                    q.RoomUnitId == u.Id && OccupyingStatuses.Contains(q.Status)))
                .GroupBy(u => u.RoomId)
                .Select(g => new { RoomId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.RoomId, x => x.Count, cancellationToken);
        }

        public Task<bool> HasUnitsOfKindAsync(int roomId, string unitKind, CancellationToken cancellationToken = default)
        {
            return _context.RoomUnits.AnyAsync(
                x => x.RoomId == roomId && x.UnitKind == unitKind && x.Status != RoomUnitConstants.InactiveStatus,
                cancellationToken);
        }

        public async Task<RoomUnit?> FindFirstFreeActiveAsync(int roomId, CancellationToken cancellationToken = default)
        {
            var active = await _context.RoomUnits
                .Where(x => x.RoomId == roomId && x.Status == RoomUnitConstants.ActiveStatus)
                .OrderBy(x => x.Code)
                .ToListAsync(cancellationToken);
            if (active.Count == 0)
            {
                return null;
            }

            var occupied = await GetOccupiedUnitIdsAsync(active.Select(x => x.Id), cancellationToken);
            return active.FirstOrDefault(x => !occupied.Contains(x.Id));
        }

        public async Task AddAsync(RoomUnit unit, CancellationToken cancellationToken = default)
        {
            await _context.RoomUnits.AddAsync(unit, cancellationToken);
        }

        public async Task AddRangeAsync(IEnumerable<RoomUnit> units, CancellationToken cancellationToken = default)
        {
            await _context.RoomUnits.AddRangeAsync(units, cancellationToken);
        }

        public void Remove(RoomUnit unit)
        {
            _context.RoomUnits.Remove(unit);
        }

        public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (IsDuplicateCode(ex))
            {
                throw new BadRequestException(ErrorConstants.RoomUnitMessage.CodeExist);
            }
        }

        private static bool IsDuplicateCode(DbUpdateException exception)
        {
            return exception.InnerException is SqlException sql
                && (sql.Number == 2601 || sql.Number == 2627)
                && sql.Message.Contains("IX_RoomUnits_Code", StringComparison.OrdinalIgnoreCase);
        }
    }
}
