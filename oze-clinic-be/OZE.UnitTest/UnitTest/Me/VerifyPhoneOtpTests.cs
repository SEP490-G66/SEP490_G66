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
    [Trait("Tab", "OZ-ME-04")]
    public class VerifyPhoneOtpTests : UserServiceTestBase
    {
        // the OTP session does not exist
        // OZ-ME-04 VerifyPhoneOtp UTC017
        // [UTC017] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   Phone-change session "session-1" not found
        // Input: SessionId="session-1"
        //   Otp="123456"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "OTP has expired. Please update your profile again."
        [Fact]
        public async Task VerifyPhoneOtpAsync_SessionNotFound_ReturnsOtpExpired()
        {
            _pendingProfileUpdateStoreMock.Setup(s => s.Get(SessionId)).Returns((PendingProfileUpdate?)null);

            var result = await _userService.VerifyPhoneOtpAsync(UserId, VerifyRequest(Otp), BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ProfileMessage.OtpExpired);
        }

        // the session belongs to another account, so it is treated as expired
        // OZ-ME-04 VerifyPhoneOtp UTC018
        // [UTC018] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   Phone-change session "session-1" belongs to another account ("other-user")
        // Input: SessionId="session-1"
        //   Otp="123456"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "OTP has expired. Please update your profile again."
        [Fact]
        public async Task VerifyPhoneOtpAsync_SessionOfAnotherUser_ReturnsOtpExpired()
        {
            ArrangePendingUpdate(p => p.UserId = "other-user");

            var result = await _userService.VerifyPhoneOtpAsync(UserId, VerifyRequest(Otp), BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ProfileMessage.OtpExpired);
        }

        // the session expired one second ago
        // OZ-ME-04 VerifyPhoneOtp UTC019
        // [UTC019] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   Phone-change session "session-1" expired 1 second ago
        // Input: SessionId="session-1"
        //   Otp="123456"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "OTP has expired. Please update your profile again."
        [Fact]
        public async Task VerifyPhoneOtpAsync_SessionExpired_ReturnsOtpExpired()
        {
            ArrangePendingUpdate(p => p.ExpiresAt = DateTime.UtcNow.AddSeconds(-1));

            var result = await _userService.VerifyPhoneOtpAsync(UserId, VerifyRequest(Otp), BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ProfileMessage.OtpExpired);
        }

        // the password or contact changed after the OTP was sent (security stamp differs)
        // OZ-ME-04 VerifyPhoneOtp UTC020
        // [UTC020] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   Phone-change session "session-1" is pending (new phone "+84987654321")
        //   Password or contact of "user-1" changed after the OTP was sent
        // Input: SessionId="session-1"
        //   Otp="123456"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "OTP has expired. Please update your profile again."
        [Fact]
        public async Task VerifyPhoneOtpAsync_SecurityStampChanged_ReturnsOtpExpired()
        {
            var (user, _) = ArrangeUserAndPatient();
            ArrangePendingUpdate();
            user.SecurityStamp = "stamp-changed";

            var result = await _userService.VerifyPhoneOtpAsync(UserId, VerifyRequest(Otp), BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ProfileMessage.OtpExpired);
        }

        // the profile was saved again while the OTP was pending
        // OZ-ME-04 VerifyPhoneOtp UTC021
        // [UTC021] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   Phone-change session "session-1" is pending (new phone "+84987654321")
        //   Profile was saved again while the OTP was pending
        // Input: SessionId="session-1"
        //   Otp="123456"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Your profile was changed after this code was sent. Please make the change again"
        [Fact]
        public async Task VerifyPhoneOtpAsync_ProfileChangedMeanwhile_ReturnsProfileChangedMeanwhile()
        {
            var (_, patient) = ArrangeUserAndPatient();
            ArrangePendingUpdate();
            patient.UpdatedAt = PatientUpdatedAt.AddMinutes(1);

            var result = await _userService.VerifyPhoneOtpAsync(UserId, VerifyRequest(Otp), BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ProfileMessage.ProfileChangedMeanwhile);
        }

        // another account took the new phone number while the OTP was pending
        // OZ-ME-04 VerifyPhoneOtp UTC022
        // [UTC022] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   Phone-change session "session-1" is pending (new phone "+84987654321")
        //   Another account took phone "+84987654321" while the OTP was pending
        // Input: SessionId="session-1"
        //   Otp="123456"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Patient with phone number +84987654321 already exists in the system."
        [Fact]
        public async Task VerifyPhoneOtpAsync_PhoneTakenMeanwhile_ReturnsPhoneExist()
        {
            ArrangeUserAndPatient();
            ArrangePendingUpdate();
            _patientRepositoryMock
                .Setup(r => r.IsPhoneInUseAsync(It.IsAny<IReadOnlyCollection<string>>(), PatientId))
                .ReturnsAsync(true);

            var result = await _userService.VerifyPhoneOtpAsync(UserId, VerifyRequest(Otp), BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(string.Format(ErrorConstants.AuthMessage.PhoneExist, NewPhone));
        }

        // the correct OTP saves the new phone number as confirmed
        // OZ-ME-04 VerifyPhoneOtp UTC023
        // [UTC023] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-1"
        //   Phone-change session "session-1" is pending (new phone "+84987654321")
        // Input: SessionId="session-1"
        //   Otp=" 123456 "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: "Update profile success!"
        [Fact]
        public async Task VerifyPhoneOtpAsync_CorrectOtp_SavesNewPhone()
        {
            var (user, patient) = ArrangeUserAndPatient();
            ArrangePendingUpdate();

            var result = await _userService.VerifyPhoneOtpAsync(UserId, VerifyRequest($" {Otp} "), BaseUrl);

            result.Success.Should().BeTrue();
            result.Message.Should().Be(ErrorConstants.ProfileMessage.ProfileUpdated);
            result.Data!.PhoneNumber.Should().Be(NewPhone);
            user.PhoneNumber.Should().Be(NewPhone);
            user.PhoneNumberConfirmed.Should().BeTrue();
            user.SecurityStamp.Should().NotBe(SecurityStamp);
            patient.PhoneNumber.Should().Be(NewPhone);
            _pendingProfileUpdateStoreMock.Verify(s => s.Remove(SessionId), Times.Once);
        }
    }
}
