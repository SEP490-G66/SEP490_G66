using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Staffs
{
    // OZ-STAFF-05 DeactivateStaff
    [Trait("Tab", "OZ-STAFF-05")]
    public class DeactivateStaffTests : StaffTestBase
    {
        // OZ-STAFF-05 DeactivateStaff UTC020
        // [UTC020] Type: Normal
        // Pre-conditions: Can connect with server
        //   Staff "staff-user-1" is active
        //   No upcoming shifts or appointments
        // Input: UserId="staff-user-1"
        //   ManagerId="manager-user-1"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task DeactivateStaffAsync_ShouldDeactivateStaff_WhenStaffIsActive()
        {
            // Arrange
            var (user, staff) = SetupExistingStaff(role: RoleConstants.DoctorRole);
            _staffRepositoryMock
                .Setup(r => r.HasUpcomingWorkAsync(1, It.IsAny<DateOnly>(), It.IsAny<TimeOnly>()))
                .ReturnsAsync(false);
            _refreshTokenRepositoryMock
                .Setup(r => r.RevokeUserTokensAsync(ValidUserId))
                .Returns(Task.CompletedTask);
            _userManagerMock
                .Setup(m => m.UpdateAsync(user))
                .ReturnsAsync(IdentityResult.Success);

            // Act
            var result = await _service.DeactivateStaffAsync(ValidUserId, ManagerUserId);

            // Assert
            result.UserId.Should().Be(ValidUserId);
            result.IsActive.Should().BeFalse();
            result.Role.Should().Be(RoleConstants.DoctorRole);
            result.UpdatedAt.Should().NotBeNull();
            staff.IsActive.Should().BeFalse();
            user.LockoutEnabled.Should().BeTrue();
            user.LockoutEnd.Should().Be(DateTimeOffset.MaxValue);
            user.SecurityStamp.Should().NotBeNullOrEmpty();

            _refreshTokenRepositoryMock.Verify(r => r.RevokeUserTokensAsync(ValidUserId), Times.Once);
            _userManagerMock.Verify(m => m.UpdateAsync(user), Times.Once);
        }

        // OZ-STAFF-05 DeactivateStaff UTC021
        // [UTC021] Type: Normal
        // Pre-conditions: Can connect with server
        //   Staff "staff-user-1" is an active manager
        //   2 active managers
        // Input: UserId="staff-user-1"
        //   ManagerId="manager-user-1"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task DeactivateStaffAsync_ShouldDeactivateManager_WhenAnotherManagerRemains()
        {
            // Arrange
            var (user, _) = SetupExistingStaff(
                role: RoleConstants.ClinicManagerRole,
                email: "manager2@oze.vn",
                specialization: null,
                licenseNumber: null);
            _staffRepositoryMock
                .Setup(r => r.HasUpcomingWorkAsync(1, It.IsAny<DateOnly>(), It.IsAny<TimeOnly>()))
                .ReturnsAsync(false);
            _staffRepositoryMock
                .Setup(r => r.CountActiveStaffInRoleAsync(RoleConstants.ClinicManagerRole))
                .ReturnsAsync(2);
            _refreshTokenRepositoryMock
                .Setup(r => r.RevokeUserTokensAsync(ValidUserId))
                .Returns(Task.CompletedTask);
            _userManagerMock
                .Setup(m => m.UpdateAsync(user))
                .ReturnsAsync(IdentityResult.Success);

            // Act
            var result = await _service.DeactivateStaffAsync(ValidUserId, ManagerUserId);

            // Assert
            result.IsActive.Should().BeFalse();
            result.Role.Should().Be(RoleConstants.ClinicManagerRole);
            _staffRepositoryMock.Verify(
                r => r.CountActiveStaffInRoleAsync(RoleConstants.ClinicManagerRole),
                Times.Once);
        }

        // OZ-STAFF-05 DeactivateStaff UTC022
        // [UTC022] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Staff Id is empty
        // Input: UserId=""
        //   ManagerId="manager-user-1"
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Staff not found."
        [Fact]
        public async Task DeactivateStaffAsync_ShouldThrowNotFound_WhenUserIdIsEmptyStringBoundary()
        {
            // Arrange
            const string emptyId = "";
            _userManagerMock
                .Setup(m => m.FindByIdAsync(emptyId))
                .ReturnsAsync((ApplicationUser?)null);

            // Act
            var act = () => _service.DeactivateStaffAsync(emptyId, ManagerUserId);

            // Assert
            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.StaffMessage.StaffNotFound);
            _refreshTokenRepositoryMock.Verify(r => r.RevokeUserTokensAsync(It.IsAny<string>()), Times.Never);
        }

        // OZ-STAFF-05 DeactivateStaff UTC023
        // [UTC023] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Manager deactivates own account
        // Input: UserId="manager-user-1"
        //   ManagerId="manager-user-1"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "You cannot deactivate your own account."
        [Fact]
        public async Task DeactivateStaffAsync_ShouldThrowBadRequest_WhenManagerDeactivatesSelf()
        {
            // Arrange
            SetupExistingStaff(userId: ManagerUserId, role: RoleConstants.ClinicManagerRole);

            // Act
            var act = () => _service.DeactivateStaffAsync(ManagerUserId, ManagerUserId);

            // Assert
            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.StaffMessage.CannotDeactivateSelf);
            _refreshTokenRepositoryMock.Verify(r => r.RevokeUserTokensAsync(It.IsAny<string>()), Times.Never);
        }

        // OZ-STAFF-05 DeactivateStaff UTC024
        // [UTC024] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Staff "staff-user-1" is an active manager
        //   Only 1 active manager
        // Input: UserId="staff-user-1"
        //   ManagerId="manager-user-1"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The clinic must keep at least one active clinic manager"
        [Fact]
        public async Task DeactivateStaffAsync_ShouldThrowBadRequest_WhenDeactivatingLastManager()
        {
            // Arrange
            SetupExistingStaff(
                role: RoleConstants.ClinicManagerRole,
                specialization: null,
                licenseNumber: null);
            _staffRepositoryMock
                .Setup(r => r.HasUpcomingWorkAsync(1, It.IsAny<DateOnly>(), It.IsAny<TimeOnly>()))
                .ReturnsAsync(false);
            _staffRepositoryMock
                .Setup(r => r.CountActiveStaffInRoleAsync(RoleConstants.ClinicManagerRole))
                .ReturnsAsync(1);

            // Act
            var act = () => _service.DeactivateStaffAsync(ValidUserId, ManagerUserId);

            // Assert
            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.StaffMessage.LastManager);
            _refreshTokenRepositoryMock.Verify(r => r.RevokeUserTokensAsync(It.IsAny<string>()), Times.Never);
        }

        // OZ-STAFF-05 DeactivateStaff UTC025
        // [UTC025] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Staff "staff-user-1" is active
        //   Save fails
        // Input: UserId="staff-user-1"
        //   ManagerId="manager-user-1"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Update staff failed"
        [Fact]
        public async Task DeactivateStaffAsync_ShouldThrowBadRequest_WhenIdentityUpdateFails()
        {
            // Arrange
            var (user, _) = SetupExistingStaff(role: RoleConstants.DoctorRole);
            _staffRepositoryMock
                .Setup(r => r.HasUpcomingWorkAsync(1, It.IsAny<DateOnly>(), It.IsAny<TimeOnly>()))
                .ReturnsAsync(false);
            _refreshTokenRepositoryMock
                .Setup(r => r.RevokeUserTokensAsync(ValidUserId))
                .Returns(Task.CompletedTask);
            _userManagerMock
                .Setup(m => m.UpdateAsync(user))
                .ReturnsAsync(IdentityResult.Failed());

            // Act
            var act = () => _service.DeactivateStaffAsync(ValidUserId, ManagerUserId);

            // Assert
            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.StaffMessage.UpdateFailed);
        }
    }
}
