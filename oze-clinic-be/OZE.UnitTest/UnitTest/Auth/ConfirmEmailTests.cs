using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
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

namespace OZE.UnitTest.Services.Auth
{
    [Trait("Tab", "OZ-AUTH-08")]
    public class ConfirmEmailTests : AuthServiceTestBase
    {
        // OZ-AUTH-08 ConfirmEmail UTC052
        // [UTC052] Type: Normal
        // Pre-conditions: Can connect with server
        //   User "user-1" exists
        // Input: userId="user-1"
        //   code=(URL-encoded) "identity-email-token"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ConfirmEmailAsync_WithValidCode_ShouldConfirmEmail()
        {
            // Arrange
            var user = ActiveUser();
            SetupFindById(user);
            _userManagerMock.Setup(m => m.ConfirmEmailAsync(user, RawEmailToken)).ReturnsAsync(IdentityResult.Success);

            // Act
            var result = await _authService.ConfirmEmailAsync(UserId, EncodeForLink(RawEmailToken));

            // Assert: the code from the link is decoded before it reaches Identity
            result.Success.Should().BeTrue();
            _userManagerMock.Verify(m => m.ConfirmEmailAsync(user, RawEmailToken), Times.Once);
        }

        // OZ-AUTH-08 ConfirmEmail UTC053
        // [UTC053] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   User "user-1" not found
        // Input: userId="user-1"
        //   code=(URL-encoded) "identity-email-token"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "The confirmation link is invalid or has expired"
        [Fact]
        public async Task ConfirmEmailAsync_WhenUserNotFound_ShouldFail()
        {
            // Arrange
            SetupFindById(null);

            // Act
            var result = await _authService.ConfirmEmailAsync(UserId, EncodeForLink(RawEmailToken));

            // Assert
            // The same answer as a bad code, so the link does not tell which accounts exist
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.InvalidConfirmationLink);
            _userManagerMock.Verify(m => m.ConfirmEmailAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
        }

        // OZ-AUTH-08 ConfirmEmail UTC054
        // [UTC054] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   User "user-1" exists
        //   Confirmation code is wrong or already used
        // Input: userId="user-1"
        //   code=(URL-encoded) "identity-email-token"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Email confirmation failed" ("Invalid token.")
        [Fact]
        public async Task ConfirmEmailAsync_WhenIdentityRejectsCode_ShouldReturnIdentityErrors()
        {
            // Arrange: the code is well formed but wrong or already used
            var user = ActiveUser();
            SetupFindById(user);
            _userManagerMock
                .Setup(m => m.ConfirmEmailAsync(user, RawEmailToken))
                .ReturnsAsync(IdentityResult.Failed(new IdentityError { Code = "InvalidToken", Description = "Invalid token." }));

            // Act
            var result = await _authService.ConfirmEmailAsync(UserId, EncodeForLink(RawEmailToken));

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be("Email confirmation failed");
            result.Errors.Should().Contain("Invalid token.");
        }
    }
}
