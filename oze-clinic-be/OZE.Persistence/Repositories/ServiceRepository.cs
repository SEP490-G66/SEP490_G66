using Microsoft.EntityFrameworkCore;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;

namespace OZE.Persistence.Repositories
{
    public class ServiceRepository : IServiceRepository
    {
        private readonly AppIdentityDbContext _context;

        public ServiceRepository(AppIdentityDbContext context)
        {
            _context = context;
        }

        public async Task<Service?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return await GetByIdAsync(id, asNoTracking: false, cancellationToken);
        }

        public async Task<Service?> GetByIdAsync(int id, bool asNoTracking, CancellationToken cancellationToken = default)
        {
            var query = asNoTracking ? _context.Services.AsNoTracking() : _context.Services;
            return await query.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        }

        public async Task<List<Service>> GetByIdsAsync(IEnumerable<int> ids, CancellationToken cancellationToken = default)
        {
            var idList = ids.Distinct().ToList();
            return await _context.Services.AsNoTracking()
                .Include(s => s.Variants)
                .Where(s => idList.Contains(s.Id))
                .ToListAsync(cancellationToken);
        }

        public async Task<bool> HasOpenAppointmentsAsync(int serviceId, DateOnly today, CancellationToken cancellationToken = default)
        {
            return await _context.AppointmentServiceItems.AnyAsync(x => x.ServiceId == serviceId
                && x.Appointment.AppointmentDate >= today
                && AppointmentConstants.UnfinishedStatuses.Contains(x.Appointment.Status), cancellationToken);
        }

        public async Task<List<ServiceUpcomingAppointment>> GetUpcomingAppointmentsAsync(int serviceId, DateOnly today, CancellationToken cancellationToken = default)
        {
            var statuses = AppointmentConstants.ServiceDeactivationAffectedStatuses;
            return await _context.Appointments.AsNoTracking()
                .Where(a => a.AppointmentDate >= today
                    && statuses.Contains(a.Status)
                    && a.ServiceItems.Any(i => i.ServiceId == serviceId))
                .OrderBy(a => a.AppointmentDate).ThenBy(a => a.TimeSlotStart)
                .Select(a => new ServiceUpcomingAppointment(a.Id, a.PatientId, a.AppointmentDate, a.TimeSlotStart))
                .ToListAsync(cancellationToken);
        }

        public async Task<Service?> GetByCodeAsync(string serviceCode, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(serviceCode))
            {
                return null;
            }

