using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Controllers
{
    [ApiController]
    [Authorize(Roles = RoleConstants.ClinicManagerRole)]
    [Route("api/[controller]")]
    public class RoomsController : ControllerBase
    {
        private readonly IRoomService _roomService;

        public RoomsController(IRoomService roomService)
        {
            _roomService = roomService;
        }

        [HttpGet]
        public async Task<ActionResult<ApiResponse<List<RoomResponse>>>> GetRoomsAsync([FromQuery] RoomQueryRequest query, CancellationToken cancellationToken)
        {
            var rooms = await _roomService.GetRoomsAsync(query, cancellationToken);
            return Ok(ApiResponse<List<RoomResponse>>.SuccessResult(rooms));
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<ApiResponse<RoomResponse>>> GetRoomByIdAsync(int id, CancellationToken cancellationToken)
        {
            var room = await _roomService.GetRoomByIdAsync(id, cancellationToken);
            return Ok(ApiResponse<RoomResponse>.SuccessResult(room));
        }

        [HttpPost]
        public async Task<ActionResult<ApiResponse<RoomResponse>>> CreateRoomAsync([FromBody] CreateRoomRequest request, CancellationToken cancellationToken)
        {
            var room = await _roomService.CreateRoomAsync(request, cancellationToken);
            return Ok(ApiResponse<RoomResponse>.SuccessResult(room, ErrorConstants.RoomMessage.RoomCreated));
        }

        [HttpPut("{id:int}")]
        public async Task<ActionResult<ApiResponse<RoomResponse>>> UpdateRoomAsync(int id, [FromBody] UpdateRoomRequest request, CancellationToken cancellationToken)
        {
            var room = await _roomService.UpdateRoomAsync(id, request, cancellationToken);
            return Ok(ApiResponse<RoomResponse>.SuccessResult(room, ErrorConstants.RoomMessage.RoomUpdated));
        }

        [HttpDelete("{id:int}")]
        public async Task<ActionResult<ApiResponse>> DeleteRoomAsync(int id, CancellationToken cancellationToken)
        {
            await _roomService.DeleteRoomAsync(id, cancellationToken);
            return Ok(ApiResponse.SuccessResult(ErrorConstants.RoomMessage.RoomDeleted));
        }

        [HttpGet("{roomId:int}/units")]
        public async Task<ActionResult<ApiResponse<List<RoomUnitResponse>>>> GetUnitsAsync(int roomId, CancellationToken cancellationToken)
        {
            var units = await _roomService.GetUnitsAsync(roomId, cancellationToken);
            return Ok(ApiResponse<List<RoomUnitResponse>>.SuccessResult(units));
        }

        [HttpPost("{roomId:int}/units")]
        public async Task<ActionResult<ApiResponse<RoomUnitResponse>>> CreateUnitAsync(
            int roomId,
            [FromBody] CreateRoomUnitRequest request,
            CancellationToken cancellationToken)
        {
            var unit = await _roomService.CreateUnitAsync(roomId, request, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, ApiResponse<RoomUnitResponse>.SuccessResult(unit, ErrorConstants.RoomUnitMessage.UnitCreated));
        }

        [HttpPut("{roomId:int}/units/{unitId:int}")]
        public async Task<ActionResult<ApiResponse<RoomUnitResponse>>> UpdateUnitAsync(
            int roomId,
            int unitId,
            [FromBody] UpdateRoomUnitRequest request,
            CancellationToken cancellationToken)
        {
            var unit = await _roomService.UpdateUnitAsync(roomId, unitId, request, cancellationToken);
            return Ok(ApiResponse<RoomUnitResponse>.SuccessResult(unit, ErrorConstants.RoomUnitMessage.UnitUpdated));
        }

        [HttpPatch("{roomId:int}/units/{unitId:int}/status")]
        public async Task<ActionResult<ApiResponse<RoomUnitResponse>>> PatchUnitStatusAsync(
            int roomId,
            int unitId,
            [FromBody] PatchRoomUnitStatusRequest request,
            CancellationToken cancellationToken)
        {
            var unit = await _roomService.PatchUnitStatusAsync(roomId, unitId, request, cancellationToken);
            return Ok(ApiResponse<RoomUnitResponse>.SuccessResult(unit, ErrorConstants.RoomUnitMessage.UnitUpdated));
        }

        [HttpDelete("{roomId:int}/units/{unitId:int}")]
        public async Task<ActionResult<ApiResponse>> DeleteUnitAsync(int roomId, int unitId, CancellationToken cancellationToken)
        {
            await _roomService.DeleteUnitAsync(roomId, unitId, cancellationToken);
            return Ok(ApiResponse.SuccessResult(ErrorConstants.RoomUnitMessage.UnitDeleted));
        }
    }
}
