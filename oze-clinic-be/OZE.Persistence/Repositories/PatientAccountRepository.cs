using Microsoft.EntityFrameworkCore;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Persistence.DbContexts;

namespace OZE.Persistence.Repositories
{
    public class PatientAccountRepository : IPatientAccountRepository
    {
        private const int MaxPageSize = 50;
        private const string GoogleLoginProvider = "Google";
        private readonly AppIdentityDbContext _context;

        public PatientAccountRepository(AppIdentityDbContext context)
        {
            _context = context;
        }

        // Accounts in the Patient role, without the sign-ups still waiting for their OTP (locked, nothing confirmed yet):
        // those are not accounts yet, and activating one would skip the phone check.
        private IQueryable<OZE.Domain.Entities.ApplicationUser> PatientUsers()
        {
            var patientRoleId = _context.Roles.Where(r => r.Name == RoleConstants.PatientRole).Select(r => r.Id);
            return _context.Users.AsNoTracking()
                .Where(u => _context.UserRoles.Any(ur => ur.UserId == u.Id && patientRoleId.Contains(ur.RoleId)))
                .Where(u => u.PhoneNumberConfirmed || u.EmailConfirmed || u.LockoutEnd != DateTimeOffset.MaxValue);
        }

        private IQueryable<PatientAccountResponse> Project(IQueryable<OZE.Domain.Entities.ApplicationUser> users, DateOnly today)
        {
            return from user in users
                   let patient = _context.Patients.FirstOrDefault(p => p.UserId == user.Id && p.DeletedAt == null)
                   select new PatientAccountResponse
                   {
                       UserId = user.Id,
                       PatientId = patient != null ? patient.Id : null,
                       PatientCode = patient != null ? patient.PatientCode : null,
                       FullName = patient != null ? patient.FullName : (user.UserName ?? string.Empty),
                       PhoneNumber = user.PhoneNumber ?? (patient != null ? patient.PhoneNumber : null),
                       Email = user.Email,
                       PhoneNumberConfirmed = user.PhoneNumberConfirmed,
                       UsesGoogle = _context.UserLogins.Any(l => l.UserId == user.Id && l.LoginProvider == GoogleLoginProvider),
                       IsActive = user.LockoutEnd != DateTimeOffset.MaxValue,
                       CreatedAt = user.CreatedAt,
                       DependentCount = _context.Patients.Count(p => p.ManagedByUserId == user.Id && p.DeletedAt == null),
                       UpcomingAppointmentCount = _context.Appointments.Count(a => a.AppointmentDate >= today
                           && AppointmentConstants.UnfinishedStatuses.Contains(a.Status)
                           && _context.Patients.Any(p => p.Id == a.PatientId && p.DeletedAt == null
                               && (p.UserId == user.Id || p.ManagedByUserId == user.Id)))
                   };
        }

        public async Task<PagedResult<PatientAccountResponse>> GetPageAsync(PatientAccountQueryRequest query, DateOnly today)
        {
            var accounts = Project(PatientUsers(), today);

            if (!string.IsNullOrWhiteSpace(query.Keyword))
            {
                var keyword = query.Keyword.Trim();
                // Phone numbers are stored as +84..., while the manager usually types them starting with 0.
                var phoneKeyword = keyword.StartsWith('0') ? "+84" + keyword[1..] : keyword;
                accounts = accounts.Where(x => x.FullName.Contains(keyword)
                    || (x.PatientCode != null && x.PatientCode.Contains(keyword))
                    || (x.Email != null && x.Email.Contains(keyword))
                    || (x.PhoneNumber != null && (x.PhoneNumber.Contains(keyword) || x.PhoneNumber.Contains(phoneKeyword))));
            }

            if (query.IsActive.HasValue)
            {
                accounts = accounts.Where(x => x.IsActive == query.IsActive.Value);
            }

            var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
            var total = await accounts.CountAsync();
            var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
            var page = Math.Clamp(query.Page, 1, totalPages);
            var items = await accounts
                .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.UserId)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .ToListAsync();
            return new PagedResult<PatientAccountResponse>(items, total, page, pageSize);
        }

        public async Task<PatientAccountDetailResponse?> GetDetailAsync(string userId, DateOnly today)
        {
            var account = await Project(PatientUsers().Where(u => u.Id == userId), today).FirstOrDefaultAsync();
            if (account == null) return null;

            var patient = account.PatientId.HasValue
                ? await _context.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == account.PatientId.Value)
                : null;
            var dependents = await _context.Patients.AsNoTracking()
                .Where(p => p.ManagedByUserId == userId && p.DeletedAt == null)
                .OrderBy(p => p.FullName)
                .Select(p => new PatientAccountDependentResponse
                {
                    PatientId = p.Id,
                    PatientCode = p.PatientCode,
                    FullName = p.FullName,
                    Relationship = p.Relationship,
                    DateOfBirth = p.DateOfBirth,
                    Gender = p.Gender
                })
                .ToListAsync();

            return new PatientAccountDetailResponse
            {
                UserId = account.UserId,
                PatientId = account.PatientId,
                PatientCode = account.PatientCode,
                FullName = account.FullName,
                PhoneNumber = account.PhoneNumber,
                Email = account.Email,
                PhoneNumberConfirmed = account.PhoneNumberConfirmed,
                UsesGoogle = account.UsesGoogle,
                IsActive = account.IsActive,
                CreatedAt = account.CreatedAt,
                DependentCount = account.DependentCount,
                UpcomingAppointmentCount = account.UpcomingAppointmentCount,
                DateOfBirth = patient?.DateOfBirth,
                Gender = patient?.Gender,
                Address = patient?.Address,
                Dependents = dependents
            };
        }

        public Task<bool> IsPatientAccountAsync(string userId) => PatientUsers().AnyAsync(u => u.Id == userId);
    }
}
