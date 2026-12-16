using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Rooms
{
    // OZ-ROOM-05 DeleteRoom
    [Trait("Tab", "OZ-ROOM-05")]
    public class DeleteRoomTests : RoomTestBase
    {
        // OZ-ROOM-05 DeleteRoom UTC022
        [Fact]
        public async Task DeleteRoomAsync_ShouldRemoveRoom_WhenRoomIsNotInUse()
        {
            // Arrange
            var room = CreateSampleRoom();
            _roomRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(room);
            _roomRepositoryMock
                .Setup(r => r.IsRoomInUseAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            _roomRepositoryMock
                .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Act
            await _service.DeleteRoomAsync(ValidRoomId);

            // Assert
            _roomRepositoryMock.Verify(r => r.Remove(room), Times.Once);
            _roomRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
            _roomRepositoryMock.Verify(r => r.IsRoomInUseAsync(ValidRoomId, It.IsAny<CancellationToken>()), Times.Once);
        }

        // OZ-ROOM-05 DeleteRoom UTC023
        [Fact]
        public async Task DeleteRoomAsync_ShouldRemoveRoom_WhenIdIsMinimumPositiveBoundary()
        {
            // Arrange
            const int roomId = 1;
            var room = CreateSampleRoom(id: roomId);
            _roomRepositoryMock
                .Setup(r => r.GetByIdAsync(roomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(room);
            _roomRepositoryMock
                .Setup(r => r.IsRoomInUseAsync(roomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            _roomRepositoryMock
                .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Act
            await _service.DeleteRoomAsync(roomId);

            // Assert
            _roomRepositoryMock.Verify(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()), Times.Once);
            _roomRepositoryMock.Verify(r => r.Remove(room), Times.Once);
        }

        // OZ-ROOM-05 DeleteRoom UTC024
        [Fact]
        public async Task DeleteRoomAsync_ShouldThrowNotFound_WhenRoomDoesNotExist()
        {
            // Arrange
            const int missingId = 999;
            _roomRepositoryMock
                .Setup(r => r.GetByIdAsync(missingId, It.IsAny<CancellationToken>()))
                .ReturnsAsync((Room?)null);

            // Act
            var act = () => _service.DeleteRoomAsync(missingId);

            // Assert
            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.RoomMessage.RoomNotFound);
            _roomRepositoryMock.Verify(r => r.IsRoomInUseAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            _roomRepositoryMock.Verify(r => r.Remove(It.IsAny<Room>()), Times.Never);
            _roomRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
