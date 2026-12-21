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
    // OZ-STAFF-03 CreateStaff
    [Trait("Tab", "OZ-STAFF-03")]
    public class CreateStaffTests : StaffTestBase
    {
        // OZ-STAFF-03 CreateStaff UTC008
        // [UTC008] Type: Normal
        // Pre-conditions: Can connect with server
        //   Email, phone and license not used
        // Input: FullName="Nguyen Van A"
        //   Email="doctor@oze.vn"
        //   PhoneNumber="0912345678"
        //   Role="Doctor"
        //   Specialization="Nha khoa tong quat"
        //   LicenseNumber="BS-001"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateStaffAsync_ShouldCreateDoctor_WhenRequestIsValid()
        {
            // Arrange
            var request = ValidDoctorRequest();
            SetupCreateUniquenessPasses();
            SetupCreateAccountSucceeds();

            // Act
            var result = await _service.CreateStaffAsync(request);

            // Assert
            result.FullName.Should().Be(ValidFullName);
            result.Email.Should().Be(ValidStaffEmail);
            result.PhoneNumber.Should().Be(ValidE164Phone);
            result.Role.Should().Be(RoleConstants.DoctorRole);
            result.Specialization.Should().Be("Nha khoa tong quat");
            result.LicenseNumber.Should().Be("BS-001");
            result.IsActive.Should().BeTrue();
            result.UserId.Should().NotBeNullOrEmpty();

            _userManagerMock.Verify(
                m => m.CreateAsync(
                    It.Is<ApplicationUser>(u =>
                        u.Email == ValidStaffEmail
                        && u.UserName == ValidStaffEmail
                        && u.PhoneNumber == ValidE164Phone
                        && u.StaffProfile != null
                        && u.StaffProfile.FullName == ValidFullName
                        && u.StaffProfile.LicenseNumber == "BS-001"
                        && u.StaffProfile.IsActive),
                    It.IsAny<string>()),
                Times.Once);
            _userManagerMock.Verify(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), RoleConstants.DoctorRole), Times.Once);
            result.TemporaryPassword.Should().NotBeNullOrWhiteSpace();
        }

        // OZ-STAFF-03 CreateStaff UTC009
        // [UTC009] Type: Normal
        // Pre-conditions: Can connect with server
        //   Email and phone not used
        // Input: FullName="Tran Thi B"
        //   Email="reception@oze.vn"
        //   PhoneNumber="0987654321"
        //   Role="Receptionist"
        //   Specialization="ShouldBeIgnored"
        //   LicenseNumber="ShouldBeIgnored"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateStaffAsync_ShouldClearDoctorFields_WhenRoleIsReceptionist()
        {
            // Arrange
            var request = new CreateStaffRequest
            {
                FullName = "Tran Thi B",
                Email = "reception@oze.vn",
                PhoneNumber = "0987654321",
                Role = RoleConstants.ReceptionistRole,
                Specialization = "ShouldBeIgnored",
                LicenseNumber = "ShouldBeIgnored"
            };
            SetupCreateUniquenessPasses();
            SetupCreateAccountSucceeds();

            // Act
            var result = await _service.CreateStaffAsync(request);

            // Assert
            result.Role.Should().Be(RoleConstants.ReceptionistRole);
            result.Specialization.Should().BeNull();
            result.LicenseNumber.Should().BeNull();
            result.PhoneNumber.Should().Be("+84987654321");
            _userManagerMock.Verify(
                m => m.CreateAsync(
                    It.Is<ApplicationUser>(u =>
                        u.StaffProfile!.Specialization == null
                        && u.StaffProfile.LicenseNumber == null),
                    It.IsAny<string>()),
                Times.Once);
            _staffRepositoryMock.Verify(
                r => r.IsLicenseNumberInUseAsync(It.IsAny<string>(), It.IsAny<int>()),
                Times.Never);
        }

        // OZ-STAFF-03 CreateStaff UTC010
        // [UTC010] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Email and license not used
        // Input: FullName="  Nguyen Van A  "
        //   Email="  doctor@oze.vn  "
        //   Specialization="  Nha khoa tong quat  "
        //   LicenseNumber="  BS-001  "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateStaffAsync_ShouldTrimTextFields_WhenValuesHaveSurroundingWhitespace()
        {
            // Arrange
            var request = new CreateStaffRequest
            {
                FullName = "  Nguyen Van A  ",
                Email = "  doctor@oze.vn  ",
                PhoneNumber = ValidLocalPhone,
                Role = RoleConstants.DoctorRole,
                Specialization = "  Nha khoa tong quat  ",
                LicenseNumber = "  BS-001  "
            };
            SetupCreateUniquenessPasses();
            SetupCreateAccountSucceeds();

            // Act
            var result = await _service.CreateStaffAsync(request);

            // Assert
            result.FullName.Should().Be(ValidFullName);
            result.Email.Should().Be(ValidStaffEmail);
            result.Specialization.Should().Be("Nha khoa tong quat");
            result.LicenseNumber.Should().Be("BS-001");
            _userManagerMock.Verify(m => m.FindByEmailAsync(ValidStaffEmail), Times.Once);
        }

        // OZ-STAFF-03 CreateStaff UTC011
        // [UTC011] Type: Abnormal
        // Pre-conditions: Can connect with server
        // Input: PhoneNumber="abc"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Phone number is invalid. Please check again."
        [Fact]
        public async Task CreateStaffAsync_ShouldThrowBadRequest_WhenPhoneIsInvalid()
        {
            // Arrange
            var request = ValidDoctorRequest();
            request.PhoneNumber = "abc";

            // Act
            var act = () => _service.CreateStaffAsync(request);

            // Assert
            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.AuthMessage.InvalidPhone);
            _userManagerMock.Verify(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
        }

        // OZ-STAFF-03 CreateStaff UTC012
        // [UTC012] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Phone already used
        // Input: PhoneNumber="0912345678"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Phone number already exists in the system."
        [Fact]
        public async Task CreateStaffAsync_ShouldThrowBadRequest_WhenPhoneAlreadyExists()
        {
            // Arrange
            var request = ValidDoctorRequest();
            _userManagerMock
                .Setup(m => m.FindByEmailAsync(ValidStaffEmail))
                .ReturnsAsync((ApplicationUser?)null);
            _registrationRepositoryMock
                .Setup(r => r.FindUserByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>()))
                .ReturnsAsync(CreateSampleUser(userId: "other-user"));

            // Act
            var act = () => _service.CreateStaffAsync(request);

            // Assert
            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.StaffMessage.PhoneExist);
            _userManagerMock.Verify(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
        }

        // OZ-STAFF-03 CreateStaff UTC013
        // [UTC013] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Create account fails
        // Input: FullName="Nguyen Van A"
        //   Email="doctor@oze.vn"
        //   PhoneNumber="0912345678"
        //   Role="Doctor"
        //   Specialization="Nha khoa tong quat"
        //   LicenseNumber="BS-001"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Create staff failed"
        [Fact]
        public async Task CreateStaffAsync_ShouldThrowBadRequest_WhenIdentityCreateFails()
        {
            // Arrange
            var request = ValidDoctorRequest();
            SetupCreateUniquenessPasses();
            _userManagerMock
                .Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
                .ReturnsAsync(IdentityResult.Failed());

            // Act
            var act = () => _service.CreateStaffAsync(request);

            // Assert
            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.StaffMessage.CreateFailed);
            // Account create failed before a temporary password could be returned
        }

        private static CreateStaffRequest ValidDoctorRequest()
        {
            return new CreateStaffRequest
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
