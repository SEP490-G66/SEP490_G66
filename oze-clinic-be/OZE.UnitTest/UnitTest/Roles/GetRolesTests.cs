using FluentAssertions;
using Moq;
using OZE.Common.Models;
using Xunit;

namespace OZE.UnitTest.Services.Roles
{
    // OZ-ROLE-01 GetRoles
    [Trait("Tab", "OZ-ROLE-01")]
    public class GetRolesTests : RoleTestBase
    {
        // OZ-ROLE-01 GetRoles UTC001
        // [UTC001] Type: Normal
        // Pre-conditions: Can connect with server
        //   2 roles in system: "Doctor" and "Nurse"
        // Input: Keyword=null
        //   IsActive=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetRolesAsync_ShouldReturnRoles_WhenRepositoryReturnsRoles()
        {
            // Arrange
            var query = new RoleQueryRequest();
            var roles = new List<RoleResponse>
            {
                CreateSampleRoleResponse(),
                CreateSampleRoleResponse("role-2", "Nurse", "Phu ta", true, 1)
            };

            _roleRepositoryMock
                .Setup(r => r.GetAllAsync(query))
                .ReturnsAsync(roles);

            // Act
            var result = await _service.GetRolesAsync(query);

            // Assert
            result.Should().HaveCount(2);
            result[0].Id.Should().Be(ValidRoleId);
            result[0].Name.Should().Be(ValidRoleName);
            result[0].Description.Should().Be("Bac si");
            result[0].IsActive.Should().BeTrue();
            result[0].UserCount.Should().Be(2);
            result[1].Name.Should().Be("Nurse");
            result[1].UserCount.Should().Be(1);
            _roleRepositoryMock.Verify(r => r.GetAllAsync(query), Times.Once);
        }

        // OZ-ROLE-01 GetRoles UTC002
        // [UTC002] Type: Normal
        // Pre-conditions: Can connect with server
        //   Role "Doctor" matches keyword "Doc" and is active
        // Input: Keyword="Doc"
        //   IsActive=true
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetRolesAsync_ShouldPassQueryFiltersToRepository_WhenFiltersProvided()
        {
            // Arrange
            var query = new RoleQueryRequest
            {
                Keyword = "Doc",
                IsActive = true
            };
            var roles = new List<RoleResponse> { CreateSampleRoleResponse() };

            _roleRepositoryMock
                .Setup(r => r.GetAllAsync(query))
                .ReturnsAsync(roles);

            // Act
            var result = await _service.GetRolesAsync(query);

            // Assert
            result.Should().HaveCount(1);
            result[0].Name.Should().Be(ValidRoleName);
            _roleRepositoryMock.Verify(
                r => r.GetAllAsync(
                    It.Is<RoleQueryRequest>(q => q.Keyword == "Doc" && q.IsActive == true)),
                Times.Once);
        }

        // OZ-ROLE-01 GetRoles UTC003
        // [UTC003] Type: Normal
        // Pre-conditions: Can connect with server
        //   No role matches keyword "KhongTonTai"
        // Input: Keyword="KhongTonTai"
        //   IsActive=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetRolesAsync_ShouldReturnEmptyList_WhenRepositoryReturnsNoRoles()
        {
            // Arrange
            var query = new RoleQueryRequest { Keyword = "KhongTonTai" };

            _roleRepositoryMock
                .Setup(r => r.GetAllAsync(query))
                .ReturnsAsync(new List<RoleResponse>());

            // Act
            var result = await _service.GetRolesAsync(query);

            // Assert
            result.Should().NotBeNull();
            result.Should().BeEmpty();
            _roleRepositoryMock.Verify(r => r.GetAllAsync(query), Times.Once);
        }
    }
}