            var normalizedCode = serviceCode.Trim().ToUpperInvariant();
            return await _context.Services.AsNoTracking().FirstOrDefaultAsync(
                s => s.ServiceCode == normalizedCode,
                cancellationToken);
        }

        public async Task<bool> ExistsByCodeAsync(string serviceCode, int? excludeId = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(serviceCode))
            {
                return false;
            }

            var normalizedCode = serviceCode.Trim().ToUpperInvariant();
            var query = _context.Services.AsNoTracking().AsQueryable();
            if (excludeId.HasValue)
            {
                query = query.Where(s => s.Id != excludeId.Value);
            }

            return await query.AnyAsync(
                s => s.ServiceCode == normalizedCode,
                cancellationToken);
        }

        public async Task<bool> ExistsByNameAsync(string serviceName, int? excludeId = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(serviceName))
            {
                return false;
            }

            var normalizedName = serviceName.Trim().ToLower();
            var query = _context.Services.AsNoTracking().AsQueryable();
            if (excludeId.HasValue)
            {
                query = query.Where(s => s.Id != excludeId.Value);
            }

            return await query.AnyAsync(
                s => s.ServiceName.ToLower() == normalizedName,
                cancellationToken);
        }

        public async Task<PagedResult<Service>> GetAllAsync(ServiceQueryParameters parameters, CancellationToken cancellationToken = default)
        {
            var query = _context.Services.AsNoTracking().Where(s => !s.IsArchived);

            if (!string.IsNullOrWhiteSpace(parameters.SearchKeyword))
            {
                var keyword = parameters.SearchKeyword.Trim();
                query = query.Where(s => s.ServiceName.Contains(keyword) || s.ServiceCode.Contains(keyword));
            }

            if (parameters.IsActive.HasValue)
            {
                query = query.Where(s => s.IsActive == parameters.IsActive.Value);
            }

            if (!string.IsNullOrWhiteSpace(parameters.RequiredRoomType))
            {
                var roomType = parameters.RequiredRoomType.Trim();
                query = query.Where(s => s.RequiredRoomType == roomType);
            }

            if (parameters.MinPrice.HasValue)
            {
                query = query.Where(s => s.ReferencePrice >= parameters.MinPrice.Value);
            }

            if (parameters.MaxPrice.HasValue)
            {
                query = query.Where(s => s.ReferencePrice <= parameters.MaxPrice.Value);
            }

            var totalCount = await query.CountAsync(cancellationToken);
            if (totalCount == 0)
            {
                return new PagedResult<Service>(new List<Service>(), 0, parameters.PageNumber, parameters.PageSize);
            }

            query = parameters.SortBy?.Trim().ToLowerInvariant() switch
            {
                "name" => parameters.SortDescending ? query.OrderByDescending(s => s.ServiceName) : query.OrderBy(s => s.ServiceName),
                "code" => parameters.SortDescending ? query.OrderByDescending(s => s.ServiceCode) : query.OrderBy(s => s.ServiceCode),
                "price" => parameters.SortDescending ? query.OrderByDescending(s => s.ReferencePrice) : query.OrderBy(s => s.ReferencePrice),
                "createdat" => parameters.SortDescending ? query.OrderByDescending(s => s.CreatedAt) : query.OrderBy(s => s.CreatedAt),
                _ => parameters.SortDescending ? query.OrderByDescending(s => s.Id) : query.OrderBy(s => s.Id)
            };

            if (parameters.IncludeVariants)
            {
                query = query.Include(s => s.Variants).AsSplitQuery();
            }

            var items = await query
                .Skip((parameters.PageNumber - 1) * parameters.PageSize)
                .Take(parameters.PageSize)
                .ToListAsync(cancellationToken);

            return new PagedResult<Service>(items, totalCount, parameters.PageNumber, parameters.PageSize);
        }

        public Task<bool> ExistsBySlugAsync(string slug, int? excludeId = null, CancellationToken cancellationToken = default)
        {
            return _context.Services.AsNoTracking()
                .AnyAsync(s => s.Slug == slug && (!excludeId.HasValue || s.Id != excludeId.Value), cancellationToken);
        }

        public Task<List<Service>> GetWebsiteServicesAsync(CancellationToken cancellationToken = default)
        {
            return _context.Services
                .AsNoTracking()
                .Include(s => s.Variants)
                .Where(s => s.IsActive && !s.IsArchived && s.ShowOnWebsite && s.Slug != null)
                .OrderBy(s => s.WebsiteOrder ?? int.MaxValue)
                .ThenBy(s => s.ServiceName)
                .ToListAsync(cancellationToken);
        }

        public async Task<IReadOnlyList<Service>> GetActiveServicesAsync(CancellationToken cancellationToken = default)
        {
            return await _context.Services
                .AsNoTracking()
                .Where(s => s.IsActive)
                .OrderBy(s => s.ServiceName)
                .ToListAsync(cancellationToken);
        }

        public async Task<bool> IsServiceInUseAsync(int serviceId, CancellationToken cancellationToken = default)
        {
            var inInvoice = await _context.InvoiceItems.AnyAsync(i => i.ServiceId == serviceId, cancellationToken);
            if (inInvoice) return true;

            var inTreatment = await _context.TreatmentPlanStages.AnyAsync(t => t.ServiceId == serviceId, cancellationToken);
            if (inTreatment) return true;

            var inProcedure = await _context.TreatmentStageProcedures.AnyAsync(p => p.ServiceId == serviceId, cancellationToken);
            if (inProcedure) return true;

            return await _context.AppointmentServiceItems.AnyAsync(a => a.ServiceId == serviceId, cancellationToken);
        }

        public async Task AddAsync(Service service, CancellationToken cancellationToken = default)
        {
            await _context.Services.AddAsync(service, cancellationToken);
        }

        public Task UpdateAsync(Service service, CancellationToken cancellationToken = default)
        {
            if (_context.Entry(service).State == EntityState.Detached)
            {
                _context.Services.Update(service);
            }
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Service service, CancellationToken cancellationToken = default)
        {
            _context.Services.Remove(service);
            return Task.CompletedTask;
        }

        public Task<List<string>> GetServiceCodesAsync(CancellationToken cancellationToken = default)
        {
            return _context.Services.AsNoTracking().Select(s => s.ServiceCode).ToListAsync(cancellationToken);
        }

        public Task<List<ServiceVariant>> GetTrackedVariantsByServiceIdAsync(int serviceId, CancellationToken cancellationToken = default)
        {
            return _context.ServiceVariants.Where(v => v.ServiceId == serviceId).ToListAsync(cancellationToken);
        }

        public async Task<List<ServiceVariant>> GetVariantsByServiceIdAsync(int serviceId, CancellationToken cancellationToken = default)
        {
            return await _context.ServiceVariants
                .AsNoTracking()
                .Where(v => v.ServiceId == serviceId)
                .OrderBy(v => v.DisplayOrder)
                .ThenBy(v => v.Id)
                .ToListAsync(cancellationToken);
        }

        public async Task<ServiceVariant?> GetVariantByIdAsync(int serviceId, int variantId, CancellationToken cancellationToken = default)
        {
            return await _context.ServiceVariants
                .FirstOrDefaultAsync(v => v.Id == variantId && v.ServiceId == serviceId, cancellationToken);
        }

        public async Task<bool> VariantCodeExistsAsync(string variantCode, int? excludeId = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(variantCode))
            {
                return false;
            }

            var normalizedCode = variantCode.Trim().ToUpperInvariant();
            var query = _context.ServiceVariants.AsNoTracking().Where(v => v.VariantCode == normalizedCode);
            if (excludeId.HasValue)
            {
                query = query.Where(v => v.Id != excludeId.Value);
            }

            return await query.AnyAsync(cancellationToken);
        }

        public async Task<bool> VariantHasOpenAppointmentsAsync(int variantId, DateOnly today, CancellationToken cancellationToken = default)
        {
            return await _context.AppointmentServiceItems.AnyAsync(x => x.VariantId == variantId
                && x.Appointment.AppointmentDate >= today
                && AppointmentConstants.UnfinishedStatuses.Contains(x.Appointment.Status), cancellationToken);
        }

        public async Task<bool> IsVariantInUseAsync(int variantId, CancellationToken cancellationToken = default)
        {
            // A procedure recorded with this type keeps it
            if (await _context.TreatmentStageProcedures.AnyAsync(p => p.ServiceVariantId == variantId, cancellationToken)) return true;
            return await _context.AppointmentServiceItems.AnyAsync(a => a.VariantId == variantId, cancellationToken);
        }

        public async Task AddVariantAsync(ServiceVariant variant, CancellationToken cancellationToken = default)
        {
            await _context.ServiceVariants.AddAsync(variant, cancellationToken);
        }

        public Task DeleteVariantAsync(ServiceVariant variant, CancellationToken cancellationToken = default)
        {
            _context.ServiceVariants.Remove(variant);
            return Task.CompletedTask;
        }

        public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
    }
}
