using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Controllers
{
    // The surgery doctor's minor surgery room: "Gọi", "Có mặt" and "Vắng mặt" are the queue's own actions (api/queues);
    // these start the surgery, save its procedures and finish it. {id} is the minor surgery queue entry.
    [ApiController]
    [Authorize(Roles = RoleConstants.DoctorRole)]
    [Route("api/minor-surgeries")]
    public class MinorSurgeriesController : BaseApiController
    {
        private readonly IMinorSurgeryService _minorSurgeryService;

        public MinorSurgeriesController(IMinorSurgeryService minorSurgeryService)
        {
            _minorSurgeryService = minorSurgeryService;
        }

        /// <summary>
        /// "Bắt đầu tiểu phẫu": the patient marked present is taken in.
        /// </summary>
        [HttpPost("{id:long}/start")]
        public async Task<ActionResult<ApiResponse<MinorSurgeryResponse>>> StartAsync(long id, CancellationToken cancellationToken)
        {
            var result = await _minorSurgeryService.StartAsync(id, CurrentUserId ?? string.Empty, cancellationToken);
            return Ok(ApiResponse<MinorSurgeryResponse>.SuccessResult(result, "Minor surgery started."));
        }

        /// <summary>
        /// Saves the procedures of the surgery in progress (the whole list).
        /// </summary>
        [HttpPut("{id:long}/procedures")]
        public async Task<ActionResult<ApiResponse<MinorSurgeryResponse>>> SaveProceduresAsync(
            long id,
            [FromBody] SaveMinorSurgeryProceduresRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _minorSurgeryService.SaveProceduresAsync(id, request, CurrentUserId ?? string.Empty, cancellationToken);
            return Ok(ApiResponse<MinorSurgeryResponse>.SuccessResult(result, "Procedures saved."));
        }

        /// <summary>
        /// "Hoàn thành tiểu phẫu": the procedures go on the visit invoice and the visit is completed (paid at the desk).
        /// </summary>
        [HttpPost("{id:long}/complete")]
        public async Task<ActionResult<ApiResponse<MinorSurgeryResponse>>> CompleteAsync(long id, CancellationToken cancellationToken)
        {
            var result = await _minorSurgeryService.CompleteAsync(id, CurrentUserId ?? string.Empty, cancellationToken);
            return Ok(ApiResponse<MinorSurgeryResponse>.SuccessResult(result, "Minor surgery completed."));
        }
    }
}
