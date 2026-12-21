using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.ProjectBase.Controllers
{
    // Patient accounts on the manager's "Tài khoản & nhân sự" page
    [ApiController]
    [Authorize(Roles = RoleConstants.ClinicManagerRole)]
    [Route("api/[controller]")]
    public class PatientAccountsController : ControllerBase
    {
        private readonly IPatientAccountService _service;

        public PatientAccountsController(IPatientAccountService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<ActionResult<ApiResponse<PagedResult<PatientAccountResponse>>>> GetPageAsync([FromQuery] PatientAccountQueryRequest query)
        {
            var page = await _service.GetPageAsync(query);
            return Ok(ApiResponse<PagedResult<PatientAccountResponse>>.SuccessResult(page));
        }

        [HttpGet("{userId}")]
        public async Task<ActionResult<ApiResponse<PatientAccountDetailResponse>>> GetDetailAsync(string userId)
        {
            var account = await _service.GetDetailAsync(userId);
            return Ok(ApiResponse<PatientAccountDetailResponse>.SuccessResult(account));
        }

        [HttpPut("{userId}/deactivate")]
        public async Task<ActionResult<ApiResponse<PatientAccountDetailResponse>>> DeactivateAsync(string userId)
        {
            var account = await _service.DeactivateAsync(userId);
            return Ok(ApiResponse<PatientAccountDetailResponse>.SuccessResult(account, ErrorConstants.PatientAccountMessage.Deactivated));
        }

        [HttpPut("{userId}/activate")]
        public async Task<ActionResult<ApiResponse<PatientAccountDetailResponse>>> ActivateAsync(string userId)
        {
            var account = await _service.ActivateAsync(userId);
            return Ok(ApiResponse<PatientAccountDetailResponse>.SuccessResult(account, ErrorConstants.PatientAccountMessage.Activated));
        }
    }
}
