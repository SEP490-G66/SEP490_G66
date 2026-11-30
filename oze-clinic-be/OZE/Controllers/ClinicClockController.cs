using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Controllers
{
    /// <summary>
    /// The fake clinic time for a test server (demo, defence): the clinic manager picks a date and time and whether the
    /// clock stands still or runs on. It takes effect at once for every rule and is kept across restarts.
    /// </summary>
    [Route("api/clinic/clock")]
    [Authorize(Roles = RoleConstants.ClinicManagerRole)]
    public class ClinicClockController : BaseApiController
    {
        private readonly IClinicClockService _clinicClockService;

        public ClinicClockController(IClinicClockService clinicClockService)
        {
            _clinicClockService = clinicClockService;
        }

        // GET api/clinic/clock
        [HttpGet]
        public async Task<ActionResult<ApiResponse<ClinicClockSettingResponse>>> GetAsync(CancellationToken cancellationToken)
        {
            var result = await _clinicClockService.GetAsync(cancellationToken);
            return Ok(ApiResponse<ClinicClockSettingResponse>.SuccessResult(result));
        }

        // PUT api/clinic/clock { fakeNow: "2026-12-01 08:30", mode: "Running" }
        [HttpPut]
        public async Task<ActionResult<ApiResponse<ClinicClockSettingResponse>>> SetAsync([FromBody] SetClinicClockRequest request, CancellationToken cancellationToken)
        {
            var result = await _clinicClockService.SetAsync(request, CurrentUserId!, cancellationToken);
            return Ok(ApiResponse<ClinicClockSettingResponse>.SuccessResult(result, "Clinic time updated"));
        }

        // DELETE api/clinic/clock: back to the real clock
        [HttpDelete]
        public async Task<ActionResult<ApiResponse<ClinicClockSettingResponse>>> ClearAsync(CancellationToken cancellationToken)
        {
            var result = await _clinicClockService.ClearAsync(CurrentUserId!, cancellationToken);
            return Ok(ApiResponse<ClinicClockSettingResponse>.SuccessResult(result, "Clinic time back to the real clock"));
        }
    }
}
