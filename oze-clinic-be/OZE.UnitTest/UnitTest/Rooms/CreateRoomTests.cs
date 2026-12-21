using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Rooms
{
    // OZ-ROOM-03 CreateRoom
    [Trait("Tab", "OZ-ROOM-03")]
    public class CreateRoomTests : RoomTestBase
    {
        // OZ-ROOM-03 CreateRoom UTC008
        // [UTC008] Type: Normal
        // Pre-conditions: Can connect with server
        //   Name "Phong 101" not used by another room
        // Input: RoomName="Phong 101"
        //   RoomType="GeneralTreatment"
        //   Floor="1"
        //   Description="Ghe so 1"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateRoomAsync_ShouldCreateRoom_WhenRequestIsValid()
        {
            // Arrange
            var request = new CreateRoomRequest
            {
                RoomName = "Phong 101",
                RoomType = RoomTypeConstants.GeneralTreatment,
                Floor = "1",
                Description = "Ghe so 1"
            };

            _roomRepositoryMock
                .Setup(r => r.IsRoomNameInUseAsync("Phong 101", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            _roomRepositoryMock
                .Setup(r => r.AddAsync(It.IsAny<Room>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _roomRepositoryMock
                .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _service.CreateRoomAsync(request);

            // Assert
            result.Should().NotBeNull();
            result.RoomName.Should().Be("Phong 101");
            result.RoomType.Should().Be(RoomTypeConstants.GeneralTreatment);
            result.Status.Should().Be(RoomConstants.ActiveStatus);
            result.Floor.Should().Be("1");
            result.Description.Should().Be("Ghe so 1");
            result.CreatedAt.Should().NotBeNull();

            _roomRepositoryMock.Verify(
                r => r.AddAsync(
                    It.Is<Room>(room =>
                        room.RoomName == "Phong 101"
                        && room.RoomType == RoomTypeConstants.GeneralTreatment
                        && room.Status == RoomConstants.ActiveStatus
                        && room.Floor == "1"
                        && room.Description == "Ghe so 1"),
                    It.IsAny<CancellationToken>()),
                Times.Once);
            _roomRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // OZ-ROOM-03 CreateRoom UTC009
        // [UTC009] Type: Normal
        // Pre-conditions: Can connect with server
        //   Name "Phong XQuang" not used by another room
        // Input: RoomName="Phong XQuang"
        //   RoomType="XRay"
        //   Floor="   "
        //   Description=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateRoomAsync_ShouldStoreNullOptionalFields_WhenFloorAndDescriptionAreBlank()
        {
            // Arrange
            var request = new CreateRoomRequest
            {
                RoomName = "Phong XQuang",
                RoomType = RoomTypeConstants.XRay,
                Floor = "   ",
                Description = null
            };

            _roomRepositoryMock
                .Setup(r => r.IsRoomNameInUseAsync("Phong XQuang", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            _roomRepositoryMock
                .Setup(r => r.AddAsync(It.IsAny<Room>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _roomRepositoryMock
                .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _service.CreateRoomAsync(request);

            // Assert
            result.Floor.Should().BeNull();
            result.Description.Should().BeNull();
            result.Status.Should().Be(RoomConstants.ActiveStatus);
            result.RoomType.Should().Be(RoomTypeConstants.XRay);

            _roomRepositoryMock.Verify(
                r => r.AddAsync(
                    It.Is<Room>(room => room.Floor == null && room.Description == null),
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }

        // OZ-ROOM-03 CreateRoom UTC010
        // [UTC010] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Name "Phong 202" not used by another room
        // Input: RoomName="  Phong 202  "
        //   RoomType="MinorSurgery"
        //   Floor=" 2 "
        //   Description="  Mo ta  "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateRoomAsync_ShouldTrimRoomName_WhenNameHasSurroundingWhitespace()
        {
            // Arrange
            var request = new CreateRoomRequest
            {
                RoomName = "  Phong 202  ",
                RoomType = RoomTypeConstants.MinorSurgery,
                Floor = " 2 ",
                Description = "  Mo ta  "
            };

            _roomRepositoryMock
                .Setup(r => r.IsRoomNameInUseAsync("Phong 202", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            _roomRepositoryMock
                .Setup(r => r.AddAsync(It.IsAny<Room>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _roomRepositoryMock
                .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _service.CreateRoomAsync(request);

            // Assert
            result.RoomName.Should().Be("Phong 202");
            result.Floor.Should().Be("2");
            result.Description.Should().Be("Mo ta");

            _roomRepositoryMock.Verify(
                r => r.IsRoomNameInUseAsync("Phong 202", null, It.IsAny<CancellationToken>()),
                Times.Once);
            _roomRepositoryMock.Verify(
                r => r.AddAsync(
                    It.Is<Room>(room =>
                        room.RoomName == "Phong 202"
                        && room.Floor == "2"
                        && room.Description == "Mo ta"),
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }

        // OZ-ROOM-03 CreateRoom UTC011
        // [UTC011] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Room type "InvalidRoomType" is not a valid room type
        // Input: RoomName="Phong Sai Loai"
        //   RoomType="InvalidRoomType"
        //   Floor="1"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Room type must be GeneralTreatment, MinorSurgery or XRay."
        [Fact]
        public async Task CreateRoomAsync_ShouldThrowBadRequest_WhenRoomTypeIsInvalid()
        {
            // Arrange
            var request = new CreateRoomRequest
            {
                RoomName = "Phong Sai Loai",
                RoomType = "InvalidRoomType",
                Floor = "1"
            };

            // Act
            var act = () => _service.CreateRoomAsync(request);

            // Assert
            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.RoomMessage.InvalidRoomType);
            _roomRepositoryMock.Verify(
                r => r.IsRoomNameInUseAsync(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()),
                Times.Never);
            _roomRepositoryMock.Verify(r => r.AddAsync(It.IsAny<Room>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
