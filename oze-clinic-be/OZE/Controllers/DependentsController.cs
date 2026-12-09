using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Controllers
{
    // "Người thân": family members the signed-in patient books for. Their appointments are read and changed through
    // the usual patient endpoints with their PatientId.
    [ApiController]
    [Authorize(Roles = RoleConstants.PatientRole)]
    [Route("api/me/dependents")]
    public class DependentsController : BaseApiController
    {
        private readonly IDependentService _dependentService;

        public DependentsController(IDependentService dependentService)
        {
            _dependentService = dependentService;
        }

        /// <summary>
        /// The family members of the signed-in patient.
        /// </summary>
        [HttpGet]
        public async Task<ActionResult<ApiResponse<List<DependentResponse>>>> GetMineAsync(CancellationToken cancellationToken)
        {
            var dependents = await _dependentService.GetMineAsync(CurrentUserId ?? string.Empty, cancellationToken);
            return Ok(ApiResponse<List<DependentResponse>>.SuccessResult(dependents));
        }

        /// <summary>
        /// Adds a family member: full name, date of birth and gender.
        /// </summary>
        [HttpPost]
        public async Task<ActionResult<ApiResponse<DependentResponse>>> CreateAsync([FromBody] DependentRequest request, CancellationToken cancellationToken)
        {
            var created = await _dependentService.CreateAsync(CurrentUserId ?? string.Empty, request, cancellationToken);
            return Ok(ApiResponse<DependentResponse>.SuccessResult(created, ErrorConstants.DependentMessage.Created));
        }

        /// <summary>
        /// Changes a family member's full name, date of birth or gender.
        /// </summary>
        [HttpPut("{id:int}")]
        public async Task<ActionResult<ApiResponse<DependentResponse>>> UpdateAsync(int id, [FromBody] DependentRequest request, CancellationToken cancellationToken)
        {
            var updated = await _dependentService.UpdateAsync(CurrentUserId ?? string.Empty, id, request, cancellationToken);
            return Ok(ApiResponse<DependentResponse>.SuccessResult(updated, ErrorConstants.DependentMessage.Updated));
        }

        /// <summary>
        /// Removes a family member that has no unfinished appointment.
        /// </summary>
        [HttpDelete("{id:int}")]
        public async Task<ActionResult<ApiResponse>> DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _dependentService.DeleteAsync(CurrentUserId ?? string.Empty, id, cancellationToken);
            return Ok(ApiResponse.SuccessResult(ErrorConstants.DependentMessage.Deleted));
        }
    }
}
