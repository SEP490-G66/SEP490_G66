using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Rooms
{
    // OZ-ROOM-01 GetRooms
    [Trait("Tab", "OZ-ROOM-01")]
    public class GetRoomsTests : RoomTestBase
    {
        // OZ-ROOM-01 GetRooms UTC001
        // [UTC001] Type: Normal
        // Pre-conditions: Can connect with server
        //   2 rooms in system: "Phong 101" and "Phong 102"
        // Input: Keyword=null
        //   RoomType=null
        //   Status=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetRoomsAsync_ShouldReturnMappedRooms_WhenRepositoryReturnsRooms()
        {
            // Arrange
            var query = new RoomQueryRequest();
            var rooms = new List<Room>
            {
                CreateSampleRoom(1, "Phong 101"),
                CreateSampleRoom(2, "Phong 102", RoomTypeConstants.XRay, RoomConstants.ActiveStatus, "2", null)
            };

            _roomRepositoryMock
                .Setup(r => r.GetAllAsync(query, It.IsAny<CancellationToken>()))
                .ReturnsAsync(rooms);

            // Act
            var result = await _service.GetRoomsAsync(query);

            // Assert
            result.Should().HaveCount(2);
            result[0].Id.Should().Be(1);
            result[0].RoomName.Should().Be("Phong 101");
            result[0].RoomType.Should().Be(RoomTypeConstants.GeneralTreatment);
            result[0].Status.Should().Be(RoomConstants.ActiveStatus);
            result[0].Floor.Should().Be("1");
            result[0].Description.Should().Be("Ghe so 1");
            result[1].Id.Should().Be(2);
            result[1].RoomName.Should().Be("Phong 102");
            result[1].RoomType.Should().Be(RoomTypeConstants.XRay);
            result[1].Floor.Should().Be("2");
            result[1].Description.Should().BeNull();
            _roomRepositoryMock.Verify(r => r.GetAllAsync(query, It.IsAny<CancellationToken>()), Times.Once);
        }

        // OZ-ROOM-01 GetRooms UTC002
        // [UTC002] Type: Normal
        // Pre-conditions: Can connect with server
        //   One room matches keyword "Phong"
        // Input: Keyword="Phong"
        //   RoomType="GeneralTreatment"
        //   Status="Active"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetRoomsAsync_ShouldPassQueryFiltersToRepository_WhenFiltersProvided()
        {
            // Arrange
            var query = new RoomQueryRequest
            {
                Keyword = "Phong",
                RoomType = RoomTypeConstants.GeneralTreatment,
                Status = RoomConstants.ActiveStatus
            };
            var rooms = new List<Room>
            {
                CreateSampleRoom()
            };

            _roomRepositoryMock
                .Setup(r => r.GetAllAsync(query, It.IsAny<CancellationToken>()))
                .ReturnsAsync(rooms);

            // Act
            var result = await _service.GetRoomsAsync(query);

            // Assert
            result.Should().HaveCount(1);
            result[0].RoomName.Should().Be(ValidRoomName);
            _roomRepositoryMock.Verify(
                r => r.GetAllAsync(
                    It.Is<RoomQueryRequest>(q =>
                        q.Keyword == "Phong"
                        && q.RoomType == RoomTypeConstants.GeneralTreatment
                        && q.Status == RoomConstants.ActiveStatus),
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }

        // OZ-ROOM-01 GetRooms UTC003
        // [UTC003] Type: Normal
        // Pre-conditions: Can connect with server
        //   No room matches keyword "KhongTonTai"
        // Input: Keyword="KhongTonTai"
        //   RoomType=null
        //   Status=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetRoomsAsync_ShouldReturnEmptyList_WhenRepositoryReturnsNoRooms()
        {
            // Arrange
            var query = new RoomQueryRequest
            {
                Keyword = "KhongTonTai"
            };

            _roomRepositoryMock
                .Setup(r => r.GetAllAsync(query, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Room>());

            // Act
            var result = await _service.GetRoomsAsync(query);

            // Assert
            result.Should().NotBeNull();
            result.Should().BeEmpty();
            _roomRepositoryMock.Verify(r => r.GetAllAsync(query, It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
