using Microsoft.AspNetCore.Identity;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Helpers;
using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    // Patient accounts for the clinic manager: list, view, lock and unlock. Locking only stops the sign-in (the same
    // LockoutEnd = MaxValue as a locked staff account); appointments, records and invoices are kept, and reception still
    // serves the patient and the dependents at the desk.
    public class PatientAccountService : IPatientAccountService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IPatientAccountRepository _repository;
        private readonly IUserRefreshTokenRepository _refreshTokenRepository;
        private readonly IAuditLogService _auditLogService;

        public PatientAccountService(
            UserManager<ApplicationUser> userManager,
            IPatientAccountRepository repository,
            IUserRefreshTokenRepository refreshTokenRepository,
            IAuditLogService auditLogService)
        {
            _userManager = userManager;
            _repository = repository;
            _refreshTokenRepository = refreshTokenRepository;
            _auditLogService = auditLogService;
        }

        private static DateOnly Today => DateOnly.FromDateTime(ClinicClock.Today);

        public Task<PagedResult<PatientAccountResponse>> GetPageAsync(PatientAccountQueryRequest query) =>
            _repository.GetPageAsync(query, Today);

        public async Task<PatientAccountDetailResponse> GetDetailAsync(string userId)
        {
            var account = await _repository.GetDetailAsync(userId, Today);
            ConditionGuard.Ensure<NotFoundException>(account != null, ErrorConstants.PatientAccountMessage.NotFound);
            return account!;
        }

        public async Task<PatientAccountDetailResponse> DeactivateAsync(string userId)
        {
            var user = await GetUserAsync(userId);
            ConditionGuard.Ensure(user.LockoutEnd != DateTimeOffset.MaxValue, ErrorConstants.PatientAccountMessage.AlreadyInactive);

            user.LockoutEnabled = true;
            user.LockoutEnd = DateTimeOffset.MaxValue;
            // The access tokens already handed out end now too
            user.SecurityStamp = Guid.NewGuid().ToString();
            // Refresh does not check the lockout, so the sessions on every device are ended here.
            await _refreshTokenRepository.RevokeUserTokensAsync(user.Id);
            await SaveAsync(user);

            await _auditLogService.LogAsync(AuditConstants.PatientAccountDeactivated, AuditConstants.UserAccountEntity, user.Id,
                new { IsActive = true }, new { IsActive = false });
            return await GetDetailAsync(userId);
        }

        public async Task<PatientAccountDetailResponse> ActivateAsync(string userId)
        {
            var user = await GetUserAsync(userId);
            ConditionGuard.Ensure(user.LockoutEnd == DateTimeOffset.MaxValue, ErrorConstants.PatientAccountMessage.AlreadyActive);

            user.LockoutEnd = null;
            user.AccessFailedCount = 0;
            await SaveAsync(user);

            await _auditLogService.LogAsync(AuditConstants.PatientAccountActivated, AuditConstants.UserAccountEntity, user.Id,
                new { IsActive = false }, new { IsActive = true });
            return await GetDetailAsync(userId);
        }

        // Only a finished patient sign-up counts: staff accounts and sign-ups still waiting for their OTP are not found.
        private async Task<ApplicationUser> GetUserAsync(string userId)
        {
            var isPatient = await _repository.IsPatientAccountAsync(userId);
            var user = isPatient ? await _userManager.FindByIdAsync(userId) : null;
            ConditionGuard.Ensure<NotFoundException>(user != null, ErrorConstants.PatientAccountMessage.NotFound);
            return user!;
        }

        private async Task SaveAsync(ApplicationUser user)
        {
            var result = await _userManager.UpdateAsync(user);
            ConditionGuard.Ensure(result.Succeeded,
                result.Errors.FirstOrDefault()?.Description ?? ErrorConstants.PatientAccountMessage.UpdateFailed);
        }
    }
}
