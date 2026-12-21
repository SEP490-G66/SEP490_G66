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
        // OZ-ME-03 ResendConfirmationEmail UTC015
        // [UTC015] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Account "user-1" exists with email "patient@oze.vn"
        //   Email "patient@oze.vn" is already confirmeds
        // Input: userId="user-1"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "There is no email waiting for confirmation"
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

        // Unconfirmed email, but the confirmation email fails to send
        // OZ-ME-03 ResendConfirmationEmail UTC016
        // [UTC016] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Account "user-1" exists, email "patient@oze.vn" not confirmed yet
        //   Sending the confirmation email fails
        // Input: userId="user-1"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Profile saved, but the confirmation email could not be sent. Please try again later"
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
