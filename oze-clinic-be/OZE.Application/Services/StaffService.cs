using Microsoft.AspNetCore.Identity;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    public class StaffService : IStaffService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IStaffRepository _staffRepository;
        private readonly IRegistrationRepository _registrationRepository;
        private readonly IUserRefreshTokenRepository _refreshTokenRepository;

        public StaffService(
            UserManager<ApplicationUser> userManager,
            IStaffRepository staffRepository,
            IRegistrationRepository registrationRepository,
            IUserRefreshTokenRepository refreshTokenRepository)
        {
            _userManager = userManager;
            _staffRepository = staffRepository;
            _registrationRepository = registrationRepository;
            _refreshTokenRepository = refreshTokenRepository;
        }

        public async Task<List<StaffResponse>> GetStaffListAsync(StaffQueryRequest query)
        {
            return await _staffRepository.GetAllAsync(query);
        }

        public async Task<StaffResponse> GetStaffAsync(string userId)
        {
            var (user, staff, role) = await GetExistingStaffAsync(userId);
            return ToResponse(user, staff, role);
        }

        public async Task<StaffResponse> CreateStaffAsync(CreateStaffRequest request)
        {
            ConditionGuard.Ensure(PhoneNumberHelper.TryNormalize(request.PhoneNumber, out var phoneNumber), ErrorConstants.AuthMessage.InvalidPhone);
            var (specialization, licenseNumber) = GetDoctorInfo(request);

            var email = request.Email.Trim();
            await EnsureUniqueAsync(email, PhoneNumberHelper.GetLookupVariants(phoneNumber), licenseNumber, null, 0);

            var now = ClinicClock.UtcNow;
            var staff = new StaffProfile
            {
                FullName = request.FullName.Trim(),
                PhoneNumber = phoneNumber,
                Specialization = specialization,
                LicenseNumber = licenseNumber,
                IsActive = true,
                CreatedAt = now
            };
            ApplyWebsiteProfile(staff, request);
            // Staff members sign in with their email.
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid().ToString(),
                UserName = email,
                Email = email,
                PhoneNumber = phoneNumber,
                CreatedAt = now,
                StaffProfile = staff
            };

            var password = PasswordHelper.GenerateTemporaryPassword();
            var result = await _registrationRepository.ExecuteInTransactionAsync(
                () => CreateAccountAsync(user, request.Role, password),
                created => created.Succeeded);
            ConditionGuard.Ensure(result.Succeeded,
                result.Errors.FirstOrDefault()?.Description ?? ErrorConstants.StaffMessage.CreateFailed);

            var response = ToResponse(user, staff, request.Role);
            response.TemporaryPassword = password;
            return response;
        }

        public async Task<StaffResponse> UpdateStaffAsync(string userId, UpdateStaffRequest request, string managerId)
        {
            var (user, staff, currentRole) = await GetExistingStaffAsync(userId);

            ConditionGuard.Ensure(PhoneNumberHelper.TryNormalize(request.PhoneNumber, out var phoneNumber), ErrorConstants.AuthMessage.InvalidPhone);
            // A manager who changes their own role could leave the clinic without any Clinic Manager.
            ConditionGuard.ThrowIf(userId == managerId && request.Role != currentRole, ErrorConstants.StaffMessage.CannotChangeOwnRole);
            if (request.Role != currentRole)
            {
                await EnsureCanLeaveRoleAsync(staff, currentRole);
            }
            var (specialization, licenseNumber) = GetDoctorInfo(request);

            var email = request.Email.Trim();
            var phoneVariants = PhoneNumberHelper.GetLookupVariants(phoneNumber);
            await EnsureUniqueAsync(email, phoneVariants, licenseNumber, user.Id, staff.Id);

            var emailChanged = !string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase);
            var phoneChanged = user.PhoneNumber == null || !phoneVariants.Contains(user.PhoneNumber);

            // The user name is the email or the phone number the account was created with.
            if (emailChanged && string.Equals(user.UserName, user.Email, StringComparison.OrdinalIgnoreCase))
            {
                user.UserName = email;
            }
            if (phoneChanged && user.PhoneNumber != null && user.UserName == user.PhoneNumber)
            {
                user.UserName = phoneNumber;
            }

            // A contact entered by the manager has not been verified by the staff member.
            if (emailChanged)
            {
                user.Email = email;
                user.EmailConfirmed = false;
            }
            if (phoneChanged)
            {
                user.PhoneNumber = phoneNumber;
                user.PhoneNumberConfirmed = false;
            }
            // A new role means new rights: the access tokens issued with the old ones end now
            if (emailChanged || phoneChanged || request.Role != currentRole)
            {
                user.SecurityStamp = Guid.NewGuid().ToString();
            }

            staff.FullName = request.FullName.Trim();
            staff.PhoneNumber = phoneNumber;
            staff.Specialization = specialization;
            staff.LicenseNumber = licenseNumber;
            ApplyWebsiteProfile(staff, request);
            staff.UpdatedAt = ClinicClock.UtcNow;

            var result = await _registrationRepository.ExecuteInTransactionAsync(
                () => SaveStaffAsync(user, currentRole, request.Role),
                saved => saved.Succeeded);
            ConditionGuard.Ensure(result.Succeeded,
                result.Errors.FirstOrDefault()?.Description ?? ErrorConstants.StaffMessage.UpdateFailed);

            return ToResponse(user, staff, request.Role);
        }

        public async Task<StaffResponse> DeactivateStaffAsync(string userId, string managerId)
        {
            var (user, staff, role) = await GetExistingStaffAsync(userId);
            ConditionGuard.ThrowIf(userId == managerId, ErrorConstants.StaffMessage.CannotDeactivateSelf);
            ConditionGuard.Ensure(staff.IsActive, ErrorConstants.StaffMessage.AlreadyInactive);
            await EnsureCanLeaveRoleAsync(staff, role);

            // BR-088: the account is locked instead of deleted, so the staff member cannot log in.
            staff.IsActive = false;
            staff.UpdatedAt = ClinicClock.UtcNow;
            user.LockoutEnabled = true;
            user.LockoutEnd = DateTimeOffset.MaxValue;
            // The access tokens already handed out end now too
            user.SecurityStamp = Guid.NewGuid().ToString();
            // Refresh does not check the lockout, so the sessions on every device are ended here.
            await _refreshTokenRepository.RevokeUserTokensAsync(user.Id);

            // Saves the account, its staff profile and the revoked tokens in one SaveChanges call (shared DbContext).
            var result = await _userManager.UpdateAsync(user);
            ConditionGuard.Ensure(result.Succeeded,
                result.Errors.FirstOrDefault()?.Description ?? ErrorConstants.StaffMessage.UpdateFailed);

            return ToResponse(user, staff, role);
        }

        // Taking someone out of a role must not leave planned work without a person, or the clinic without a manager
        private async Task EnsureCanLeaveRoleAsync(StaffProfile staff, string? role)
        {
            var hasWork = await _staffRepository.HasUpcomingWorkAsync(staff.Id, DateOnly.FromDateTime(ClinicClock.Today), TimeOnly.FromDateTime(ClinicClock.Now));
            ConditionGuard.ThrowIf(hasWork, ErrorConstants.StaffMessage.HasUpcomingWork);
            if (role == RoleConstants.ClinicManagerRole)
            {
                var managers = await _staffRepository.CountActiveStaffInRoleAsync(RoleConstants.ClinicManagerRole);
                ConditionGuard.ThrowIf(managers <= 1, ErrorConstants.StaffMessage.LastManager);
            }
        }

        public async Task<StaffResponse> ActivateStaffAsync(string userId)
        {
            var (user, staff, role) = await GetExistingStaffAsync(userId);
            ConditionGuard.Ensure(!staff.IsActive, ErrorConstants.StaffMessage.AlreadyActive);

            staff.IsActive = true;
            staff.UpdatedAt = ClinicClock.UtcNow;
            user.LockoutEnd = null;
            user.AccessFailedCount = 0;

            var result = await _userManager.UpdateAsync(user);
            ConditionGuard.Ensure(result.Succeeded,
                result.Errors.FirstOrDefault()?.Description ?? ErrorConstants.StaffMessage.UpdateFailed);

            return ToResponse(user, staff, role);
        }

        // The account, its staff profile and its role are created in one transaction.
        // Temporary password is not emailed; the staff member sets a password via SMS OTP (forgot password).
        private async Task<IdentityResult> CreateAccountAsync(ApplicationUser user, string role, string password)
        {
            var result = await _userManager.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                return result;
            }

            return await _userManager.AddToRoleAsync(user, role);
        }

        // Photo, introduction and certificates shown on the public website: only kept for doctors.
        // Certificates are stored one per line.
        private static void ApplyWebsiteProfile(StaffProfile staff, UpdateStaffRequest request)
        {
            if (request.Role != RoleConstants.DoctorRole)
            {
                staff.ImageUrl = null;
                staff.Introduction = null;
                staff.Certificates = null;
                return;
            }

            var certificates = (request.Certificates ?? new List<string>())
                .Select(line => line.Replace('\n', ' ').Replace('\r', ' ').Trim())
                .Where(line => line.Length > 0)
                .ToList();
            var joined = certificates.Count == 0 ? null : string.Join('\n', certificates);
            ConditionGuard.ThrowIf(joined != null && joined.Length > 2000, ErrorConstants.StaffMessage.CertificatesInvalid);

            staff.ImageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim();
            staff.Introduction = string.IsNullOrWhiteSpace(request.Introduction) ? null : request.Introduction.Trim();
            staff.Certificates = joined;
        }

        // Specialization and license number are only kept for doctors.
        private static (string? Specialization, string? LicenseNumber) GetDoctorInfo(UpdateStaffRequest request)
        {
            if (request.Role != RoleConstants.DoctorRole)
            {
                return (null, null);
            }

            var specialization = string.IsNullOrWhiteSpace(request.Specialization) ? null : request.Specialization.Trim();
            var licenseNumber = string.IsNullOrWhiteSpace(request.LicenseNumber) ? null : request.LicenseNumber.Trim();
            // BR-088: a Doctor must have a license number.
            ConditionGuard.ThrowIf(licenseNumber == null, ErrorConstants.StaffMessage.LicenseNumberRequired);

            return (specialization, licenseNumber);
        }

        // BR-004: phone numbers and emails must be unique. License numbers are unique as well.
        // userId and staffId belong to the staff member being updated; they are null and 0 when a staff member is created.
        private async Task EnsureUniqueAsync(string email, string[] phoneVariants, string? licenseNumber, string? userId, int staffId)
        {
            var emailOwner = await _userManager.FindByEmailAsync(email);
            ConditionGuard.ThrowIf(emailOwner != null && emailOwner.Id != userId, ErrorConstants.AuthMessage.EmailExist);

            var phoneOwner = await _registrationRepository.FindUserByPhoneAsync(phoneVariants);
            ConditionGuard.ThrowIf(phoneOwner != null && phoneOwner.Id != userId, ErrorConstants.StaffMessage.PhoneExist);

            ConditionGuard.ThrowIf(licenseNumber != null && await _staffRepository.IsLicenseNumberInUseAsync(licenseNumber, staffId),
                ErrorConstants.StaffMessage.LicenseNumberExist);
        }

        // The account, its staff profile and its role are saved in one transaction.
        private async Task<IdentityResult> SaveStaffAsync(ApplicationUser user, string? currentRole, string newRole)
        {
            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded || currentRole == newRole)
            {
                return result;
            }

            // Each user has exactly one role (IX_AspNetUserRoles_UserId_Unique), so the old role is removed first.
            if (currentRole != null)
            {
                result = await _userManager.RemoveFromRoleAsync(user, currentRole);
                if (!result.Succeeded)
                {
                    return result;
                }
            }

            return await _userManager.AddToRoleAsync(user, newRole);
        }

        private async Task<(ApplicationUser User, StaffProfile Staff, string? Role)> GetExistingStaffAsync(string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            var staff = user == null ? null : await _staffRepository.GetByUserIdAsync(userId);
            ConditionGuard.Ensure<NotFoundException>(staff != null, ErrorConstants.StaffMessage.StaffNotFound);

            var roles = await _userManager.GetRolesAsync(user!);
            ConditionGuard.Ensure<NotFoundException>(!roles.Contains(RoleConstants.PatientRole), ErrorConstants.StaffMessage.StaffNotFound);

            return (user!, staff!, roles.FirstOrDefault());
        }

        private static StaffResponse ToResponse(ApplicationUser user, StaffProfile staff, string? role)
        {
            return new StaffResponse
            {
                UserId = user.Id,
                FullName = staff.FullName,
                Email = user.Email,
                PhoneNumber = user.PhoneNumber ?? staff.PhoneNumber,
                DateOfBirth = staff.DateOfBirth,
                Gender = staff.Gender,
                Role = role,
                Specialization = staff.Specialization,
                LicenseNumber = staff.LicenseNumber,
                ImageUrl = staff.ImageUrl,
                Introduction = staff.Introduction,
                CertificatesText = staff.Certificates,
                HireDate = staff.HireDate,
                IsActive = staff.IsActive,
                UpdatedAt = staff.UpdatedAt
            };
        }
    }
}
