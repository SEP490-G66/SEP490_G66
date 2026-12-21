using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Roles
{
    // OZ-ROLE-04 UpdateRole
    [Trait("Tab", "OZ-ROLE-04")]
    public class UpdateRoleTests : RoleTestBase
    {
        // OZ-ROLE-04 UpdateRole UTC012
        // [UTC012] Type: Normal
        // Pre-conditions: Can connect with server
        //   Role Id "role-1" "Doctor" exists with description "Bac si"
        // Input: Id="role-1"
        //   Description="Bac si nha khoa"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateRoleAsync_ShouldUpdateDescription_WhenRoleExists()
        {
            // Arrange
            var existing = CreateExistingRole(description: "Bac si");
            var request = new UpdateRoleRequest { Description = "Bac si nha khoa" };
            var refreshed = CreateSampleRoleResponse(description: "Bac si nha khoa");
            refreshed.UpdatedAt = DateTimeOffset.Parse("2026-11-16T07:00:00Z");

            _roleManagerMock
                .Setup(m => m.FindByIdAsync(ValidRoleId))
                .ReturnsAsync(existing);
            _roleManagerMock
                .Setup(m => m.UpdateAsync(It.IsAny<ApplicationRole>()))
                .ReturnsAsync(IdentityResult.Success);
            _roleRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoleId))
                .ReturnsAsync(refreshed);

            // Act
            var result = await _service.UpdateRoleAsync(ValidRoleId, request);

            // Assert
            result.Id.Should().Be(ValidRoleId);
            result.Name.Should().Be(ValidRoleName);
            result.Description.Should().Be("Bac si nha khoa");
            result.UpdatedAt.Should().Be(refreshed.UpdatedAt);

            _roleManagerMock.Verify(
                m => m.UpdateAsync(It.Is<ApplicationRole>(r =>
                    r.Id == ValidRoleId
                    && r.Description == "Bac si nha khoa"
                    && r.UpdatedAt != null)),
                Times.Once);
            _roleRepositoryMock.Verify(r => r.GetByIdAsync(ValidRoleId), Times.Once);
        }

        // OZ-ROLE-04 UpdateRole UTC013
        // [UTC013] Type: Normal
        // Pre-conditions: Can connect with server
        //   Role Id "role-1" "Doctor" exists with description "Bac si"
        // Input: Id="role-1"
        //   Description="   "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateRoleAsync_ShouldStoreNullDescription_WhenDescriptionIsBlank()
        {
            // Arrange
            var existing = CreateExistingRole(description: "Bac si");
            var request = new UpdateRoleRequest { Description = "   " };
            var refreshed = CreateSampleRoleResponse(description: null);
            refreshed.UpdatedAt = DateTimeOffset.Parse("2026-11-16T07:05:00Z");

            _roleManagerMock
                .Setup(m => m.FindByIdAsync(ValidRoleId))
                .ReturnsAsync(existing);
            _roleManagerMock
                .Setup(m => m.UpdateAsync(It.IsAny<ApplicationRole>()))
                .ReturnsAsync(IdentityResult.Success);
            _roleRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoleId))
                .ReturnsAsync(refreshed);

            // Act
            var result = await _service.UpdateRoleAsync(ValidRoleId, request);

            // Assert
            result.Description.Should().BeNull();
            _roleManagerMock.Verify(
                m => m.UpdateAsync(It.Is<ApplicationRole>(r => r.Description == null)),
                Times.Once);
        }

        // OZ-ROLE-04 UpdateRole UTC014
        // [UTC014] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Role Id "role-1" "Doctor" exists with description "Bac si"
        // Input: Id="role-1"
        //   Description="  Mo ta moi  "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateRoleAsync_ShouldTrimDescription_WhenValueHasSurroundingWhitespace()
        {
            // Arrange
            var existing = CreateExistingRole(description: "Bac si");
            var request = new UpdateRoleRequest { Description = "  Mo ta moi  " };
            var refreshed = CreateSampleRoleResponse(description: "Mo ta moi");
            refreshed.UpdatedAt = DateTimeOffset.Parse("2026-11-16T07:10:00Z");

            _roleManagerMock
                .Setup(m => m.FindByIdAsync(ValidRoleId))
                .ReturnsAsync(existing);
            _roleManagerMock
                .Setup(m => m.UpdateAsync(It.IsAny<ApplicationRole>()))
                .ReturnsAsync(IdentityResult.Success);
            _roleRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoleId))
                .ReturnsAsync(refreshed);

            // Act
            var result = await _service.UpdateRoleAsync(ValidRoleId, request);

            // Assert
            result.Description.Should().Be("Mo ta moi");
            _roleManagerMock.Verify(
                m => m.UpdateAsync(It.Is<ApplicationRole>(r => r.Description == "Mo ta moi")),
                Times.Once);
        }

        // OZ-ROLE-04 UpdateRole UTC015
        // [UTC015] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   No role with Id "missing-role-id"
        // Input: Id="missing-role-id"
        //   Description="Anything"
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Role not found."
        [Fact]
        public async Task UpdateRoleAsync_ShouldThrowNotFound_WhenRoleDoesNotExist()
        {
            // Arrange
            const string missingId = "missing-role-id";
            var request = new UpdateRoleRequest { Description = "Anything" };

            _roleManagerMock
                .Setup(m => m.FindByIdAsync(missingId))
                .ReturnsAsync((ApplicationRole?)null);

            // Act
            var act = () => _service.UpdateRoleAsync(missingId, request);

            // Assert
            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.RoleMessage.RoleNotFound);
            _roleManagerMock.Verify(m => m.UpdateAsync(It.IsAny<ApplicationRole>()), Times.Never);
            _roleRepositoryMock.Verify(r => r.GetByIdAsync(It.IsAny<string>()), Times.Never);
        }

        private static ApplicationRole CreateExistingRole(string? description)
        {
            return new ApplicationRole(ValidRoleName)
            {
                Id = ValidRoleId,
                Description = description,
                IsActive = true,
                CreatedAt = DateTimeOffset.Parse("2026-11-01T00:00:00Z"),
                UpdatedAt = null
            };
        }
    }
}
