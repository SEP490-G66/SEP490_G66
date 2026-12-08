using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Rooms
{
    // Room unit CRUD, in-use lock, and free/active occupancy counts
    [Trait("Tab", "OZ-ROOM-UNIT")]
    public class RoomUnitTests : RoomTestBase
    {
        private RoomUnit SampleUnit(
            int id = 10,
            int roomId = ValidRoomId,
            string code = "R1-G1",
            string status = RoomUnitConstants.ActiveStatus,
            string kind = RoomUnitConstants.ChairKind)
            => new()
            {
                Id = id,
                RoomId = roomId,
                Code = code,
                Name = "Ghe 1",
                UnitKind = kind,
                Status = status,
                CreatedAt = DateTimeOffset.Parse("2026-11-01T00:00:00Z")
            };

        [Fact]
        public async Task CreateRoomAsync_ShouldSeedInitialUnits_WhenCountProvided()
        {
            var request = new CreateRoomRequest
            {
                RoomName = "Phong 301",
                RoomType = RoomTypeConstants.GeneralTreatment,
                InitialUnitCount = 3
            };

            _roomRepositoryMock
                .Setup(r => r.IsRoomNameInUseAsync("Phong 301", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            _roomRepositoryMock
                .Setup(r => r.AddAsync(It.IsAny<Room>(), It.IsAny<CancellationToken>()))
                .Callback<Room, CancellationToken>((room, _) => room.Id = 42)
                .Returns(Task.CompletedTask);
            _roomRepositoryMock
                .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            List<RoomUnit>? seeded = null;
            _roomUnitRepositoryMock
                .Setup(r => r.AddRangeAsync(It.IsAny<IEnumerable<RoomUnit>>(), It.IsAny<CancellationToken>()))
                .Callback<IEnumerable<RoomUnit>, CancellationToken>((units, _) => seeded = units.ToList())
                .Returns(Task.CompletedTask);

            var result = await _service.CreateRoomAsync(request);

            result.ActiveUnitCount.Should().Be(3);
            result.FreeUnitCount.Should().Be(3);
            seeded.Should().NotBeNull();
            seeded!.Should().HaveCount(3);
            seeded.Should().OnlyContain(u => u.UnitKind == RoomUnitConstants.ChairKind && u.RoomId == 42);
            seeded.Select(u => u.Code).Should().Equal("R42-G1", "R42-G2", "R42-G3");
        }

        [Fact]
        public async Task GetRoomsAsync_ShouldExposeActiveAndFreeCounts()
        {
            var rooms = new List<Room> { CreateSampleRoom(), CreateSampleRoom(id: 2, roomName: "Phong XQ", roomType: RoomTypeConstants.XRay) };
            _roomRepositoryMock
                .Setup(r => r.GetAllAsync(It.IsAny<RoomQueryRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(rooms);
            _roomUnitRepositoryMock
                .Setup(r => r.CountActiveByRoomIdsAsync(It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<int, int> { [1] = 3, [2] = 2 });
            _roomUnitRepositoryMock
                .Setup(r => r.CountOccupiedByRoomIdsAsync(It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<int, int> { [1] = 1 });

            var result = await _service.GetRoomsAsync(new RoomQueryRequest());

            result.Should().HaveCount(2);
            result[0].ActiveUnitCount.Should().Be(3);
            result[0].FreeUnitCount.Should().Be(2);
            result[1].ActiveUnitCount.Should().Be(2);
            result[1].FreeUnitCount.Should().Be(2);
        }

        [Fact]
        public async Task CreateUnitAsync_ShouldRejectWrongKind_ForRoomType()
        {
            _roomRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(CreateSampleRoom(roomType: RoomTypeConstants.GeneralTreatment));

            var act = () => _service.CreateUnitAsync(ValidRoomId, new CreateRoomUnitRequest
            {
                Code = "R1-M1",
                Name = "May 1",
                UnitKind = RoomUnitConstants.MachineKind
            });

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.RoomUnitMessage.WrongKindForRoom);
        }

        [Fact]
        public async Task UpdateUnitAsync_ShouldRejectLeavingActive_WhenInUse()
        {
            var unit = SampleUnit();
            _roomRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(CreateSampleRoom());
            _roomUnitRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoomId, unit.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(unit);
            _roomUnitRepositoryMock
                .Setup(r => r.IsUnitInUseAsync(unit.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var act = () => _service.UpdateUnitAsync(ValidRoomId, unit.Id, new UpdateRoomUnitRequest
            {
                Code = unit.Code,
                Name = unit.Name,
                UnitKind = unit.UnitKind,
                Status = RoomUnitConstants.MaintenanceStatus
            });

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.RoomUnitMessage.UnitInUse);
        }

        [Fact]
        public async Task PatchUnitStatusAsync_ShouldRejectMaintenance_WhenInUse()
        {
            var unit = SampleUnit();
            _roomRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(CreateSampleRoom());
            _roomUnitRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoomId, unit.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(unit);
            _roomUnitRepositoryMock
                .Setup(r => r.IsUnitInUseAsync(unit.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var act = () => _service.PatchUnitStatusAsync(ValidRoomId, unit.Id, new PatchRoomUnitStatusRequest
            {
                Status = RoomUnitConstants.InactiveStatus
            });

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.RoomUnitMessage.UnitInUse);
        }

        [Fact]
        public async Task DeleteUnitAsync_ShouldSoftDelete_WhenHasQueueHistory()
        {
            var unit = SampleUnit();
            _roomRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(CreateSampleRoom());
            _roomUnitRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoomId, unit.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(unit);
            _roomUnitRepositoryMock
                .Setup(r => r.IsUnitInUseAsync(unit.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            _roomUnitRepositoryMock
                .Setup(r => r.HasQueueHistoryAsync(unit.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            await _service.DeleteUnitAsync(ValidRoomId, unit.Id);

            unit.Status.Should().Be(RoomUnitConstants.InactiveStatus);
            _roomUnitRepositoryMock.Verify(r => r.Remove(It.IsAny<RoomUnit>()), Times.Never);
            _roomUnitRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task UpdateRoomAsync_ShouldBlockXRayTypeChange_WhenChairUnitsRemain()
        {
            var room = CreateSampleRoom(roomType: RoomTypeConstants.GeneralTreatment);
            _roomRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(room);
            _roomRepositoryMock
                .Setup(r => r.HasUpcomingShiftsAsync(ValidRoomId, It.IsAny<DateOnly>(), It.IsAny<TimeOnly>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            _roomUnitRepositoryMock
                .Setup(r => r.HasUnitsOfKindAsync(ValidRoomId, RoomUnitConstants.ChairKind, It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var act = () => _service.UpdateRoomAsync(ValidRoomId, new UpdateRoomRequest
            {
                RoomName = ValidRoomName,
                RoomType = RoomTypeConstants.XRay,
                Status = RoomConstants.ActiveStatus,
                Floor = "1"
            });

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.RoomMessage.IncompatibleUnitsForTypeChange);
        }

        [Fact]
        public async Task GetUnitsAsync_ShouldMarkInUse_FromOccupiedSet()
        {
            var free = SampleUnit(id: 1, code: "R1-G1");
            var busy = SampleUnit(id: 2, code: "R1-G2");
            _roomRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(CreateSampleRoom());
            _roomUnitRepositoryMock
                .Setup(r => r.GetByRoomIdAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<RoomUnit> { free, busy });
            _roomUnitRepositoryMock
                .Setup(r => r.GetOccupiedUnitIdsAsync(It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new HashSet<int> { 2 });

            var result = await _service.GetUnitsAsync(ValidRoomId);

            result.Should().HaveCount(2);
            result.Single(u => u.Id == 1).InUse.Should().BeFalse();
            result.Single(u => u.Id == 2).InUse.Should().BeTrue();
        }
    }
}
