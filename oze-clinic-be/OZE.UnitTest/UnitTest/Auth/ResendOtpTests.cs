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
    [Trait("Tab", "OZ-AUTH-03")]
    public class ResendOtpTests : AuthServiceTestBase
    {
        // OZ-AUTH-03 ResendOtp UTC021
        // [UTC021] Type: Normal
        // Pre-conditions: Can connect with server
        //   Session exists, last code sent 2 minutes ago
        // Input: SessionId="register-session-1"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ResendOtpAsync_AfterCooldown_ShouldSendNewCodeAndRestartSession()
        {
            // Arrange: the old code was sent 2 minutes ago and was typed wrong twice
            var pending = NewPending(failedAttempts: 2, expiresInMinutes: 1);
            var oldHash = pending.OtpHash;
            SetupPending(pending);
            SetupUnverifiedAccount(UnverifiedAccount());

            // Act
            var result = await _authService.ResendOtpAsync(ResendRequest());

            // Assert: a new code, a fresh time window and a clean attempt counter
            result.Success.Should().BeTrue();
            pending.OtpHash.Should().NotBe(oldHash);
            pending.FailedAttempts.Should().Be(0);
            pending.LastSentAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(30));
            pending.ExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(OtpLifetimeMinutes), TimeSpan.FromSeconds(30));
            _smsSenderMock.Verify(s => s.SendSmsAsync(NormalizedPhone, It.IsAny<string>()), Times.Once);
            _pendingStoreMock.Verify(s => s.Save(pending, It.IsAny<TimeSpan>()), Times.Once);
        }

        // OZ-AUTH-03 ResendOtp UTC022
        // [UTC022] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Session exists, last code sent 10 seconds ago
        // Input: SessionId="register-session-1"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Please wait before requesting another OTP."
        [Fact]
        public async Task ResendOtpAsync_TooSoon_ShouldFail()
        {
            // Arrange: the last code was sent 10 seconds ago (cooldown is 60 seconds)
            SetupPending(NewPending(sentSecondsAgo: 10));

            // Act
            var result = await _authService.ResendOtpAsync(ResendRequest());
                
            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.OtpResendTooSoon);
            _smsSenderMock.Verify(s => s.SendSmsAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        // OZ-AUTH-03 ResendOtp UTC023
        // [UTC023] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Session not found
        // Input: SessionId="register-session-1"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "OTP has expired. Please register again."
        [Fact]
        public async Task ResendOtpAsync_WhenSessionNotFound_ShouldFail()
        {
            // Arrange
            SetupPending(null);

            // Act
            var result = await _authService.ResendOtpAsync(ResendRequest());

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.OtpExpired);
        }

        // OZ-AUTH-03 ResendOtp UTC024
        // [UTC024] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Session expired
        // Input: SessionId="register-session-1"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "OTP has expired. Please register again."
        [Fact]
        public async Task ResendOtpAsync_WhenSessionExpired_ShouldFail()
        {
            // Arrange
            SetupPending(NewPending(expiresInMinutes: -1));

            // Act
            var result = await _authService.ResendOtpAsync(ResendRequest());

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.OtpExpired);
            _smsSenderMock.Verify(s => s.SendSmsAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }
    }
}
