using Microsoft.EntityFrameworkCore;
using OZE.Application.Interfaces;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;

namespace OZE.Persistence.Repositories
{
    public class MinorSurgeryRepository : IMinorSurgeryRepository
    {
        private readonly AppIdentityDbContext _context;

        public MinorSurgeryRepository(AppIdentityDbContext context)
        {
            _context = context;
        }

        public Task<QueueEntry?> GetTrackedEntryAsync(long queueEntryId, CancellationToken cancellationToken = default)
        {
            return _context.QueueEntries
                .Include(x => x.Appointment)
                    .ThenInclude(x => x.Examination)
                .Include(x => x.Appointment)
                    .ThenInclude(x => x.Patient)
                .FirstOrDefaultAsync(x => x.Id == queueEntryId, cancellationToken);
        }

        public Task<List<MinorSurgeryProcedure>> GetTrackedProceduresAsync(long queueEntryId, CancellationToken cancellationToken = default)
        {
            return _context.MinorSurgeryProcedures
                .Where(x => x.QueueEntryId == queueEntryId)
                .OrderBy(x => x.SortOrder)
                .ThenBy(x => x.Id)
                .ToListAsync(cancellationToken);
        }

        public Task AddProceduresAsync(IEnumerable<MinorSurgeryProcedure> procedures, CancellationToken cancellationToken = default)
        {
            return _context.MinorSurgeryProcedures.AddRangeAsync(procedures, cancellationToken);
        }

        public void RemoveProcedures(IEnumerable<MinorSurgeryProcedure> procedures)
        {
            _context.MinorSurgeryProcedures.RemoveRange(procedures);
        }

        public Task<int?> GetStaffProfileIdByUserIdAsync(string userId, CancellationToken cancellationToken = default)
        {
            return _context.StaffProfiles
                .AsNoTracking()
                .Where(x => x.UserId == userId)
                .Select(x => (int?)x.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => _context.SaveChangesAsync(cancellationToken);
    }
}
