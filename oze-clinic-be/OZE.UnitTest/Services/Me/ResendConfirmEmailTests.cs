using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Moq;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Me
{
    // OZ-ME-03 ResendConfirmEmail and ConfirmEmailChange: an email is confirmed by the link sent to it
    [Trait("Tab", "OZ-ME-03")]
    public class ResendConfirmEmailTests : UserServiceTestBase
    {
        // UTCID01 (A): a confirmed email needs no link
        [Fact]
        public async Task ResendEmailConfirmationAsync_ConfirmedEmail_ReturnsNoEmailToConfirm()
        {
            var user = NewUser();
            user.EmailConfirmed = true;
            _userManagerMock.Setup(m => m.FindByIdAsync(UserId)).ReturnsAsync(user);

            var result = await _userService.ResendEmailConfirmationAsync(UserId, BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ProfileMessage.NoEmailToConfirm);
            _emailSenderMock.Verify(e => e.TrySendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        // UTCID02 (N): an email saved before links were sent gets one
        [Fact]
        public async Task ResendEmailConfirmationAsync_UnconfirmedEmail_SendsLink()
        {
            var user = NewUser();
            user.EmailConfirmed = false;
            _userManagerMock.Setup(m => m.FindByIdAsync(UserId)).ReturnsAsync(user);

            var result = await _userService.ResendEmailConfirmationAsync(UserId, BaseUrl);

            result.Success.Should().BeTrue();
            result.Message.Should().Be(ErrorConstants.ProfileMessage.ConfirmationEmailSent);
            _emailSenderMock.Verify(e => e.TrySendEmailAsync(Email, It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        // UTCID03 (N): the link changes the email of the account and of the patient record
        [Fact]
        public async Task ConfirmEmailChangeAsync_ValidLink_ChangesBothEmails()
        {
            var (user, patient) = ArrangeUserAndPatient();
            _userManagerMock.Setup(m => m.ChangeEmailAsync(user, "New@oze.vn", "change-token")).ReturnsAsync(IdentityResult.Success);

            var result = await _userService.ConfirmEmailChangeAsync(UserId, "New@oze.vn", Code("change-token"));

            result.Success.Should().BeTrue();
            result.Message.Should().Be(ErrorConstants.ProfileMessage.EmailChanged);
            patient.Email.Should().Be("new@oze.vn");
        }

        // UTCID04 (A): the email was taken by another account after the link was sent
        [Fact]
        public async Task ConfirmEmailChangeAsync_EmailTakenMeanwhile_ReturnsEmailExist()
        {
            ArrangeUserAndPatient();
            _userManagerMock.Setup(m => m.FindByEmailAsync("new@oze.vn")).ReturnsAsync(new ApplicationUser { Id = "someone-else" });

            var result = await _userService.ConfirmEmailChangeAsync(UserId, "new@oze.vn", Code("change-token"));

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.EmailExist);
            _userManagerMock.Verify(m => m.ChangeEmailAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        // UTCID05 (A): a wrong or old code is refused and nothing changes
        [Fact]
        public async Task ConfirmEmailChangeAsync_BadCode_ReturnsInvalidLink()
        {
            var (user, patient) = ArrangeUserAndPatient();
            _userManagerMock.Setup(m => m.ChangeEmailAsync(user, "new@oze.vn", It.IsAny<string>()))
                .ReturnsAsync(IdentityResult.Failed(new IdentityError { Code = "InvalidToken" }));

            var result = await _userService.ConfirmEmailChangeAsync(UserId, "new@oze.vn", Code("old-token"));

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.InvalidConfirmationLink);
        }

        private static string Code(string token) =>
            Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(token));
    }
}
