using OZE.Common.Models;

namespace OZE.Application.Interfaces
{
    public interface IRoomService
    {
        Task<List<RoomResponse>> GetRoomsAsync(RoomQueryRequest query, CancellationToken cancellationToken = default);
        Task<RoomResponse> GetRoomByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<RoomResponse> CreateRoomAsync(CreateRoomRequest request, CancellationToken cancellationToken = default);
        Task<RoomResponse> UpdateRoomAsync(int id, UpdateRoomRequest request, CancellationToken cancellationToken = default);
        Task DeleteRoomAsync(int id, CancellationToken cancellationToken = default);

        Task<List<RoomUnitResponse>> GetUnitsAsync(int roomId, CancellationToken cancellationToken = default);
        Task<RoomUnitResponse> CreateUnitAsync(int roomId, CreateRoomUnitRequest request, CancellationToken cancellationToken = default);
        Task<RoomUnitResponse> UpdateUnitAsync(int roomId, int unitId, UpdateRoomUnitRequest request, CancellationToken cancellationToken = default);
        Task<RoomUnitResponse> PatchUnitStatusAsync(int roomId, int unitId, PatchRoomUnitStatusRequest request, CancellationToken cancellationToken = default);
        Task DeleteUnitAsync(int roomId, int unitId, CancellationToken cancellationToken = default);
    }
}
