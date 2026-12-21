using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Staffs
{
    // OZ-STAFF-06 ActivateStaff
    [Trait("Tab", "OZ-STAFF-06")]
    public class ActivateStaffTests : StaffTestBase
    {
        // OZ-STAFF-06 ActivateStaff UTC026
        // [UTC026] Type: Normal
        // Pre-conditions: Can connect with server
        //   Staff "staff-user-1" is inactive
        //   Account locked
        // Input: UserId="staff-user-1"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ActivateStaffAsync_ShouldActivateStaff_WhenStaffIsInactive()
        {
            // Arrange
            var (user, staff) = SetupExistingStaff(role: RoleConstants.DoctorRole);
            staff.IsActive = false;
            user.LockoutEnabled = true;
            user.LockoutEnd = DateTimeOffset.MaxValue;
            user.AccessFailedCount = 3;
            _userManagerMock
                .Setup(m => m.UpdateAsync(user))
                .ReturnsAsync(IdentityResult.Success);

            // Act
            var result = await _service.ActivateStaffAsync(ValidUserId);

            // Assert
            result.UserId.Should().Be(ValidUserId);
            result.IsActive.Should().BeTrue();
            result.Role.Should().Be(RoleConstants.DoctorRole);
            result.UpdatedAt.Should().NotBeNull();
            staff.IsActive.Should().BeTrue();
            user.LockoutEnd.Should().BeNull();
            user.AccessFailedCount.Should().Be(0);
            _userManagerMock.Verify(m => m.UpdateAsync(user), Times.Once);
        }

        // OZ-STAFF-06 ActivateStaff UTC027
        // [UTC027] Type: Normal
        // Pre-conditions: Can connect with server
        //   Receptionist "staff-user-1" is inactive
        //   Account locked
        // Input: UserId="staff-user-1"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ActivateStaffAsync_ShouldActivateReceptionist_WhenStaffIsInactive()
        {
            // Arrange
            var (user, staff) = SetupExistingStaff(
                role: RoleConstants.ReceptionistRole,
                email: "reception@oze.vn",
                specialization: null,
                licenseNumber: null);
            staff.IsActive = false;
            user.LockoutEnd = DateTimeOffset.MaxValue;
            _userManagerMock
                .Setup(m => m.UpdateAsync(user))
                .ReturnsAsync(IdentityResult.Success);

            // Act
            var result = await _service.ActivateStaffAsync(ValidUserId);

            // Assert
            result.IsActive.Should().BeTrue();
            result.Role.Should().Be(RoleConstants.ReceptionistRole);
            result.Specialization.Should().BeNull();
            result.LicenseNumber.Should().BeNull();
            staff.IsActive.Should().BeTrue();
            user.LockoutEnd.Should().BeNull();
        }

        // OZ-STAFF-06 ActivateStaff UTC028
        // [UTC028] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Staff Id is empty
        // Input: UserId=""
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Staff not found."
        [Fact]
        public async Task ActivateStaffAsync_ShouldThrowNotFound_WhenUserIdIsEmptyStringBoundary()
        {
            // Arrange
            const string emptyId = "";
            _userManagerMock
                .Setup(m => m.FindByIdAsync(emptyId))
                .ReturnsAsync((ApplicationUser?)null);

            // Act
            var act = () => _service.ActivateStaffAsync(emptyId);

            // Assert
            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.StaffMessage.StaffNotFound);
            _userManagerMock.Verify(m => m.UpdateAsync(It.IsAny<ApplicationUser>()), Times.Never);
        }

        // OZ-STAFF-06 ActivateStaff UTC029
        // [UTC029] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   No account "missing-user"
        // Input: UserId="missing-user"
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Staff not found."
        [Fact]
        public async Task ActivateStaffAsync_ShouldThrowNotFound_WhenUserDoesNotExist()
        {
            // Arrange
            const string missingId = "missing-user";
            _userManagerMock
                .Setup(m => m.FindByIdAsync(missingId))
                .ReturnsAsync((ApplicationUser?)null);

            // Act
            var act = () => _service.ActivateStaffAsync(missingId);

            // Assert
            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.StaffMessage.StaffNotFound);
        }

        // OZ-STAFF-06 ActivateStaff UTC030
        // [UTC030] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Staff "staff-user-1" is active
        // Input: UserId="staff-user-1"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Cannot activate because staff is active."
        [Fact]
        public async Task ActivateStaffAsync_ShouldThrowBadRequest_WhenStaffAlreadyActive()
        {
            // Arrange
            SetupExistingStaff(role: RoleConstants.DoctorRole);

            // Act
            var act = () => _service.ActivateStaffAsync(ValidUserId);

            // Assert
            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.StaffMessage.AlreadyActive);
            _userManagerMock.Verify(m => m.UpdateAsync(It.IsAny<ApplicationUser>()), Times.Never);
        }

        // OZ-STAFF-06 ActivateStaff UTC031
        // [UTC031] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Staff "staff-user-1" is inactive
        //   Save fails
        // Input: UserId="staff-user-1"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Update staff failed"
        [Fact]
        public async Task ActivateStaffAsync_ShouldThrowBadRequest_WhenIdentityUpdateFails()
        {
            // Arrange
            var (user, staff) = SetupExistingStaff(role: RoleConstants.DoctorRole);
            staff.IsActive = false;
            _userManagerMock
                .Setup(m => m.UpdateAsync(user))
                .ReturnsAsync(IdentityResult.Failed());

            // Act
            var act = () => _service.ActivateStaffAsync(ValidUserId);

            // Assert
            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.StaffMessage.UpdateFailed);
        }
    }
}
