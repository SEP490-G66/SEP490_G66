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
    [Trait("Tab", "OZ-AUTH-04")]
    public class LoginTests : AuthServiceTestBase
    {
        // OZ-AUTH-04 Login UTC025
        // [UTC025] Type: Normal
        // Pre-conditions: Can connect with server
        //   Account active, email/phone confirmed
        //   Access token lifetime configured = 30 minutes
        // Input: identifier="patient@oze.vn"
        //   password="Test@123"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task LoginAsync_WithCorrectEmailAndPassword_ShouldReturnTokens()
        {
            // Arrange
            var user = ActiveUser();
            SetupFindByEmail(user);
            SetupPasswordCheck(user, SignInResult.Success);

            // Act
            var result = await _authService.LoginAsync(new LoginRequest { Identifier = Email, Password = Password });

            // Assert
            result.Success.Should().BeTrue();
            result.Data!.Token.Should().Be(AccessToken);
            result.Data.RefreshToken.Should().Be(RefreshToken);
            result.Data.FullName.Should().Be(UserFullName);
            result.Data.Role.Should().Be(UserRole);
        }

        // OZ-AUTH-04 Login UTC026
        // [UTC026] Type: Normal
        // Pre-conditions: Can connect with server
        //   Account active, email/phone confirmed
        //   Access token lifetime configured = 30 minutes
        // Input: identifier="patient@oze.vn"
        //   password="Test@123"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task LoginAsync_WhenSuccessful_ShouldSaveRefreshTokenValidForSevenDays()
        {
            // Arrange
            var user = ActiveUser();
            SetupFindByEmail(user);
            SetupPasswordCheck(user, SignInResult.Success);
            UserRefreshToken? saved = null;
            _refreshTokenRepositoryMock
                .Setup(r => r.AddAsync(It.IsAny<UserRefreshToken>()))
                .Callback<UserRefreshToken>(t => saved = t);

            // Act
            await _authService.LoginAsync(new LoginRequest { Identifier = Email, Password = Password });

            // Assert
            saved.Should().NotBeNull();
            saved!.UserId.Should().Be(user.Id);
            saved.RefreshToken.Should().Be(RefreshToken);
            saved.ExpiryDate.Should().BeCloseTo(DateTimeOffset.UtcNow.AddDays(7), TimeSpan.FromMinutes(1));
            _refreshTokenRepositoryMock.Verify(r => r.SaveChangesAsync(), Times.Once);
        }

        // OZ-AUTH-04 Login UTC027
        // [UTC027] Type: Normal
        // Pre-conditions: Can connect with server
        //   Account active, email/phone confirmed
        //   Access token lifetime configured = 30 minutes
        // Input: identifier="patient@oze.vn"
        //   password="Test@123"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task LoginAsync_WhenSuccessful_AccessTokenShouldExpireAfterConfiguredMinutes()
        {
            // Arrange
            var user = ActiveUser();
            SetupFindByEmail(user);
            SetupPasswordCheck(user, SignInResult.Success);

            // Act
            var result = await _authService.LoginAsync(new LoginRequest { Identifier = Email, Password = Password });

            // Assert: the service was built with ExpiresInMinutes = 30
            result.Data!.ExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(30), TimeSpan.FromMinutes(1));
        }

        // OZ-AUTH-04 Login UTC028
        // [UTC028] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Account active, email/phone confirmed
        //   Access token lifetime not configured (default 60 minutes)
        // Input: identifier="patient@oze.vn"
        //   password="Test@123"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task LoginAsync_WhenExpiryNotConfigured_AccessTokenShouldExpireAfterSixtyMinutes()
        {
            // Arrange
            var service = CreateService(jwtExpiresInMinutes: 0);
            var user = ActiveUser();
            SetupFindByEmail(user);
            SetupPasswordCheck(user, SignInResult.Success);

            // Act
            var result = await service.LoginAsync(new LoginRequest { Identifier = Email, Password = Password });

            // Assert
            result.Data!.ExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(60), TimeSpan.FromMinutes(1));
        }

        // OZ-AUTH-04 Login UTC029
        // [UTC029] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Account active, email/phone confirmed
        // Input: identifier="  patient@oze.vn  "
        //   password="Test@123"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task LoginAsync_WithSpacesAroundEmail_ShouldTrimAndSucceed()
        {
            // Arrange
            var user = ActiveUser();
            SetupFindByEmail(user);
            SetupPasswordCheck(user, SignInResult.Success);

            // Act
            var result = await _authService.LoginAsync(new LoginRequest { Identifier = $"  {Email}  ", Password = Password });

            // Assert
            result.Success.Should().BeTrue();
        }

        // OZ-AUTH-04 Login UTC030
        // [UTC030] Type: Normal
        // Pre-conditions: Can connect with server
        //   Account active, email/phone confirmed
        // Input: identifier="patient@oze.vn"
        //   password="Test@123"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task LoginAsync_ShouldLockAccountAfterTooManyFailures()
        {
            // Arrange
            var user = ActiveUser();
            SetupFindByEmail(user);
            SetupPasswordCheck(user, SignInResult.Success);

            // Act
            var result = await _authService.LoginAsync(new LoginRequest { Identifier = Email, Password = Password });

            // Assert: lockoutOnFailure must be true so repeated wrong passwords lock the account
            result.Success.Should().BeTrue();
            _signInManagerMock.Verify(s => s.CheckPasswordSignInAsync(user, Password, true), Times.Once);
        }

        // OZ-AUTH-04 Login UTC031
        // [UTC031] Type: Normal
        // Pre-conditions: Can connect with server
        //   Staff account (not a patient) with email "patient@oze.vn"
        //   Email/phone not confirmed
        // Input: identifier="patient@oze.vn"
        //   password="Test@123"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task LoginAsync_StaffWithUnconfirmedContact_ShouldStillBeAbleToLogIn()
        {
            // Arrange: only patients go through OTP registration, so a staff account is never "pending"
            var user = PendingRegistrationUser();
            SetupFindByEmail(user);
            _userManagerMock.Setup(m => m.IsInRoleAsync(user, RoleConstants.PatientRole)).ReturnsAsync(false);
            SetupPasswordCheck(user, SignInResult.Success);

            // Act
            var result = await _authService.LoginAsync(new LoginRequest { Identifier = Email, Password = Password });

            // Assert
            result.Success.Should().BeTrue();
        }

        // OZ-AUTH-04 Login UTC032
        // [UTC032] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   No account with email "patient@oze.vn"
        // Input: identifier="patient@oze.vn"
        //   password="Test@123"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Invalid login, please check again"
        [Fact]
        public async Task LoginAsync_WhenEmailNotFound_ShouldReturnInvalidLogin()
        {
            // Arrange
            SetupFindByEmail(null);

            // Act
            var result = await _authService.LoginAsync(new LoginRequest { Identifier = Email, Password = Password });

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.InvalidLogin);
            result.Code.Should().Be(ErrorConstants.AuthCode.InvalidCredentials);
            VerifyPasswordNeverChecked();
            VerifyNoTokenIssued();
        }

        // OZ-AUTH-04 Login UTC033
        // [UTC033] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   No account with phone "0912345678"
        // Input: identifier="0912345678"
        //   password="Test@123"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Invalid login, please check again"
        [Fact]
        public async Task LoginAsync_WhenPhoneNotFound_ShouldReturnInvalidLogin()
        {   
            // Arrange
            _registrationRepositoryMock
                .Setup(r => r.FindUserByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>()))
                .ReturnsAsync((ApplicationUser?)null);

            // Act
            var result = await _authService.LoginAsync(new LoginRequest { Identifier = "0912345678", Password = Password });

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.InvalidLogin);
            result.Code.Should().Be(ErrorConstants.AuthCode.InvalidCredentials);
            VerifyPasswordNeverChecked();
        }
    }
}
