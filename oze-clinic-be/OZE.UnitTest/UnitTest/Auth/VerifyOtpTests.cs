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
    [Trait("Tab", "OZ-AUTH-02")]
    public class VerifyOtpTests : AuthServiceTestBase
    {
        // OZ-AUTH-02 VerifyOtp UTC012
        // [UTC012] Type: Normal
        // Pre-conditions: Can connect with server
        //   Registration session "register-session-1" is pending
        //   Account registered but not verified yet (locked until verified)
        //   No walk-in patient record with this phone
        // Input: SessionId="register-session-1"
        //   Otp="123456"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: "Create account success!"
        [Fact]
        public async Task VerifyOtpAsync_WithCorrectSmsCode_ShouldActivateAccountAndCreatePatient()
        {
            // Arrange
            var account = UnverifiedAccount();
            SetupPending(NewPending());
            SetupUnverifiedAccount(account);
            SetupWalkInPatients();
            SetupIdentityWritesSucceed();

            // Act
            var result = await _authService.VerifyOtpAsync(RegisterOtpRequest(CorrectOtp), BaseUrl);

            // Assert: the phone is verified, the account unlocked and a patient record created
            result.Success.Should().BeTrue();
            result.Message.Should().Be(ErrorConstants.AuthMessage.AccountCreated);
            account.PhoneNumberConfirmed.Should().BeTrue();
            account.LockoutEnd.Should().BeNull();
            account.Patient.Should().NotBeNull();
            account.Patient!.FullName.Should().Be("Nguyen Van A");
            account.Patient.PhoneNumber.Should().Be(NormalizedPhone);
            _userManagerMock.Verify(m => m.UpdateAsync(account), Times.Once);
            _pendingStoreMock.Verify(s => s.Remove(RegisterSessionId), Times.Once);
        }

        // OZ-AUTH-02 VerifyOtp UTC013
        // [UTC013] Type: Normal
        // Pre-conditions: Can connect with server
        //   Registration session "register-session-1" is pending
        //   Reception already created 1 walk-in patient record (Id 7) with phone "0912345678"
        // Input: SessionId="register-session-1"
        //   Otp="123456"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task VerifyOtpAsync_WithSmsCodeAndWalkInRecord_ShouldLinkExistingPatient()
        {
            // Arrange: the reception desk already created a record for this phone
            var account = UnverifiedAccount();
            var walkIn = new Patient { Id = 7, FullName = "Nguyen Van A", PhoneNumber = "0912345678" };
            SetupPending(NewPending());
            SetupUnverifiedAccount(account);
            SetupWalkInPatients(walkIn);
            SetupIdentityWritesSucceed();

            // Act
            var result = await _authService.VerifyOtpAsync(RegisterOtpRequest(CorrectOtp), BaseUrl);

            // Assert: the old record is reused instead of creating a duplicate
            result.Success.Should().BeTrue();
            walkIn.UserId.Should().Be(account.Id);
            walkIn.DateOfBirth.Should().Be(new DateOnly(2000, 1, 15));
            account.Patient.Should().BeNull();
        }

        // OZ-AUTH-02 VerifyOtp UTC014
        // [UTC014] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Registration session "register-session-1" is pending
        //   Reception already created 2 walk-in patient records (Id 7, Id 8) with this phone
        // Input: SessionId="register-session-1"
        //   Otp="123456"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "This phone number belongs to more than one patient record. Please contact the reception desk."
        [Fact]
        public async Task VerifyOtpAsync_WithSmsCodeAndSeveralWalkInRecords_ShouldAskForReceptionDesk()
        {
            // Arrange
            var account = UnverifiedAccount();
            SetupPending(NewPending());
            SetupUnverifiedAccount(account);
            SetupWalkInPatients(new Patient { Id = 7 }, new Patient { Id = 8 });
            SetupIdentityWritesSucceed();

            // Act
            var result = await _authService.VerifyOtpAsync(RegisterOtpRequest(CorrectOtp), BaseUrl);

            // Assert: the system cannot guess which record is theirs
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.MultiplePatientRecords);
            account.LockoutEnd.Should().Be(DateTimeOffset.MaxValue);
            _userManagerMock.Verify(m => m.UpdateAsync(It.IsAny<ApplicationUser>()), Times.Never);
        }

        // OZ-AUTH-02 VerifyOtp UTC015
        // [UTC015] Type: Normal
        // Pre-conditions: Can connect with server
        //   Registration session "register-session-1" is pending, created with VerificationMethod = Email (old session)
        //   1 walk-in patient record (Id 7) with this phone)
        // Input: SessionId="register-session-1"
        //   Otp="123456"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task VerifyOtpAsync_WithLegacyEmailPending_ShouldStillActivateByPhoneRules()
        {
            // Arrange: old email-method sessions still activate via phone linking rules (SMS-only registration)
            var account = UnverifiedAccount();
            var walkIn = new Patient { Id = 7, FullName = "Nguyen Van A" };
            SetupPending(NewPending(VerificationMethodConstants.Email));
            SetupUnverifiedAccount(account);
            SetupWalkInPatients(walkIn);
            SetupIdentityWritesSucceed();

            // Act
            var result = await _authService.VerifyOtpAsync(RegisterOtpRequest(CorrectOtp), BaseUrl);

            // Assert
            result.Success.Should().BeTrue();
            account.PhoneNumberConfirmed.Should().BeTrue();
            walkIn.UserId.Should().Be(account.Id);
        }

        // OZ-AUTH-02 VerifyOtp UTC016
        // [UTC016] Type: Normal
        // Pre-conditions: Can connect with server
        //   Registration session "register-session-1" is pending
        //   Account has email "patient@oze.vn"
        // Input: SessionId="register-session-1"
        //   Otp="123456"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task VerifyOtpAsync_WithSmsCodeAndEmail_ShouldNotSendEmailConfirmationLink()
        {
            // Arrange: the patient verified by SMS but also gave an email — no confirmation email is sent
            var account = UnverifiedAccount();
            account.Email = Email;
            SetupPending(NewPending());
            SetupUnverifiedAccount(account);
            SetupWalkInPatients();
            SetupIdentityWritesSucceed();

            // Act
            var result = await _authService.VerifyOtpAsync(RegisterOtpRequest(CorrectOtp), BaseUrl);

            // Assert
            result.Success.Should().BeTrue();
            _emailSenderMock.Verify(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        // OZ-AUTH-02 VerifyOtp UTC017
        // [UTC017] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Registration session "register-session-1" is pending
        //   4 wrong OTP attempts already (1 attempt left)
        // Input: SessionId="register-session-1"
        //   Otp="000000"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task VerifyOtpAsync_WithWrongCodeOnLastAttempt_ShouldDeleteSession()
        {
            // Arrange
            SetupPending(NewPending(failedAttempts: MaxOtpAttempts - 1));

            // Act
            var result = await _authService.VerifyOtpAsync(RegisterOtpRequest(WrongOtp), BaseUrl);

            // Assert
            result.Success.Should().BeFalse();
            _pendingStoreMock.Verify(s => s.Remove(RegisterSessionId), Times.Once);
            _pendingStoreMock.Verify(s => s.Save(It.IsAny<PendingRegistration>(), It.IsAny<TimeSpan>()), Times.Never);
        }

        // OZ-AUTH-02 VerifyOtp UTC018
        // [UTC018] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Registration session "register-session-1" is pending
        //   5 wrong OTP attempts already (no attempt left)
        // Input: SessionId="register-session-1"
        //   Otp="123456"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "OTP is invalid. Please check again."
        [Fact]
        public async Task VerifyOtpAsync_AfterTooManyWrongAttempts_ShouldRejectEvenCorrectCode()
        {
            // Arrange
            SetupPending(NewPending(failedAttempts: MaxOtpAttempts));

            // Act
            var result = await _authService.VerifyOtpAsync(RegisterOtpRequest(CorrectOtp), BaseUrl);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.InvalidOtp);
            _pendingStoreMock.Verify(s => s.Remove(RegisterSessionId), Times.Once);
            _userManagerMock.Verify(m => m.UpdateAsync(It.IsAny<ApplicationUser>()), Times.Never);
        }

        // OZ-AUTH-02 VerifyOtp UTC019
        // [UTC019] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Registration session "register-session-1" expired 1 minute ago
        // Input: SessionId="register-session-1"
        //   Otp="123456"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "OTP has expired. Please register again."
        [Fact]
        public async Task VerifyOtpAsync_WhenSessionNotFoundOrExpired_ShouldFail()
        {
            // Arrange
            SetupPending(NewPending(expiresInMinutes: -1));

            // Act
            var result = await _authService.VerifyOtpAsync(RegisterOtpRequest(CorrectOtp), BaseUrl);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.OtpExpired);
        }

        // OZ-AUTH-02 VerifyOtp UTC020
        // [UTC020] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Registration session "register-session-1" is pending
        //   Account already activated (phone verified, not locked)
        // Input: SessionId="register-session-1"
        //   Otp="123456"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "OTP has expired. Please register again."
        [Fact]
        public async Task VerifyOtpAsync_WhenAccountAlreadyActivated_ShouldNotActivateAgain()
        {
            // Arrange: the same code is used twice, the account is no longer pending
            var account = UnverifiedAccount();
            account.PhoneNumberConfirmed = true;
            account.LockoutEnd = null;
            SetupPending(NewPending());
            SetupUnverifiedAccount(account);

            // Act
            var result = await _authService.VerifyOtpAsync(RegisterOtpRequest(CorrectOtp), BaseUrl);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.OtpExpired);
            _pendingStoreMock.Verify(s => s.Remove(RegisterSessionId), Times.Once);
            _userManagerMock.Verify(m => m.UpdateAsync(It.IsAny<ApplicationUser>()), Times.Never);
        }
    }
}
