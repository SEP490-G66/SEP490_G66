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
    [Trait("Tab", "OZ-ME-02")]
    public class UpdateProfileTests : UserServiceTestBase
    {
        // the phone number is not a Vietnamese mobile number
        // OZ-ME-02 UpdateProfile UTC004
        [Fact]
        public async Task UpdateProfileAsync_InvalidPhone_ReturnsInvalidPhone()
        {
            var result = await _userService.UpdateProfileAsync(UserId, ValidUpdateRequest(phone: "12345"), BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.InvalidPhone);
            _userManagerMock.Verify(m => m.FindByIdAsync(It.IsAny<string>()), Times.Never);
        }

        // a date of birth one day after today (clinic time) is rejected
        // OZ-ME-02 UpdateProfile UTC005
        [Fact]
        public async Task UpdateProfileAsync_DateOfBirthTomorrow_ReturnsDateOfBirthInvalid()
        {
            var tomorrow = ClinicToday().AddDays(1);

            var result = await _userService.UpdateProfileAsync(UserId, ValidUpdateRequest(dateOfBirth: tomorrow), BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.DateOfBirthInvalid);
        }

        // a date of birth equal to today (clinic time) is still accepted
        // OZ-ME-02 UpdateProfile UTC006
        [Fact]
        public async Task UpdateProfileAsync_DateOfBirthToday_ReturnsTooYoung()
        {
            ArrangeUserAndPatient();

            var result = await _userService.UpdateProfileAsync(UserId, ValidUpdateRequest(dateOfBirth: ClinicToday()), BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.PatientMessage.TooYoungToBook);
        }

        [Fact]
        public async Task UpdateProfileAsync_DateOfBirthExactlyThreeYearsAgo_SavesProfile()
        {
            ArrangeUserAndPatient();

            var result = await _userService.UpdateProfileAsync(UserId, ValidUpdateRequest(dateOfBirth: ClinicToday().AddYears(-3)), BaseUrl);

            result.Success.Should().BeTrue();
            result.Message.Should().Be(ErrorConstants.ProfileMessage.ProfileUpdated);
        }

        // the email has an invalid format
        // OZ-ME-02 UpdateProfile UTC007
        [Fact]
        public async Task UpdateProfileAsync_InvalidEmail_ReturnsEmailInvalid()
        {
            var result = await _userService.UpdateProfileAsync(UserId, ValidUpdateRequest(email: "not-an-email"), BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.EmailInvalid);
        }

        // the logged-in account no longer exists
        // OZ-ME-02 UpdateProfile UTC008
        [Fact]
        public async Task UpdateProfileAsync_UserNotFound_ReturnsUserNotFound()
        {
            _userManagerMock.Setup(m => m.FindByIdAsync(UserId)).ReturnsAsync((ApplicationUser?)null);

            var result = await _userService.UpdateProfileAsync(UserId, ValidUpdateRequest(), BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.UserNotFound);
        }

        // the account has no patient record (for example a staff account)
        // OZ-ME-02 UpdateProfile UTC009
        [Fact]
        public async Task UpdateProfileAsync_PatientNotLinked_ReturnsPatientNotLinked()
        {
            _userManagerMock.Setup(m => m.FindByIdAsync(UserId)).ReturnsAsync(NewUser());
            _patientRepositoryMock.Setup(r => r.GetByUserIdAsync(UserId)).ReturnsAsync((Patient?)null);

            var result = await _userService.UpdateProfileAsync(UserId, ValidUpdateRequest(), BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ProfileMessage.PatientNotLinked);
        }
    }
}
