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
    [Trait("Tab", "OZ-ME-05")]
    public class ResendPhoneOtpTests : UserServiceTestBase
    {
        // the OTP session does not exist
        // OZ-ME-05 ResendPhoneOtp UTC024
        // [UTC024] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   Phone-change session "session-1" not found
        // Input: SessionId="session-1"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "OTP has expired. Please update your profile again."
        [Fact]
        public async Task ResendPhoneOtpAsync_SessionNotFound_ReturnsOtpExpired()
        {
            _pendingProfileUpdateStoreMock.Setup(s => s.Get(SessionId)).Returns((PendingProfileUpdate?)null);

            var result = await _userService.ResendPhoneOtpAsync(UserId, new ResendOtpRequest { SessionId = SessionId });

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ProfileMessage.OtpExpired);
        }

        // asking again 59 seconds after the last code (cooldown 60 s) is too soon
        // OZ-ME-05 ResendPhoneOtp UTC025
        // [UTC025] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   Phone-change session "session-1" is pending (new phone "+84987654321")
        //   Last OTP sent 59 seconds ago (wait time 60 seconds)
        // Input: SessionId="session-1"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Please wait before requesting another OTP."
        [Fact]
        public async Task ResendPhoneOtpAsync_BeforeCooldown_ReturnsOtpResendTooSoon()
        {
            ArrangePendingUpdate(p => p.LastSentAt = DateTime.UtcNow.AddSeconds(-59));

            var result = await _userService.ResendPhoneOtpAsync(UserId, new ResendOtpRequest { SessionId = SessionId });

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.OtpResendTooSoon);
            _smsSenderMock.Verify(s => s.SendSmsAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        // the security stamp changed, so the session is ended
        // OZ-ME-05 ResendPhoneOtp UTC026
        // [UTC026] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   Phone-change session "session-1" is pending (new phone "+84987654321")
        //   Last OTP sent 2 minutes ago
        //   Password or contact of "user-1" changed after the OTP was sent
        // Input: SessionId="session-1"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "OTP has expired. Please update your profile again."
        [Fact]
        public async Task ResendPhoneOtpAsync_SecurityStampChanged_RemovesSession()
        {
            var (user, _) = ArrangeUserAndPatient();
            ArrangePendingUpdate();
            user.SecurityStamp = "stamp-changed";

            var result = await _userService.ResendPhoneOtpAsync(UserId, new ResendOtpRequest { SessionId = SessionId });

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ProfileMessage.OtpExpired);
            _pendingProfileUpdateStoreMock.Verify(s => s.Remove(SessionId), Times.Once);
        }

        // the SMS provider fails; the previous OTP stays valid
        // OZ-ME-05 ResendPhoneOtp UTC027
        // [UTC027] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   Phone-change session "session-1" is pending (new phone "+84987654321")
        //   Last OTP sent 2 minutes ago
        //   SMS service unavailable
        // Input: SessionId="session-1"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Could not send the OTP. Please try again later."
        [Fact]
        public async Task ResendPhoneOtpAsync_SmsFails_KeepsPreviousOtp()
        {
            ArrangeUserAndPatient();
            var update = ArrangePendingUpdate();
            var previousHash = update.OtpHash;
            _smsSenderMock.Setup(s => s.SendSmsAsync(It.IsAny<string>(), It.IsAny<string>())).ThrowsAsync(new Exception("SMS down"));

            var result = await _userService.ResendPhoneOtpAsync(UserId, new ResendOtpRequest { SessionId = SessionId });

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.OtpSendFailed);
            update.OtpHash.Should().Be(previousHash);
            _pendingProfileUpdateStoreMock.Verify(s => s.Save(It.IsAny<PendingProfileUpdate>(), It.IsAny<TimeSpan>()), Times.Never);
        }
    }
}
