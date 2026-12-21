using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Me
{
    [Trait("Tab", "OZ-ME-01")]
    public class GetProfileTests : UserServiceTestBase
    {
        // a patient account returns the details from the patient record
        // OZ-ME-01 GetProfile UTC001
        // [UTC001] Type: Normal
        // Pre-conditions: Can connect with server
        //   Account "user-1" exists, linked to patient record "Nguyen Van A"
        // Input: userId="user-1"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetUserProfileAsync_PatientUser_ReturnsPatientDetails()
        {
            var user = new ApplicationUser { Id = UserId, Email = Email, PhoneNumber = "+84912345678" };
            var patient = new Patient
            {
                UserId = UserId,
                FullName = "Nguyen Van A",
                PhoneNumber = "+84912345678",
                DateOfBirth = new DateOnly(2000, 1, 15),
                Gender = "Male",
                Address = "Ha Noi"
            };
            _userManagerMock.Setup(m => m.FindByIdAsync(UserId)).ReturnsAsync(user);
            _patientRepositoryMock.Setup(r => r.GetByUserIdAsync(UserId)).ReturnsAsync(patient);

            var result = await _userService.GetUserProfileAsync(UserId);

            result.Should().NotBeNull();
            result!.Id.Should().Be(UserId);
            result.Email.Should().Be(Email);
            result.FullName.Should().Be("Nguyen Van A");
            result.PhoneNumber.Should().Be("+84912345678");
            result.DateOfBirth.Should().Be(new DateOnly(2000, 1, 15));
            result.Gender.Should().Be("Male");
            result.Address.Should().Be("Ha Noi");
            result.Roles.Should().ContainSingle().Which.Should().Be(PatientRole);
        }

        // a staff account has no patient record, so the name comes from the staff profile
        // OZ-ME-01 GetProfile UTC002
        // [UTC002] Type: Normal
        // Pre-conditions: Can connect with server
        //   Staff account "user-1" (Doctor "Tran Thi B"), no patient record
        // Input: userId="user-1"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetUserProfileAsync_StaffUser_ReturnsStaffNameWithoutPatientDetails()
        {
            var user = new ApplicationUser
            {
                Id = UserId,
                Email = "doctor@oze.vn",
                PhoneNumber = "+84987654321",
                StaffProfile = new StaffProfile { FullName = "Tran Thi B" }
            };
            _userManagerMock.Setup(m => m.FindByIdAsync(UserId)).ReturnsAsync(user);
            _userManagerMock.Setup(m => m.Users).Returns(new List<ApplicationUser> { user }.AsQueryable());
            _userManagerMock.Setup(m => m.GetRolesAsync(user)).ReturnsAsync(new List<string> { "Doctor" });
            _patientRepositoryMock.Setup(r => r.GetByUserIdAsync(UserId)).ReturnsAsync((Patient?)null);

            var result = await _userService.GetUserProfileAsync(UserId);

            result.Should().NotBeNull();
            result!.FullName.Should().Be("Tran Thi B");
            result.PhoneNumber.Should().Be("+84987654321");
            result.DateOfBirth.Should().BeNull();
            result.Gender.Should().BeNull();
            result.Address.Should().BeNull();
            result.Roles.Should().ContainSingle().Which.Should().Be("Doctor");
        }

        // an unknown user id returns null (the controller turns it into 404)
        // OZ-ME-01 GetProfile UTC003
        // [UTC003] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   No account with id "unknown-user"
        // Input: userId="unknown-user"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetUserProfileAsync_UserNotFound_ReturnsNull()
        {
            _userManagerMock.Setup(m => m.FindByIdAsync("unknown-user")).ReturnsAsync((ApplicationUser?)null);

            var result = await _userService.GetUserProfileAsync("unknown-user");

            result.Should().BeNull();
            _patientRepositoryMock.Verify(r => r.GetByUserIdAsync(It.IsAny<string>()), Times.Never);
        }
    }
}
