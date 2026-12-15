using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Moq;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Me
{
    [Trait("Tab", "OZ-ME-03")]
    public class ResendConfirmEmailTests : UserServiceTestBase
    {
        // a confirmed email needs no link
        // OZ-ME ResendConfirmationEmail UTC015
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

        // Unconfirmed email, but the confirmation email cannot be sent (sending is off)
        // OZ-ME ResendConfirmationEmail UTC016
        [Fact]
        public async Task ResendEmailConfirmationAsync_UnconfirmedEmailSendingOff_ReturnsLinkNotSent()
        {
            var user = NewUser();
            user.EmailConfirmed = false;
            _userManagerMock.Setup(m => m.FindByIdAsync(UserId)).ReturnsAsync(user);
            _emailSenderMock
                .Setup(e => e.TrySendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(new OZE.Common.Models.EmailSendResult { Configured = true, Sent = false });

            var result = await _userService.ResendEmailConfirmationAsync(UserId, BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ProfileMessage.EmailChangeLinkNotSent);
        }
    }
}
