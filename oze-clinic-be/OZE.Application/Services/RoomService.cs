using AutoMapper;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    public class RoomService : IRoomService
    {
        private readonly IRoomRepository _roomRepository;
        private readonly IRoomUnitRepository _roomUnitRepository;
        private readonly IMapper _mapper;

        public RoomService(IRoomRepository roomRepository, IRoomUnitRepository roomUnitRepository, IMapper mapper)
        {
            _roomRepository = roomRepository;
            _roomUnitRepository = roomUnitRepository;
            _mapper = mapper;
        }

        public async Task<List<RoomResponse>> GetRoomsAsync(RoomQueryRequest query, CancellationToken cancellationToken = default)
        {
            var rooms = await _roomRepository.GetAllAsync(query, cancellationToken);
            var responses = _mapper.Map<List<RoomResponse>>(rooms);
            await AttachOccupancyAsync(responses, cancellationToken);
            return responses;
        }

        public async Task<RoomResponse> GetRoomByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var room = await GetExistingRoomAsync(id, cancellationToken);
            var response = _mapper.Map<RoomResponse>(room);
            await AttachOccupancyAsync(new List<RoomResponse> { response }, cancellationToken);
            return response;
        }

        public async Task<RoomResponse> CreateRoomAsync(CreateRoomRequest request, CancellationToken cancellationToken = default)
        {
            var roomName = request.RoomName.Trim();
            EnsureValidRoomType(request.RoomType);
            ConditionGuard.Ensure(
                request.InitialUnitCount >= 0 && request.InitialUnitCount <= RoomUnitConstants.MaxInitialUnitCount,
                ErrorConstants.RoomMessage.InvalidInitialUnitCount);
            ConditionGuard.ThrowIf(await _roomRepository.IsRoomNameInUseAsync(roomName, cancellationToken: cancellationToken), ErrorConstants.RoomMessage.RoomNameExist);

            var room = new Room
            {
                RoomName = roomName,
                RoomType = request.RoomType,
                Status = RoomConstants.ActiveStatus,
                Floor = TrimToNull(request.Floor),
                Description = TrimToNull(request.Description),
                CreatedAt = ClinicClock.UtcNow
            };

            await _roomRepository.AddAsync(room, cancellationToken);
            await _roomRepository.SaveChangesAsync(cancellationToken);

            if (request.InitialUnitCount > 0)
            {
                var kind = RoomUnitConstants.ExpectedKindForRoomType(room.RoomType);
                var suffix = RoomUnitConstants.CodeSuffixForKind(kind);
                var label = kind == RoomUnitConstants.MachineKind ? "Máy" : "Ghế";
                var now = ClinicClock.UtcNow;
                var units = Enumerable.Range(1, request.InitialUnitCount).Select(n => new RoomUnit
                {
                    RoomId = room.Id,
                    Code = $"R{room.Id}-{suffix}{n}",
                    Name = $"{label} {n}",
                    UnitKind = kind,
                    Status = RoomUnitConstants.ActiveStatus,
                    CreatedAt = now
                }).ToList();

                await _roomUnitRepository.AddRangeAsync(units, cancellationToken);
                await _roomUnitRepository.SaveChangesAsync(cancellationToken);
            }

            var response = _mapper.Map<RoomResponse>(room);
            response.ActiveUnitCount = request.InitialUnitCount;
            response.FreeUnitCount = request.InitialUnitCount;
            return response;
        }

        public async Task<RoomResponse> UpdateRoomAsync(int id, UpdateRoomRequest request, CancellationToken cancellationToken = default)
        {
            var room = await GetExistingRoomAsync(id, cancellationToken);
            var roomName = request.RoomName.Trim();

            EnsureValidRoomType(request.RoomType);
            ConditionGuard.Ensure(RoomConstants.Statuses.Contains(request.Status), ErrorConstants.RoomMessage.InvalidStatus);
            // The database compares names without case, so a name that only changes case cannot clash with another room
            var nameChanged = !string.Equals(room.RoomName, roomName, StringComparison.OrdinalIgnoreCase);
            if (nameChanged)
            {
                ConditionGuard.ThrowIf(await _roomRepository.IsRoomNameInUseAsync(roomName, id, cancellationToken), ErrorConstants.RoomMessage.RoomNameExist);
            }

            // Shifts already planned in the room keep it: it cannot leave service or change its type under them
            var leavesService = room.Status == RoomConstants.ActiveStatus && request.Status != RoomConstants.ActiveStatus;
            if (leavesService || room.RoomType != request.RoomType)
            {
                var hasShifts = await _roomRepository.HasUpcomingShiftsAsync(id, DateOnly.FromDateTime(ClinicClock.Today), TimeOnly.FromDateTime(ClinicClock.Now), cancellationToken);
                ConditionGuard.ThrowIf(hasShifts, ErrorConstants.RoomMessage.HasUpcomingShifts);
            }

            // XRay ↔ non-XRay needs matching unit kinds (demo: wrong kind units block the type change)
            if (IsXRayTypeChange(room.RoomType, request.RoomType))
            {
                var wrongKind = RoomUnitConstants.ExpectedKindForRoomType(room.RoomType);
                ConditionGuard.ThrowIf(
                    await _roomUnitRepository.HasUnitsOfKindAsync(id, wrongKind, cancellationToken),
                    ErrorConstants.RoomMessage.IncompatibleUnitsForTypeChange);
            }

            room.RoomName = roomName;
            room.RoomType = request.RoomType;
            room.Status = request.Status;
            room.Floor = TrimToNull(request.Floor);
            room.Description = TrimToNull(request.Description);
            room.UpdatedAt = ClinicClock.UtcNow;

            await _roomRepository.SaveChangesAsync(cancellationToken);

            var response = _mapper.Map<RoomResponse>(room);
            await AttachOccupancyAsync(new List<RoomResponse> { response }, cancellationToken);
            return response;
        }

        public async Task DeleteRoomAsync(int id, CancellationToken cancellationToken = default)
        {
            var room = await GetExistingRoomAsync(id, cancellationToken);

            // A room referenced by schedules or queue entries keeps history, so it can only be deactivated
            ConditionGuard.ThrowIf(await _roomRepository.IsRoomInUseAsync(id, cancellationToken), ErrorConstants.RoomMessage.RoomInUse);

            _roomRepository.Remove(room);
            await _roomRepository.SaveChangesAsync(cancellationToken);
        }

        public async Task<List<RoomUnitResponse>> GetUnitsAsync(int roomId, CancellationToken cancellationToken = default)
        {
            await GetExistingRoomAsync(roomId, cancellationToken);
            var units = await _roomUnitRepository.GetByRoomIdAsync(roomId, cancellationToken);
            var occupied = await _roomUnitRepository.GetOccupiedUnitIdsAsync(units.Select(u => u.Id), cancellationToken);
            return units.Select(u => MapUnit(u, occupied.Contains(u.Id))).ToList();
        }

        public async Task<RoomUnitResponse> CreateUnitAsync(int roomId, CreateRoomUnitRequest request, CancellationToken cancellationToken = default)
        {
            var room = await GetExistingRoomAsync(roomId, cancellationToken);
            var code = request.Code.Trim().ToUpperInvariant();
            var name = request.Name.Trim();
            EnsureValidUnitKind(request.UnitKind);
            EnsureKindMatchesRoom(room.RoomType, request.UnitKind);
            ConditionGuard.ThrowIf(await _roomUnitRepository.IsCodeInUseAsync(code, cancellationToken: cancellationToken), ErrorConstants.RoomUnitMessage.CodeExist);

            var unit = new RoomUnit
            {
                RoomId = roomId,
                Code = code,
                Name = name,
                UnitKind = request.UnitKind,
                Status = RoomUnitConstants.ActiveStatus,
                Note = TrimToNull(request.Note),
                CreatedAt = ClinicClock.UtcNow
            };

            await _roomUnitRepository.AddAsync(unit, cancellationToken);
            await _roomUnitRepository.SaveChangesAsync(cancellationToken);
            return MapUnit(unit, inUse: false);
        }

        public async Task<RoomUnitResponse> UpdateUnitAsync(int roomId, int unitId, UpdateRoomUnitRequest request, CancellationToken cancellationToken = default)
        {
            var room = await GetExistingRoomAsync(roomId, cancellationToken);
            var unit = await GetExistingUnitAsync(roomId, unitId, cancellationToken);
            var code = request.Code.Trim().ToUpperInvariant();
            var name = request.Name.Trim();

            EnsureValidUnitKind(request.UnitKind);
            EnsureKindMatchesRoom(room.RoomType, request.UnitKind);
            ConditionGuard.Ensure(RoomUnitConstants.Statuses.Contains(request.Status), ErrorConstants.RoomUnitMessage.InvalidStatus);

            var codeChanged = !string.Equals(unit.Code, code, StringComparison.OrdinalIgnoreCase);
            if (codeChanged)
            {
                ConditionGuard.ThrowIf(await _roomUnitRepository.IsCodeInUseAsync(code, unitId, cancellationToken), ErrorConstants.RoomUnitMessage.CodeExist);
            }

            var leavesActive = unit.Status == RoomUnitConstants.ActiveStatus && request.Status != RoomUnitConstants.ActiveStatus;
            if (leavesActive)
            {
                ConditionGuard.ThrowIf(await _roomUnitRepository.IsUnitInUseAsync(unitId, cancellationToken), ErrorConstants.RoomUnitMessage.UnitInUse);
            }

            unit.Code = code;
            unit.Name = name;
            unit.UnitKind = request.UnitKind;
            unit.Status = request.Status;
            unit.Note = TrimToNull(request.Note);
            unit.UpdatedAt = ClinicClock.UtcNow;

            await _roomUnitRepository.SaveChangesAsync(cancellationToken);
            var inUse = await _roomUnitRepository.IsUnitInUseAsync(unitId, cancellationToken);
            return MapUnit(unit, inUse);
        }

        public async Task<RoomUnitResponse> PatchUnitStatusAsync(int roomId, int unitId, PatchRoomUnitStatusRequest request, CancellationToken cancellationToken = default)
        {
            await GetExistingRoomAsync(roomId, cancellationToken);
            var unit = await GetExistingUnitAsync(roomId, unitId, cancellationToken);
            ConditionGuard.Ensure(RoomUnitConstants.Statuses.Contains(request.Status), ErrorConstants.RoomUnitMessage.InvalidStatus);

            if (unit.Status == request.Status)
            {
                var stillInUse = await _roomUnitRepository.IsUnitInUseAsync(unitId, cancellationToken);
                return MapUnit(unit, stillInUse);
            }

            var leavesActive = unit.Status == RoomUnitConstants.ActiveStatus && request.Status != RoomUnitConstants.ActiveStatus;
            if (leavesActive)
            {
                ConditionGuard.ThrowIf(await _roomUnitRepository.IsUnitInUseAsync(unitId, cancellationToken), ErrorConstants.RoomUnitMessage.UnitInUse);
            }

            unit.Status = request.Status;
            unit.UpdatedAt = ClinicClock.UtcNow;
            await _roomUnitRepository.SaveChangesAsync(cancellationToken);
            var inUse = await _roomUnitRepository.IsUnitInUseAsync(unitId, cancellationToken);
            return MapUnit(unit, inUse);
        }

        public async Task DeleteUnitAsync(int roomId, int unitId, CancellationToken cancellationToken = default)
        {
            await GetExistingRoomAsync(roomId, cancellationToken);
            var unit = await GetExistingUnitAsync(roomId, unitId, cancellationToken);

            ConditionGuard.ThrowIf(await _roomUnitRepository.IsUnitInUseAsync(unitId, cancellationToken), ErrorConstants.RoomUnitMessage.UnitInUse);

            // Soft-delete when the unit was ever used in a queue; hard-delete only when unused
            if (await _roomUnitRepository.HasQueueHistoryAsync(unitId, cancellationToken))
            {
                unit.Status = RoomUnitConstants.InactiveStatus;
                unit.UpdatedAt = ClinicClock.UtcNow;
                await _roomUnitRepository.SaveChangesAsync(cancellationToken);
                return;
            }

            _roomUnitRepository.Remove(unit);
            await _roomUnitRepository.SaveChangesAsync(cancellationToken);
        }

        private async Task AttachOccupancyAsync(List<RoomResponse> rooms, CancellationToken cancellationToken)
        {
            if (rooms.Count == 0)
            {
                return;
            }

            var ids = rooms.Select(r => r.Id).ToList();
            var active = await _roomUnitRepository.CountActiveByRoomIdsAsync(ids, cancellationToken);
            var occupied = await _roomUnitRepository.CountOccupiedByRoomIdsAsync(ids, cancellationToken);

            foreach (var room in rooms)
            {
                var activeCount = active.GetValueOrDefault(room.Id);
                var occupiedCount = occupied.GetValueOrDefault(room.Id);
                room.ActiveUnitCount = activeCount;
                room.FreeUnitCount = Math.Max(0, activeCount - occupiedCount);
            }
        }

        private async Task<Room> GetExistingRoomAsync(int id, CancellationToken cancellationToken)
        {
            var room = await _roomRepository.GetByIdAsync(id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(room != null, ErrorConstants.RoomMessage.RoomNotFound);
            return room!;
        }

        private async Task<RoomUnit> GetExistingUnitAsync(int roomId, int unitId, CancellationToken cancellationToken)
        {
            var unit = await _roomUnitRepository.GetByIdAsync(roomId, unitId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(unit != null, ErrorConstants.RoomUnitMessage.UnitNotFound);
            return unit!;
        }

        private static void EnsureValidRoomType(string roomType)
        {
            ConditionGuard.Ensure(RoomConstants.RoomTypes.Contains(roomType), ErrorConstants.RoomMessage.InvalidRoomType);
        }

        private static void EnsureValidUnitKind(string unitKind)
        {
            ConditionGuard.Ensure(RoomUnitConstants.UnitKinds.Contains(unitKind), ErrorConstants.RoomUnitMessage.InvalidUnitKind);
        }

        private static void EnsureKindMatchesRoom(string roomType, string unitKind)
        {
            ConditionGuard.Ensure(
                unitKind == RoomUnitConstants.ExpectedKindForRoomType(roomType),
                ErrorConstants.RoomUnitMessage.WrongKindForRoom);
        }

        private static bool IsXRayTypeChange(string currentType, string newType)
        {
            var wasXRay = currentType == RoomTypeConstants.XRay;
            var isXRay = newType == RoomTypeConstants.XRay;
            return wasXRay != isXRay;
        }

        private static RoomUnitResponse MapUnit(RoomUnit unit, bool inUse) => new()
        {
            Id = unit.Id,
            RoomId = unit.RoomId,
            Code = unit.Code,
            Name = unit.Name,
            UnitKind = unit.UnitKind,
            Status = unit.Status,
            Note = unit.Note,
            InUse = inUse,
            CreatedAt = unit.CreatedAt,
            UpdatedAt = unit.UpdatedAt
        };

        // Blank optional text is stored as null, not as an empty string
        private static string? TrimToNull(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
    }
}
