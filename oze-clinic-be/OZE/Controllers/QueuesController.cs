using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace OZE.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class QueuesController : BaseApiController
    {
        private static readonly string[] StaffRoles =
        {
            RoleConstants.DoctorRole, RoleConstants.ReceptionistRole, RoleConstants.DentalImagingTechnicianRole, RoleConstants.ClinicManagerRole
        };

        private readonly IQueueService _queueService;

        public QueuesController(IQueueService queueService)
        {
            _queueService = queueService;
        }

        /// <summary>
        /// Retrieves the active queue entries for the physical clinic display board or kiosk.
        /// Public so TV monitors at the lobby can show live queue numbers without credentials, but then the
        /// patient names are masked and the codes and notes are left out; clinic staff signed in see everything.
        /// </summary>
        [HttpGet]
        [AllowAnonymous]
        public async Task<ActionResult<ApiResponse<List<QueueEntryResponse>>>> GetQueueAsync(
            [FromQuery] string? queueType,
            [FromQuery] int? roomId,
            CancellationToken cancellationToken)
        {
            var isStaff = StaffRoles.Any(User.IsInRole);
            var result = await _queueService.GetQueueEntriesAsync(queueType, roomId, isStaff, cancellationToken);
            return Ok(ApiResponse<List<QueueEntryResponse>>.SuccessResult(result));
        }

        /// <summary>
        /// Calls the next waiting patient in the queue for a specific room or queue type.
        /// A doctor is only given the patients booked with that doctor.
        /// </summary>
        [HttpPost("call-next")]
        [Authorize(Roles = $"{RoleConstants.DoctorRole},{RoleConstants.ReceptionistRole},{RoleConstants.DentalImagingTechnicianRole},{RoleConstants.ClinicManagerRole}")]
        public async Task<ActionResult<ApiResponse<QueueEntryResponse>>> CallNextAsync(
            [FromQuery] string queueType,
            [FromQuery] int? roomId,
            CancellationToken cancellationToken)
        {
            var result = await _queueService.CallNextAsync(queueType, roomId, LimitedDoctorUserId, cancellationToken);
            if (result == null)
            {
                return Ok(ApiResponse<QueueEntryResponse?>.SuccessResult(null, "No patient is waiting in the queue."));
            }

            return Ok(ApiResponse<QueueEntryResponse>.SuccessResult(result, $"Number {result.QueueNumber} called successfully."));
        }

        /// <summary>
        /// Calls one chosen number instead of the first in line, e.g. when the patient first in line is not there.
        /// A doctor is only allowed to call own patients.
        /// </summary>
        [HttpPost("{id:long}/call")]
        [Authorize(Roles = $"{RoleConstants.DoctorRole},{RoleConstants.ReceptionistRole},{RoleConstants.DentalImagingTechnicianRole},{RoleConstants.ClinicManagerRole}")]
        public async Task<ActionResult<ApiResponse<QueueEntryResponse>>> CallAsync(
            long id,
            [FromQuery] int? roomId,
            [FromQuery] bool force,
            CancellationToken cancellationToken)
        {
            // force: the caller confirmed calling this number although others wait ahead of it (409 QUEUE_CALL_OUT_OF_ORDER without it)
            var result = await _queueService.CallAsync(id, roomId, LimitedDoctorUserId, force, cancellationToken);
            return Ok(ApiResponse<QueueEntryResponse>.SuccessResult(result, $"Number {result.QueueNumber} called successfully."));
        }

        /// <summary>
        /// "Có mặt": the called patient is in the room (ATTENDED). The doctor then starts the examination or the minor surgery.
        /// A doctor is only allowed to mark own patients.
        /// </summary>
        [HttpPost("{id:long}/attend")]
        [Authorize(Roles = $"{RoleConstants.DoctorRole},{RoleConstants.ReceptionistRole},{RoleConstants.ClinicManagerRole}")]
        public async Task<ActionResult<ApiResponse<QueueEntryResponse>>> AttendAsync(long id, CancellationToken cancellationToken)
        {
            var result = await _queueService.AttendAsync(id, LimitedDoctorUserId, cancellationToken);
            return Ok(ApiResponse<QueueEntryResponse>.SuccessResult(result, $"Number {result.QueueNumber} is in the room."));
        }

        /// <summary>
        /// "Vắng mặt": the patient was called but is not there. The number is SKIPPED behind everyone who was not skipped and
        /// can be called again; a patient not examined yet who misses more calls than Queue.MaxSkips becomes NO_SHOW.
        /// </summary>
        [HttpPost("{id:long}/skip")]
        [Authorize(Roles = $"{RoleConstants.DoctorRole},{RoleConstants.ReceptionistRole},{RoleConstants.DentalImagingTechnicianRole},{RoleConstants.ClinicManagerRole}")]
        public async Task<ActionResult<ApiResponse<QueueEntryResponse>>> SkipAsync(long id, CancellationToken cancellationToken)
        {
            var result = await _queueService.SkipAsync(id, LimitedDoctorUserId, cancellationToken);
            return Ok(ApiResponse<QueueEntryResponse>.SuccessResult(result, result.Status == QueueConstants.NoShow
                ? $"Number {result.QueueNumber} missed too many calls and is marked as not coming."
                : $"Number {result.QueueNumber} was not there and has moved back in the queue."));
        }

        /// <summary>
        /// The receptionist changes the priority of a patient waiting in a queue (examination, imaging or minor surgery):
        /// 0 Thường, 1 Ưu tiên, 2 Khẩn cấp, always with a reason. Only while the entry is WAITING or SKIPPED.
        /// </summary>
        [HttpPost("{id:long}/priority")]
        [Authorize(Roles = RoleConstants.ReceptionistRole)]
        public async Task<ActionResult<ApiResponse<QueueEntryResponse>>> ChangePriorityAsync(
            long id,
            [FromBody] SetPriorityRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _queueService.ChangePriorityAsync(id, request, User.IsInRole(RoleConstants.ReceptionistRole), cancellationToken);
            return Ok(ApiResponse<QueueEntryResponse>.SuccessResult(result, $"Priority of number {result.QueueNumber} updated."));
        }

        // Reception and managers work for the whole clinic; a doctor on their own is limited to their own patients
        private string? LimitedDoctorUserId =>
            User.IsInRole(RoleConstants.DoctorRole) && !User.IsInRole(RoleConstants.ReceptionistRole) && !User.IsInRole(RoleConstants.ClinicManagerRole)
                ? CurrentUserId ?? string.Empty
                : null;
    }
}
