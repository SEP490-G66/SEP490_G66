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
    [Trait("Tab", "OZ-AUTH-10")]
    public class VerifyResetOtpTests : AuthServiceTestBase
    {
        // OZ-AUTH-10 VerifyResetOtp UTC063
        // [UTC063] Type: Normal
        // Pre-conditions: Can connect with server
        //   Reset session exists, not expired
        // Input: SessionId="reset-session-1"
        //   Otp="123456"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task VerifyResetOtpAsync_WithCorrectOtp_ShouldUnlockPasswordReset()
        {
            // Arrange
            var session = NewResetSession();
            var user = ActiveUser();
            SetupResetSession(session);
            SetupFindById(user);
            _userManagerMock.Setup(m => m.GeneratePasswordResetTokenAsync(user)).ReturnsAsync(IdentityResetToken);

            // Act
            var result = await _authService.VerifyResetOtpAsync(ResetOtpRequest(CorrectOtp));

            // Assert: the session now carries what ResetPasswordAsync checks for
            result.Success.Should().BeTrue();
            session.IsOtpVerified.Should().BeTrue();
            session.ResetToken.Should().Be(IdentityResetToken);
            _passwordResetStoreMock.Verify(s => s.Save(session, It.IsAny<TimeSpan>()), Times.Once);
        }

        // OZ-AUTH-10 VerifyResetOtp UTC064
        // [UTC064] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Only 1 minute left on the code
        // Input: SessionId="reset-session-1"
        //   Otp="123456"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task VerifyResetOtpAsync_WithCorrectOtp_ShouldGiveFreshTimeToTypeNewPassword()
        {
            // Arrange: only 1 minute left on the code
            var session = NewResetSession(expiresInMinutes: 1);
            var user = ActiveUser();
            SetupResetSession(session);
            SetupFindById(user);
            _userManagerMock.Setup(m => m.GeneratePasswordResetTokenAsync(user)).ReturnsAsync(IdentityResetToken);

            // Act
            await _authService.VerifyResetOtpAsync(ResetOtpRequest(CorrectOtp));

            // Assert
            session.ExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(OtpLifetimeMinutes), TimeSpan.FromSeconds(30));
        }

        // OZ-AUTH-10 VerifyResetOtp UTC065
        // [UTC065] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Reset session exists, not expired
        // Input: SessionId="reset-session-1"
        //   Otp=" 123456 "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task VerifyResetOtpAsync_WithSpacesAroundOtp_ShouldStillMatch()
        {
            // Arrange
            var session = NewResetSession();
            var user = ActiveUser();
            SetupResetSession(session);
            SetupFindById(user);
            _userManagerMock.Setup(m => m.GeneratePasswordResetTokenAsync(user)).ReturnsAsync(IdentityResetToken);

            // Act
            var result = await _authService.VerifyResetOtpAsync(ResetOtpRequest($" {CorrectOtp} "));

            // Assert
            result.Success.Should().BeTrue();
        }

        // OZ-AUTH-10 VerifyResetOtp UTC066
        // [UTC066] Type: Boundary
        // Pre-conditions: Can connect with server
        //   4 wrong attempts already (last attempt)
        // Input: SessionId="reset-session-1"
        //   Otp="000000"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "OTP is invalid. Please check again."
        [Fact]
        public async Task VerifyResetOtpAsync_WithWrongOtpOnLastAttempt_ShouldDeleteSession()
        {
            // Arrange: one attempt left
            SetupResetSession(NewResetSession(failedAttempts: MaxOtpAttempts - 1));

            // Act
            var result = await _authService.VerifyResetOtpAsync(ResetOtpRequest(WrongOtp));

            // Assert: the user must request a new code
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.InvalidOtp);
            _passwordResetStoreMock.Verify(s => s.Remove(ResetSessionId), Times.Once);
            _passwordResetStoreMock.Verify(s => s.Save(It.IsAny<PasswordResetSession>(), It.IsAny<TimeSpan>()), Times.Never);
        }

        // OZ-AUTH-10 VerifyResetOtp UTC067
        // [UTC067] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   5 wrong attempts already
        // Input: SessionId="reset-session-1"
        //   Otp="123456"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Password reset session is invalid or expired, please request a new code"
        [Fact]
        public async Task VerifyResetOtpAsync_AfterTooManyWrongAttempts_ShouldRejectEvenCorrectOtp()
        {
            // Arrange: someone already guessed 5 times
            SetupResetSession(NewResetSession(failedAttempts: MaxOtpAttempts));

            // Act
            var result = await _authService.VerifyResetOtpAsync(ResetOtpRequest(CorrectOtp));

            // Assert: guessing is blocked, so the right code no longer works either
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.ResetSessionInvalid);
            _passwordResetStoreMock.Verify(s => s.Remove(ResetSessionId), Times.Once);
            VerifyResetTokenNeverCreated();
        }

        // OZ-AUTH-10 VerifyResetOtp UTC068
        // [UTC068] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Reset session exists, not expired
        //   Account deleted
        // Input: SessionId="reset-session-1"
        //   Otp="123456"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "User not found in system"
        [Fact]
        public async Task VerifyResetOtpAsync_WhenUserDeleted_ShouldFailAndDeleteSession()
        {
            // Arrange: the code is right but the account no longer exists
            SetupResetSession(NewResetSession());
            SetupFindById(null);

            // Act
            var result = await _authService.VerifyResetOtpAsync(ResetOtpRequest(CorrectOtp));

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.UserNotFound);
            _passwordResetStoreMock.Verify(s => s.Remove(ResetSessionId), Times.Once);
            VerifyResetTokenNeverCreated();
        }
    }
}
