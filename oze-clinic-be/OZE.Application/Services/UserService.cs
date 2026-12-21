using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    public class UserService : IUserService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IPatientRepository _patientRepository;
        private readonly IRegistrationRepository _registrationRepository;
        private readonly IPendingProfileUpdateStore _pendingProfileUpdateStore;
        private readonly ISmsSender _smsSender;
        private readonly RegisterOtpSettings _otpSettings;
        private readonly ILogger<UserService> _logger;
        private readonly IOtpSendLimiter? _otpSendLimiter;
        private readonly AuthSmsSenderOptions _smsOptions;
        private readonly IEmailSender? _emailSender;

        public UserService(
            UserManager<ApplicationUser> userManager,
            IPatientRepository patientRepository,
            IRegistrationRepository registrationRepository,
            IPendingProfileUpdateStore pendingProfileUpdateStore,
            ISmsSender smsSender,
            IOptions<RegisterOtpSettings> otpOptions,
            ILogger<UserService> logger,
            IOtpSendLimiter? otpSendLimiter = null,
            IOptions<AuthSmsSenderOptions>? smsOptions = null,
            IEmailSender? emailSender = null)
        {
            _emailSender = emailSender;
            _otpSendLimiter = otpSendLimiter;
            _smsOptions = smsOptions?.Value ?? new AuthSmsSenderOptions();
            _userManager = userManager;
            _patientRepository = patientRepository;
            _registrationRepository = registrationRepository;
            _pendingProfileUpdateStore = pendingProfileUpdateStore;
            _smsSender = smsSender;
            _otpSettings = otpOptions.Value;
            _logger = logger;
        }

        public async Task<ApplicationUser?> GetUserByEmailAsync(string email)
        {
            return await _userManager.FindByEmailAsync(email);
        }

        public async Task<ApplicationUser?> GetUserByIdAsync(string userId)
        {
            return await _userManager.FindByIdAsync(userId);
        }

        public async Task<bool> IsEmailInUseAsync(string email)
        {
            var user = await _userManager.FindByEmailAsync(email);
            return user != null;
        }

        public Task<bool> IsPhoneInUseAsync(string phoneNumber)
        {
            var inUse = _userManager.Users.Any(u => u.PhoneNumber == phoneNumber);
            return Task.FromResult(inUse);
        }

        public async Task<UserProfileResponse?> GetUserProfileAsync(string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
            {
                return null;
            }

            var patient = await _patientRepository.GetByUserIdAsync(userId);
            return await ToProfileResponseAsync(user, patient);
        }

        public string? GetFullName(string userId)
        {
            return _userManager.Users
                .Where(u => u.Id == userId)
                .Select(u => u.StaffProfile != null ? u.StaffProfile.FullName
                           : u.Patient != null ? u.Patient.FullName
                           : null)
                .FirstOrDefault();
        }

        public async Task<ApiResponse<UpdateProfileResponse>> UpdateProfileAsync(string userId, UpdateProfileRequest request, string baseUrl)
        {
            // Empty phone keeps the current account phone later; a non-empty value must be a valid VN mobile.
            string? requestedPhone = null;
            if (!string.IsNullOrWhiteSpace(request.PhoneNumber))
            {
                if (!PhoneNumberHelper.TryNormalize(request.PhoneNumber, out var normalizedPhone))
                {
                    return ApiResponse<UpdateProfileResponse>.FailureResult(ErrorConstants.AuthMessage.InvalidPhone);
                }

                requestedPhone = normalizedPhone;
            }

            // BR-055: the date of birth cannot be in the future. The clinic works in Vietnam time (UTC+7).
            if (request.DateOfBirth is DateOnly dateOfBirth)
            {
                if (dateOfBirth > ClinicClock.TodayDate || dateOfBirth < PatientConstants.EarliestDateOfBirth)
                {
                    return ApiResponse<UpdateProfileResponse>.FailureResult(ErrorConstants.AuthMessage.DateOfBirthInvalid);
                }
                if (!PatientConstants.IsOldEnoughToBook(dateOfBirth, ClinicClock.TodayDate))
                {
                    return ApiResponse<UpdateProfileResponse>.FailureResult(ErrorConstants.PatientMessage.TooYoungToBook);
                }
            }

            if (!PatientConstants.Gender.TryNormalize(request.Gender, out var gender))
            {
                return ApiResponse<UpdateProfileResponse>.FailureResult(ErrorConstants.AuthMessage.GenderInvalid);
            }

            var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
            if (email != null && (email.Length > PatientConstants.Person.EmailMaxLength || !new EmailAddressAttribute().IsValid(email)))
            {
                return ApiResponse<UpdateProfileResponse>.FailureResult(ErrorConstants.AuthMessage.EmailInvalid);
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
            {
                return ApiResponse<UpdateProfileResponse>.FailureResult(ErrorConstants.AuthMessage.UserNotFound);
            }

            var patient = await _patientRepository.GetByUserIdAsync(userId);
            if (patient == null)
            {
                return ApiResponse<UpdateProfileResponse>.FailureResult(ErrorConstants.ProfileMessage.PatientNotLinked);
            }

            var phoneNumber = requestedPhone ?? user.PhoneNumber;

            // Date of birth and gender are required on every profile: a value left out keeps the one on record,
            // but an account without one (signed in with Google) must give it here
            if ((request.DateOfBirth ?? patient.DateOfBirth) == null)
            {
                return ApiResponse<UpdateProfileResponse>.FailureResult(ErrorConstants.AuthMessage.DateOfBirthRequired);
            }
            if ((gender ?? patient.Gender) == null)
            {
                return ApiResponse<UpdateProfileResponse>.FailureResult(ErrorConstants.AuthMessage.GenderRequired);
            }

            // Null DOB/gender in the request keep the values already on the patient (e.g. phone-only OTP).
            var update = new PendingProfileUpdate
            {
                UserId = user.Id,
                SecurityStamp = user.SecurityStamp ?? string.Empty,
                ProfileUpdatedAt = patient.UpdatedAt,
                FullName = request.FullName.Trim(),
                DateOfBirth = request.DateOfBirth ?? patient.DateOfBirth,
                Gender = gender ?? patient.Gender,
                PhoneNumber = phoneNumber ?? string.Empty,
                Email = email,
                Address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim()
            };

            var contactError = await CheckContactsAvailableAsync(user, patient, update);
            if (contactError != null)
            {
                return ApiResponse<UpdateProfileResponse>.FailureResult(contactError);
            }

            if (!IsPhoneChanged(user, update.PhoneNumber))
            {
                var saved = await SaveProfileAsync(user, patient, update, baseUrl);
                return saved.Success
                    ? ApiResponse<UpdateProfileResponse>.SuccessResult(new UpdateProfileResponse
                    {
                        Profile = saved.Data,
                        PendingEmail = saved.Message == ErrorConstants.ProfileMessage.EmailChangeLinkSent ? update.Email : null
                    }, saved.Message)
                    : ApiResponse<UpdateProfileResponse>.FailureResult(saved.Message, saved.Errors);
            }

            // UC-08 step 5.2, BR-006: a new phone number is saved only after the OTP sent to it is verified.
            _otpSendLimiter?.EnsureCanSend(SecurityConstants.OtpPurposeProfile, update.PhoneNumber);
            update.SessionId = Guid.NewGuid().ToString("N");
            var otp = OtpHelper.Generate();
            update.OtpHash = OtpHelper.Hash(update.SessionId, otp);
            if (!await SendPhoneOtpAsync(update, otp))
            {
                return ApiResponse<UpdateProfileResponse>.FailureResult(ErrorConstants.AuthMessage.OtpSendFailed);
            }

            var now = DateTime.UtcNow;
            update.ExpiresAt = now.AddMinutes(OtpExpiresInMinutes);
            update.LastSentAt = now;
            _pendingProfileUpdateStore.Save(update, update.ExpiresAt - now);

            return ApiResponse<UpdateProfileResponse>.SuccessResult(
                new UpdateProfileResponse { OtpRequired = true, OtpSession = ToOtpSessionResponse(update) },
                ErrorConstants.AuthMessage.OtpSentSms);
        }

        public async Task<ApiResponse<UserProfileResponse>> VerifyPhoneOtpAsync(string userId, VerifyOtpRequest request, string baseUrl)
        {
            var update = GetActiveSession(userId, request.SessionId);
            if (update == null)
            {
                return ApiResponse<UserProfileResponse>.FailureResult(ErrorConstants.ProfileMessage.OtpExpired);
            }

            if (update.FailedAttempts >= MaxAttempts)
            {
                _pendingProfileUpdateStore.Remove(update.SessionId);
                return ApiResponse<UserProfileResponse>.FailureResult(ErrorConstants.AuthMessage.InvalidOtp);
            }

            if (!OtpHelper.Matches(update.OtpHash, update.SessionId, request.Otp))
            {
                update.FailedAttempts++;
                if (update.FailedAttempts >= MaxAttempts)
                {
                    _pendingProfileUpdateStore.Remove(update.SessionId);
                }
                else
                {
                    _pendingProfileUpdateStore.Save(update, update.ExpiresAt - DateTime.UtcNow);
                }

                return ApiResponse<UserProfileResponse>.FailureResult(ErrorConstants.AuthMessage.InvalidOtp);
            }

            _pendingProfileUpdateStore.Remove(update.SessionId);

            var user = await _userManager.FindByIdAsync(userId);
            var patient = await _patientRepository.GetByUserIdAsync(userId);
            if (user == null || patient == null || user.SecurityStamp != update.SecurityStamp)
            {
                return ApiResponse<UserProfileResponse>.FailureResult(ErrorConstants.ProfileMessage.OtpExpired);
            }

            // The profile was saved again after the code was sent: applying the older form would undo that save
            if (patient.UpdatedAt != update.ProfileUpdatedAt)
            {
                return ApiResponse<UserProfileResponse>.FailureResult(ErrorConstants.ProfileMessage.ProfileChangedMeanwhile);
            }

            // The phone number or email may have been taken by another account while the OTP was pending.
            var contactError = await CheckContactsAvailableAsync(user, patient, update);
            if (contactError != null)
            {
                return ApiResponse<UserProfileResponse>.FailureResult(contactError);
            }

            return await SaveProfileAsync(user, patient, update, baseUrl);
        }

        public async Task<ApiResponse<RegisterPendingResponse>> ResendPhoneOtpAsync(string userId, ResendOtpRequest request)
        {
            var update = GetActiveSession(userId, request.SessionId);
            if (update == null)
            {
                return ApiResponse<RegisterPendingResponse>.FailureResult(ErrorConstants.ProfileMessage.OtpExpired);
            }

            if (DateTime.UtcNow < update.LastSentAt.AddSeconds(ResendCooldownSeconds))
            {
                return ApiResponse<RegisterPendingResponse>.FailureResult(ErrorConstants.AuthMessage.OtpResendTooSoon);
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null || user.SecurityStamp != update.SecurityStamp)
            {
                _pendingProfileUpdateStore.Remove(update.SessionId);
                return ApiResponse<RegisterPendingResponse>.FailureResult(ErrorConstants.ProfileMessage.OtpExpired);
            }

            _otpSendLimiter?.EnsureCanSend(SecurityConstants.OtpPurposeProfile, update.PhoneNumber);

            // The previous OTP stays valid if the new one cannot be sent.
            var otp = OtpHelper.Generate();
            if (!await SendPhoneOtpAsync(update, otp))
            {
                return ApiResponse<RegisterPendingResponse>.FailureResult(ErrorConstants.AuthMessage.OtpSendFailed);
            }

            var now = DateTime.UtcNow;
            update.OtpHash = OtpHelper.Hash(update.SessionId, otp);
            update.LastSentAt = now;
            update.ExpiresAt = now.AddMinutes(OtpExpiresInMinutes);
            update.FailedAttempts = 0;
            _pendingProfileUpdateStore.Save(update, update.ExpiresAt - now);

            return ApiResponse<RegisterPendingResponse>.SuccessResult(ToOtpSessionResponse(update), ErrorConstants.AuthMessage.OtpSentSms);
        }

        // BR-004, BR-056: a new phone number or email cannot belong to another account or patient record.
        private async Task<string?> CheckContactsAvailableAsync(ApplicationUser user, Patient patient, PendingProfileUpdate update)
        {
            if (IsPhoneChanged(user, update.PhoneNumber))
            {
                var phoneVariants = PhoneNumberHelper.GetLookupVariants(update.PhoneNumber);
                var phoneOwner = await _registrationRepository.FindUserByPhoneAsync(phoneVariants);
                if ((phoneOwner != null && phoneOwner.Id != user.Id)
                    || await _patientRepository.IsPhoneInUseAsync(phoneVariants, patient.Id))
                {
                    return string.Format(ErrorConstants.AuthMessage.PhoneExist, update.PhoneNumber);
                }
            }

            if (update.Email != null && IsEmailChanged(user, update.Email))
            {
                var emailOwner = await _userManager.FindByEmailAsync(update.Email);
                if (emailOwner != null && emailOwner.Id != user.Id)
                {
                    return ErrorConstants.AuthMessage.EmailExist;
                }

                // One email belongs to one patient record
                if (await _patientRepository.ExistsByEmailAsync(update.Email, patient.Id))
                {
                    return ErrorConstants.PatientMessage.EmailExist;
                }
            }

            return null;
        }

        // The account and its patient record are saved in one SaveChanges call because they share the DbContext.
        private async Task<ApiResponse<UserProfileResponse>> SaveProfileAsync(
            ApplicationUser user, Patient patient, PendingProfileUpdate update, string baseUrl)
        {
            var phoneChanged = IsPhoneChanged(user, update.PhoneNumber);
            var emailChanged = IsEmailChanged(user, update.Email);
            // A new email is kept aside until the link sent to it is opened (someone else's email would otherwise
            // take their Google sign-in into this account); removing the email takes effect at once
            var newEmail = emailChanged && update.Email != null ? update.Email : null;

            patient.FullName = update.FullName;
            patient.DateOfBirth = update.DateOfBirth;
            patient.Gender = update.Gender;
            if (newEmail == null)
            {
                patient.Email = update.Email;
            }
            patient.Address = update.Address;
            patient.UpdatedAt = ClinicClock.UtcNow;

            if (phoneChanged)
            {
                // Register uses the phone number as the user name.
                if (user.UserName == user.PhoneNumber)
                {
                    user.UserName = update.PhoneNumber;
                }

                user.PhoneNumber = update.PhoneNumber;
                user.PhoneNumberConfirmed = true;
                patient.PhoneNumber = update.PhoneNumber;
            }

            if (emailChanged && newEmail == null)
            {
                user.Email = null;
                user.EmailConfirmed = false;
            }

            if (phoneChanged || emailChanged)
            {
                // Same as Identity's SetPhoneNumberAsync/SetEmailAsync; also ends other pending profile OTP sessions.
                user.SecurityStamp = Guid.NewGuid().ToString();
            }

            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                var errors = result.Errors.Select(e => e.Description).ToList();
                return ApiResponse<UserProfileResponse>.FailureResult(ErrorConstants.ProfileMessage.UpdateFailed, errors);
            }

            var message = ErrorConstants.ProfileMessage.ProfileUpdated;
            if (newEmail != null)
            {
                // The token is made after the save: it is tied to the security stamp the save may have changed
                message = await SendEmailConfirmationAsync(user, newEmail, baseUrl)
                    ? ErrorConstants.ProfileMessage.EmailChangeLinkSent
                    : ErrorConstants.ProfileMessage.EmailChangeLinkNotSent;
            }

            return ApiResponse<UserProfileResponse>.SuccessResult(await ToProfileResponseAsync(user, patient), message);
        }

        // The current email, saved before links were sent, is confirmed with the same kind of link
        public async Task<ApiResponse> ResendEmailConfirmationAsync(string userId, string baseUrl)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user == null || string.IsNullOrWhiteSpace(user.Email) || user.EmailConfirmed)
            {
                return ApiResponse.FailureResult(ErrorConstants.ProfileMessage.NoEmailToConfirm);
            }

            return await SendEmailConfirmationAsync(user, user.Email, baseUrl)
                ? ApiResponse.SuccessResult(ErrorConstants.ProfileMessage.ConfirmationEmailSent)
                : ApiResponse.FailureResult(ErrorConstants.ProfileMessage.EmailChangeLinkNotSent);
        }

        // The link opens the site's confirm page, which posts userId, email and code back (ConfirmEmailChangeAsync)
        private async Task<bool> SendEmailConfirmationAsync(ApplicationUser user, string email, string siteUrl)
        {
            if (_emailSender == null)
            {
                return false;
            }

            try
            {
                var token = await _userManager.GenerateChangeEmailTokenAsync(user, email);
                var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
                var link = $"{siteUrl.TrimEnd('/')}/confirm-email?userId={Uri.EscapeDataString(user.Id)}"
                    + $"&email={Uri.EscapeDataString(email)}&code={code}";
                var result = await _emailSender.TrySendEmailAsync(email, ErrorConstants.ProfileMessage.ConfirmationEmailSubject,
                    string.Format(ErrorConstants.ProfileMessage.ConfirmationEmailBody, System.Net.WebUtility.HtmlEncode(email), link));
                // Without SMTP settings (a local machine) the mail and its link are written to the log instead
                return !result.Configured || result.Sent;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send the email confirmation link (UserId: {UserId})", user.Id);
                return false;
            }
        }

        public async Task<ApiResponse> ConfirmEmailChangeAsync(string userId, string email, string code)
        {
            // The same answer for an unknown user and a bad code, so the link does not tell which accounts exist
            var user = string.IsNullOrWhiteSpace(userId) ? null : await _userManager.FindByIdAsync(userId);
            if (user == null || string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(code))
            {
                return ApiResponse.FailureResult(ErrorConstants.AuthMessage.InvalidConfirmationLink);
            }

            var newEmail = email.Trim();
            var patient = await _patientRepository.GetByUserIdAsync(user.Id);
            // The email may have been taken by someone else since the link was sent
            var owner = await _userManager.FindByEmailAsync(newEmail);
            if (owner != null && owner.Id != user.Id)
            {
                return ApiResponse.FailureResult(ErrorConstants.AuthMessage.EmailExist);
            }
            if (patient != null && await _patientRepository.ExistsByEmailAsync(newEmail, patient.Id))
            {
                return ApiResponse.FailureResult(ErrorConstants.PatientMessage.EmailExist);
            }

            string token;
            try
            {
                token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
            }
            catch (FormatException)
            {
                return ApiResponse.FailureResult(ErrorConstants.AuthMessage.InvalidConfirmationLink);
            }

            if (patient != null)
            {
                // Saved together with the account: they share the DbContext
                patient.Email = newEmail.ToLowerInvariant();
                patient.UpdatedAt = ClinicClock.UtcNow;
            }

            // Checks the token for this email, then sets the email, marks it confirmed and renews the security stamp
            var result = await _userManager.ChangeEmailAsync(user, newEmail, token);
            if (!result.Succeeded)
            {
                return ApiResponse.FailureResult(ErrorConstants.AuthMessage.InvalidConfirmationLink);
            }

            return ApiResponse.SuccessResult(ErrorConstants.ProfileMessage.EmailChanged);
        }

        private async Task<bool> SendPhoneOtpAsync(PendingProfileUpdate update, string otp)
        {
            try
            {
                await _smsSender.SendSmsAsync(
                    update.PhoneNumber,
                    AuthSmsSenderOptions.RenderOtp(_smsOptions.OtpTemplate, AuthSmsSenderOptions.DefaultOtpTemplate, otp, OtpExpiresInMinutes));
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send profile update OTP by SMS (UserId: {UserId})", update.UserId);
                return false;
            }
        }

        // A session of another account is treated as expired so its existence is not revealed.
        private PendingProfileUpdate? GetActiveSession(string userId, string sessionId)
        {
            var update = _pendingProfileUpdateStore.Get(sessionId);
            return update == null || update.UserId != userId || update.ExpiresAt <= DateTime.UtcNow
                ? null
                : update;
        }

        private static bool IsPhoneChanged(ApplicationUser user, string? phoneNumber)
        {
            if (string.IsNullOrWhiteSpace(phoneNumber))
            {
                return false;
            }

            return user.PhoneNumber == null
                || !PhoneNumberHelper.GetLookupVariants(phoneNumber).Contains(user.PhoneNumber);
        }

        private static bool IsEmailChanged(ApplicationUser user, string? email)
        {
            return !string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase);
        }

        private async Task<UserProfileResponse> ToProfileResponseAsync(ApplicationUser user, Patient? patient)
        {
            return new UserProfileResponse
            {
                Id = user.Id,
                Email = user.Email ?? string.Empty,
                FullName = patient?.FullName ?? GetFullName(user.Id),
                PhoneNumber = user.PhoneNumber ?? patient?.PhoneNumber,
                PhoneNumberConfirmed = user.PhoneNumberConfirmed,
                EmailConfirmed = user.EmailConfirmed,
                DateOfBirth = patient?.DateOfBirth,
                Gender = patient?.Gender,
                Address = patient?.Address,
                Roles = await _userManager.GetRolesAsync(user)
            };
        }

        private RegisterPendingResponse ToOtpSessionResponse(PendingProfileUpdate update)
        {
            return new RegisterPendingResponse
            {
                SessionId = update.SessionId,
                VerificationMethod = VerificationMethodConstants.Sms,
                MaskedDestination = PhoneNumberHelper.Mask(update.PhoneNumber),
                ExpiresAt = update.ExpiresAt,
                ResendAvailableAt = update.LastSentAt.AddSeconds(ResendCooldownSeconds)
            };
        }

        private int OtpExpiresInMinutes => _otpSettings.ExpiresInMinutes > 0 ? _otpSettings.ExpiresInMinutes : 5;

        private int ResendCooldownSeconds => _otpSettings.ResendCooldownSeconds > 0 ? _otpSettings.ResendCooldownSeconds : 60;

        private int MaxAttempts => _otpSettings.MaxAttempts > 0 ? _otpSettings.MaxAttempts : 5;
    }
}
