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
    [Trait("Tab", "OZ-AUTH-07")]
    public class ChangePasswordTests : AuthServiceTestBase
    {
        // OZ-AUTH-07 ChangePassword UTC046
        // [UTC046] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged into the system ("user-1")
        // Input: currentPassword="Old@1234"
        //   newPassword="New@1234"
        //   confirmPassword="New@1234"
        //   refreshToken=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ChangePasswordAsync_WithValidRequest_ShouldChangePasswordAndSignOutAllDevices()
        {
            // Arrange: no current refresh token → every device must sign in again
            var user = ActiveUser();
            SetupFindById(user);
            SetupIdentityChangePassword(user, IdentityResult.Success);

            // Act
            var result = await _authService.ChangePasswordAsync(UserId, ValidChangeRequest());

            // Assert
            result.Success.Should().BeTrue();
            _userManagerMock.Verify(m => m.ChangePasswordAsync(user, CurrentPassword, NewPassword), Times.Once);
            _refreshTokenRepositoryMock.Verify(r => r.RevokeUserTokensAsync(UserId), Times.Once);
            _refreshTokenRepositoryMock.Verify(
                r => r.RevokeUserTokensExceptAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            _refreshTokenRepositoryMock.Verify(r => r.SaveChangesAsync(), Times.Once);
        }

        // OZ-AUTH-07 ChangePassword UTC047
        // [UTC047] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   Refresh token "current-device-token" belongs to user-1 and is active
        // Input: currentPassword="Old@1234"
        //   newPassword="New@1234"
        //   confirmPassword="New@1234"
        //   refreshToken="current-device-token"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ChangePasswordAsync_WithCurrentRefreshToken_ShouldKeepThisDeviceAndSignOutOthers()
        {
            // Arrange: BR-104 — keep the session that just changed the password
            const string currentRefreshToken = "current-device-token";
            var user = ActiveUser();
            SetupFindById(user);
            SetupIdentityChangePassword(user, IdentityResult.Success);
            _refreshTokenRepositoryMock
                .Setup(r => r.GetActiveTokenAsync(currentRefreshToken))
                .ReturnsAsync(new UserRefreshToken { UserId = UserId, RefreshToken = currentRefreshToken });

            var request = ValidChangeRequest();
            request.RefreshToken = currentRefreshToken;

            // Act
            var result = await _authService.ChangePasswordAsync(UserId, request);

            // Assert
            result.Success.Should().BeTrue();
            _refreshTokenRepositoryMock.Verify(
                r => r.RevokeUserTokensExceptAsync(UserId, currentRefreshToken), Times.Once);
            _refreshTokenRepositoryMock.Verify(r => r.RevokeUserTokensAsync(It.IsAny<string>()), Times.Never);
            _refreshTokenRepositoryMock.Verify(r => r.SaveChangesAsync(), Times.Once);
        }

        // OZ-AUTH-07 ChangePassword UTC048
        // [UTC048] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   Refresh token "other-user-token" is unknown or belongs to another user
        // Input: currentPassword="Old@1234"
        //   newPassword="New@1234"
        //   confirmPassword="New@1234"
        //   refreshToken="other-user-token"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ChangePasswordAsync_WithForeignOrUnknownRefreshToken_ShouldSignOutAllDevices()
        {
            // Arrange: token missing or belonging to someone else → revoke everything
            const string foreignToken = "other-user-token";
            var user = ActiveUser();
            SetupFindById(user);
            SetupIdentityChangePassword(user, IdentityResult.Success);
            _refreshTokenRepositoryMock
                .Setup(r => r.GetActiveTokenAsync(foreignToken))
                .ReturnsAsync(new UserRefreshToken { UserId = "other-user", RefreshToken = foreignToken });

            var request = ValidChangeRequest();
            request.RefreshToken = foreignToken;

            // Act
            var result = await _authService.ChangePasswordAsync(UserId, request);

            // Assert
            result.Success.Should().BeTrue();
            _refreshTokenRepositoryMock.Verify(r => r.RevokeUserTokensAsync(UserId), Times.Once);
            _refreshTokenRepositoryMock.Verify(
                r => r.RevokeUserTokensExceptAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        // OZ-AUTH-07 ChangePassword UTC049
        // [UTC049] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged into the system ("user-1")
        // Input: currentPassword="Old@1234"
        //   newPassword="New@1234"
        //   confirmPassword="Other@1234"
        //   refreshToken=null
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "New password and confirmation password do not match"
        [Fact]
        public async Task ChangePasswordAsync_WhenConfirmPasswordDoesNotMatch_ShouldFail()
        {
            // Arrange
            SetupFindById(ActiveUser());
            var request = ValidChangeRequest();
            request.ConfirmPassword = "Other@1234";

            // Act
            var result = await _authService.ChangePasswordAsync(UserId, request);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.PasswordMismatch);
            VerifyPasswordNeverChanged();
        }

        // OZ-AUTH-07 ChangePassword UTC050
        // [UTC050] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   Current password of user-1 is not "Old@1234"
        // Input: currentPassword="Old@1234"
        //   newPassword="New@1234"
        //   confirmPassword="New@1234"
        //   refreshToken=null
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Change password failed" ("Incorrect password.")
        [Fact]
        public async Task ChangePasswordAsync_WhenCurrentPasswordIsWrong_ShouldReturnIdentityErrors()
        {
            // Arrange: Identity rejects the current password
            var user = ActiveUser();
            SetupFindById(user);
            SetupIdentityChangePassword(user, IdentityResult.Failed(
                new IdentityError { Code = "PasswordMismatch", Description = "Incorrect password." }));

            // Act
            var result = await _authService.ChangePasswordAsync(UserId, ValidChangeRequest());

            // Assert: no device is signed out when nothing changed
            result.Success.Should().BeFalse();
            result.Message.Should().Be("Change password failed");
            result.Errors.Should().Contain("Incorrect password.");
            VerifyDevicesNeverSignedOut();
        }

        // OZ-AUTH-07 ChangePassword UTC051
        // [UTC051] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   New password "New@1234" does not meet the password policy
        // Input: currentPassword="Old@1234"
        //   newPassword="New@1234"
        //   confirmPassword="New@1234"
        //   refreshToken=null
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Change password failed" ("Passwords must have at least one digit.")
        [Fact]
        public async Task ChangePasswordAsync_WhenNewPasswordBreaksPolicy_ShouldReturnIdentityErrors()
        {
            // Arrange: Identity rejects a weak new password
            var user = ActiveUser();
            SetupFindById(user);
            SetupIdentityChangePassword(user, IdentityResult.Failed(
                new IdentityError { Code = "PasswordRequiresDigit", Description = "Passwords must have at least one digit." }));

            // Act
            var result = await _authService.ChangePasswordAsync(UserId, ValidChangeRequest());

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be("Change password failed");
            result.Errors.Should().Contain("Passwords must have at least one digit.");
            VerifyDevicesNeverSignedOut();
        }
    }
}
