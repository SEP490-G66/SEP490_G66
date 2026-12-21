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
    [Trait("Tab", "OZ-AUTH-09")]
    public class ForgotPasswordTests : AuthServiceTestBase
    {
        // OZ-AUTH-09 ForgotPassword UTC055
        // [UTC055] Type: Normal
        // Pre-conditions: Can connect with server
        //   Patient account with phone "0912345678" is active
        //   Phone number was never verified (registered by email)
        // Input: Identifier="0912345678"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ForgotPasswordAsync_WhenPatientPhoneNeverConfirmed_ShouldNotSendCode()
        {
            // Arrange: a patient who signed up by email; whoever holds the phone they typed may not be them
            var user = ActiveUser();
            user.PhoneNumberConfirmed = false;
            SetupFindByPhone(user);
            _userManagerMock.Setup(m => m.IsInRoleAsync(user, RoleConstants.PatientRole)).ReturnsAsync(true);

            // Act
            var result = await _authService.ForgotPasswordAsync(new ForgotPasswordRequest { Identifier = Phone });

            // Assert
            result.Success.Should().BeTrue();
            VerifyNothingSentAndNoSessionSaved();
        }

        // OZ-AUTH-09 ForgotPassword UTC056
        // [UTC056] Type: Abnormal
        // Pre-conditions: Can connect with server
        // Input: Identifier="patient@oze.vn"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Password reset is only available via phone number."
        [Fact]
        public async Task ForgotPasswordAsync_WithEmail_ShouldFailPhoneOnly()
        {
            // Act
            var result = await _authService.ForgotPasswordAsync(new ForgotPasswordRequest { Identifier = Email });

            // Assert: password reset is SMS-only
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.PasswordResetPhoneOnly);
            _emailSenderMock.Verify(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            _smsSenderMock.Verify(s => s.SendSmsAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        // OZ-AUTH-09 ForgotPassword UTC057
        // [UTC057] Type: Normal
        // Pre-conditions: Can connect with server
        //   Active account with phone "0912345678"
        // Input: Identifier="0912345678"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ForgotPasswordAsync_WithPhone_ShouldSendCodeBySmsToNormalizedNumber()
        {
            // Arrange
            SetupFindByPhone(ActiveUser());

            // Act
            var result = await _authService.ForgotPasswordAsync(new ForgotPasswordRequest { Identifier = Phone });

            // Assert: the SMS goes to the +84 form, never by email
            result.Success.Should().BeTrue();
            result.Data!.VerificationMethod.Should().Be(VerificationMethodConstants.Sms);
            _smsSenderMock.Verify(s => s.SendSmsAsync(NormalizedPhone, It.IsAny<string>()), Times.Once);
            _emailSenderMock.Verify(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            _passwordResetStoreMock.Verify(s => s.Save(It.IsAny<PasswordResetSession>(), It.IsAny<TimeSpan>()), Times.Once);
        }

        // OZ-AUTH-09 ForgotPassword UTC058
        // [UTC058] Type: Normal
        // Pre-conditions: Can connect with server
        //   Active account with phone "0912345678"
        // Input: Identifier="0912345678"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ForgotPasswordAsync_ShouldMaskWhereTheCodeWasSent()
        {
            // Arrange
            SetupFindByPhone(ActiveUser());

            // Act
            var byPhone = await _authService.ForgotPasswordAsync(new ForgotPasswordRequest { Identifier = Phone });

            // Assert: the full number is never sent back
            byPhone.Data!.MaskedDestination.Should().NotBe(NormalizedPhone).And.Contain("*");
        }

        // OZ-AUTH-09 ForgotPassword UTC059
        // [UTC059] Type: Abnormal
        // Pre-conditions: Can connect with server
        // Input: Identifier="abc123"
        //   Identifier="091234567"
        //   Identifier="0112345678"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Phone number is invalid. Please check again."
        [Fact]
        public async Task ForgotPasswordAsync_WithInvalidPhone_ShouldFailWithoutQueryingDatabase()
        {
            foreach (var phone in new[] { "abc123", "091234567", "0112345678" })
            {
                // Act
                var result = await _authService.ForgotPasswordAsync(new ForgotPasswordRequest { Identifier = phone });

                // Assert
                result.Success.Should().BeFalse();
                result.Message.Should().Be(ErrorConstants.AuthMessage.InvalidPhone);
                _registrationRepositoryMock.Verify(r => r.FindUserByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>()), Times.Never);
                _smsSenderMock.Verify(s => s.SendSmsAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
                _passwordResetStoreMock.Verify(s => s.Save(It.IsAny<PasswordResetSession>(), It.IsAny<TimeSpan>()), Times.Never);
            }
        }
    }
}
