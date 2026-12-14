using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.ProjectBase.Filters;

namespace OZE.ProjectBase.Controllers
{
    [ApiController]
    [Authorize]
    [Route("api/[controller]")]
    public class MeController : ControllerBase
    {
        private readonly IUserService _userService;
        private readonly CorsSettings _cors;

        public MeController(IUserService userService, IOptions<CorsSettings>? cors = null)
        {
            _userService = userService;
            _cors = cors?.Value ?? new CorsSettings();
        }

        // The email confirmation link opens the site the patient is using: the Origin of the call when it is an allowed
        // origin (any local address on a machine with none configured), otherwise this API's own address
        private string SiteUrl()
        {
            var origin = Request.Headers.Origin.ToString().TrimEnd('/');
            var allowed = _cors.AllowedOrigins.Where(o => !string.IsNullOrWhiteSpace(o)).Select(o => o.Trim().TrimEnd('/')).ToArray();
            var ok = origin.Length > 0 && Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                && (allowed.Length > 0 ? allowed.Contains(origin, StringComparer.OrdinalIgnoreCase) : uri.IsLoopback);
            return ok ? origin : $"{Request.Scheme}://{Request.Host}";
        }

        [HttpGet]
        public async Task<ActionResult<ApiResponse<UserProfileResponse>>> GetProfileAsync()
        {
            var userId = GetUserId();
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(ApiResponse<UserProfileResponse>.FailureResult("User not identified"));
            }

            var profile = await _userService.GetUserProfileAsync(userId);
            if (profile == null)
            {
                return NotFound(ApiResponse<UserProfileResponse>.FailureResult("User profile not found"));
            }

            return Ok(ApiResponse<UserProfileResponse>.SuccessResult(profile));
        }

        [HttpPut]
        [Authorize(Roles = RoleConstants.PatientRole)]
        [ApiResponseValidationFilter]
        public async Task<ActionResult<ApiResponse<UpdateProfileResponse>>> UpdateProfileAsync([FromBody] UpdateProfileRequest request)
        {
            var userId = GetUserId();
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(ApiResponse<UpdateProfileResponse>.FailureResult("User not identified"));
            }

            var baseUrl = SiteUrl();
            var result = await _userService.UpdateProfileAsync(userId, request, baseUrl);
            return result.Success ? Ok(result) : BadRequest(result);
        }

        [HttpPost("resend-confirmation-email")]
        public async Task<ActionResult<ApiResponse>> ResendConfirmationEmailAsync()
        {
            var userId = GetUserId();
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(ApiResponse.FailureResult("User not identified"));
            }

            var baseUrl = SiteUrl();
            var result = await _userService.ResendEmailConfirmationAsync(userId, baseUrl);
            return result.Success ? Ok(result) : BadRequest(result);
        }

        // Opened from the link in the email, possibly signed out: the code itself proves the request
        [HttpPost("confirm-email-change")]
        [AllowAnonymous]
        public async Task<ActionResult<ApiResponse>> ConfirmEmailChangeAsync([FromBody] ConfirmEmailChangeRequest request)
        {
            var result = await _userService.ConfirmEmailChangeAsync(request.UserId ?? string.Empty, request.Email ?? string.Empty, request.Code ?? string.Empty);
            return result.Success ? Ok(result) : BadRequest(result);
        }

        [HttpPost("verify-phone-otp")]
        [Authorize(Roles = RoleConstants.PatientRole)]
        [ApiResponseValidationFilter]
        public async Task<ActionResult<ApiResponse<UserProfileResponse>>> VerifyPhoneOtpAsync([FromBody] VerifyOtpRequest request)
        {
            var userId = GetUserId();
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(ApiResponse<UserProfileResponse>.FailureResult("User not identified"));
            }

            var baseUrl = SiteUrl();
            var result = await _userService.VerifyPhoneOtpAsync(userId, request, baseUrl);
            return result.Success ? Ok(result) : BadRequest(result);
        }

        [HttpPost("resend-phone-otp")]
        [Authorize(Roles = RoleConstants.PatientRole)]
        [ApiResponseValidationFilter]
        public async Task<ActionResult<ApiResponse<RegisterPendingResponse>>> ResendPhoneOtpAsync([FromBody] ResendOtpRequest request)
        {
            var userId = GetUserId();
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(ApiResponse<RegisterPendingResponse>.FailureResult("User not identified"));
            }

            var result = await _userService.ResendPhoneOtpAsync(userId, request);
            return result.Success ? Ok(result) : BadRequest(result);
        }

        private string? GetUserId()
        {
            return User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        }
    }
}
