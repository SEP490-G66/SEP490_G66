using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Staffs
{
    // OZ-STAFF-04 UpdateStaff
    [Trait("Tab", "OZ-STAFF-04")]
    public class UpdateStaffTests : StaffTestBase
    {
        // OZ-STAFF-04 UpdateStaff UTC014
        // [UTC014] Type: Normal
        // Pre-conditions: Can connect with server
        //   Staff "staff-user-1" exists
        //   Email, phone and license not used
        // Input: UserId="staff-user-1"
        //   ManagerId="manager-user-1"
        //   FullName="Nguyen Van B"
        //   Email="doctor@oze.vn"
        //   PhoneNumber="0912345678"
        //   Role="Doctor"
        //   Specialization="Chinh nha"
        //   LicenseNumber="BS-002"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateStaffAsync_ShouldUpdateProfile_WhenRequestIsValid()
        {
            // Arrange
            SetupExistingStaff();
            SetupUpdateUniquenessPasses();
            SetupUpdateSaveSucceeds();

            var request = new UpdateStaffRequest
            {
                FullName = "Nguyen Van B",
                Email = ValidStaffEmail,
                PhoneNumber = ValidLocalPhone,
                Role = RoleConstants.DoctorRole,
                Specialization = "Chinh nha",
                LicenseNumber = "BS-002"
            };

            // Act
            var result = await _service.UpdateStaffAsync(ValidUserId, request, ManagerUserId);

            // Assert
            result.UserId.Should().Be(ValidUserId);
            result.FullName.Should().Be("Nguyen Van B");
            result.Email.Should().Be(ValidStaffEmail);
            result.PhoneNumber.Should().Be(ValidE164Phone);
            result.Role.Should().Be(RoleConstants.DoctorRole);
            result.Specialization.Should().Be("Chinh nha");
            result.LicenseNumber.Should().Be("BS-002");
            result.UpdatedAt.Should().NotBeNull();

            _userManagerMock.Verify(m => m.UpdateAsync(It.IsAny<ApplicationUser>()), Times.Once);
            _userManagerMock.Verify(m => m.RemoveFromRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
            _userManagerMock.Verify(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
            _staffRepositoryMock.Verify(
                r => r.HasUpcomingWorkAsync(It.IsAny<int>(), It.IsAny<DateOnly>(), It.IsAny<TimeOnly>()),
                Times.Never);
        }

        // OZ-STAFF-04 UpdateStaff UTC015
        // [UTC015] Type: Normal
        // Pre-conditions: Can connect with server
        //   Staff "staff-user-1" exists
        //   No upcoming shifts or appointments
        // Input: UserId="staff-user-1"
        //   Role="Receptionist"
        //   Specialization="Ignored"
        //   LicenseNumber="Ignored"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateStaffAsync_ShouldChangeRoleAndClearDoctorFields_WhenRoleBecomesReceptionist()
        {
            // Arrange
            SetupExistingStaff(role: RoleConstants.DoctorRole);
            SetupUpdateUniquenessPasses();
            SetupUpdateSaveSucceeds();
            _staffRepositoryMock
                .Setup(r => r.HasUpcomingWorkAsync(1, It.IsAny<DateOnly>(), It.IsAny<TimeOnly>()))
                .ReturnsAsync(false);

            var request = new UpdateStaffRequest
            {
                FullName = ValidFullName,
                Email = ValidStaffEmail,
                PhoneNumber = ValidLocalPhone,
                Role = RoleConstants.ReceptionistRole,
                Specialization = "Ignored",
                LicenseNumber = "Ignored"
            };

            // Act
            var result = await _service.UpdateStaffAsync(ValidUserId, request, ManagerUserId);

            // Assert
            result.Role.Should().Be(RoleConstants.ReceptionistRole);
            result.Specialization.Should().BeNull();
            result.LicenseNumber.Should().BeNull();
            _userManagerMock.Verify(m => m.RemoveFromRoleAsync(It.IsAny<ApplicationUser>(), RoleConstants.DoctorRole), Times.Once);
            _userManagerMock.Verify(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), RoleConstants.ReceptionistRole), Times.Once);
        }

        // OZ-STAFF-04 UpdateStaff UTC016
        // [UTC016] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Staff "staff-user-1" exists
        //   Email, phone and license not used
        // Input: UserId="staff-user-1"
        //   FullName="  Nguyen Van A  "
        //   Email="  doctor@oze.vn  "
        //   Specialization="  Nha khoa tong quat  "
        //   LicenseNumber="  BS-001  "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateStaffAsync_ShouldTrimTextFields_WhenValuesHaveSurroundingWhitespace()
        {
            // Arrange
            SetupExistingStaff();
            SetupUpdateUniquenessPasses();
            SetupUpdateSaveSucceeds();

            var request = new UpdateStaffRequest
            {
                FullName = "  Nguyen Van A  ",
                Email = "  doctor@oze.vn  ",
                PhoneNumber = ValidLocalPhone,
                Role = RoleConstants.DoctorRole,
                Specialization = "  Nha khoa tong quat  ",
                LicenseNumber = "  BS-001  "
            };

            // Act
            var result = await _service.UpdateStaffAsync(ValidUserId, request, ManagerUserId);

            // Assert
            result.FullName.Should().Be(ValidFullName);
            result.Email.Should().Be(ValidStaffEmail);
            result.Specialization.Should().Be("Nha khoa tong quat");
            result.LicenseNumber.Should().Be("BS-001");
            _userManagerMock.Verify(m => m.FindByEmailAsync(ValidStaffEmail), Times.Once);
        }

        // OZ-STAFF-04 UpdateStaff UTC017
        // [UTC017] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   No staff "missing-staff-id"
        // Input: UserId="missing-staff-id"
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Staff not found."
        [Fact]
        public async Task UpdateStaffAsync_ShouldThrowNotFound_WhenStaffDoesNotExist()
        {
            // Arrange
            const string missingId = "missing-staff-id";
            _userManagerMock
                .Setup(m => m.FindByIdAsync(missingId))
                .ReturnsAsync((ApplicationUser?)null);

            var request = ValidDoctorUpdateRequest();

            // Act
            var act = () => _service.UpdateStaffAsync(missingId, request, ManagerUserId);

            // Assert
            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.StaffMessage.StaffNotFound);
            _userManagerMock.Verify(m => m.UpdateAsync(It.IsAny<ApplicationUser>()), Times.Never);
        }

        // OZ-STAFF-04 UpdateStaff UTC018
        // [UTC018] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Staff "staff-user-1" exists
        //   Has upcoming shifts or appointments
        // Input: UserId="staff-user-1"
        //   Role="Receptionist"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This staff member still has shifts or appointments from now on; move or cancel them first"
        [Fact]
        public async Task UpdateStaffAsync_ShouldThrowBadRequest_WhenRoleChangeHasUpcomingWork()
        {
            // Arrange
            SetupExistingStaff(role: RoleConstants.DoctorRole);
            _staffRepositoryMock
                .Setup(r => r.HasUpcomingWorkAsync(1, It.IsAny<DateOnly>(), It.IsAny<TimeOnly>()))
                .ReturnsAsync(true);

            var request = new UpdateStaffRequest
            {
                FullName = ValidFullName,
                Email = ValidStaffEmail,
                PhoneNumber = ValidLocalPhone,
                Role = RoleConstants.ReceptionistRole
            };

            // Act
            var act = () => _service.UpdateStaffAsync(ValidUserId, request, ManagerUserId);

            // Assert
            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.StaffMessage.HasUpcomingWork);
            _userManagerMock.Verify(m => m.UpdateAsync(It.IsAny<ApplicationUser>()), Times.Never);
        }

        // OZ-STAFF-04 UpdateStaff UTC019
        // [UTC019] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Staff "staff-user-1" exists
        //   Save fails
        // Input: UserId="staff-user-1"
        //   FullName="Nguyen Van A"
        //   Email="doctor@oze.vn"
        //   PhoneNumber="0912345678"
        //   Role="Doctor"
        //   Specialization="Nha khoa tong quat"
        //   LicenseNumber="BS-001"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Update staff failed"
        [Fact]
        public async Task UpdateStaffAsync_ShouldThrowBadRequest_WhenIdentityUpdateFails()
        {
            // Arrange
            SetupExistingStaff();
            SetupUpdateUniquenessPasses();
            _userManagerMock
                .Setup(m => m.UpdateAsync(It.IsAny<ApplicationUser>()))
                .ReturnsAsync(IdentityResult.Failed());

            var request = ValidDoctorUpdateRequest();

            // Act
            var act = () => _service.UpdateStaffAsync(ValidUserId, request, ManagerUserId);

            // Assert
            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.StaffMessage.UpdateFailed);
        }

        private static UpdateStaffRequest ValidDoctorUpdateRequest()
        {
            return new UpdateStaffRequest
            {
                FullName = ValidFullName,
                Email = ValidStaffEmail,
                PhoneNumber = ValidLocalPhone,
                Role = RoleConstants.DoctorRole,
                Specialization = "Nha khoa tong quat",
                LicenseNumber = "BS-001"
            };
        }
    }
}
