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
    [Trait("Tab", "OZ-AUTH-05")]
    public class RefreshTokenTests : AuthServiceTestBase
    {
        // OZ-AUTH-05 RefreshToken UTC034
        // [UTC034] Type: Normal
        // Pre-conditions: Can connect with server
        //   Account active
        //   Refresh token "old-refresh-token" is active
        //   Access token lifetime configured = 30 minutes
        // Input: refreshToken="old-refresh-token"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task RefreshTokenAsync_WithActiveToken_ShouldReturnNewTokenPair()
        {
            // Arrange
            SetupOldToken(ActiveOldToken());
            SetupFindById(ActiveUser());

            // Act
            var result = await _authService.RefreshTokenAsync(OldTokenRequest());

            // Assert
            result.Success.Should().BeTrue();
            result.Data!.Token.Should().Be(AccessToken);
            result.Data.RefreshToken.Should().Be(RefreshToken);
            result.Data.FullName.Should().Be(UserFullName);
            result.Data.Role.Should().Be(UserRole);
        }

        // OZ-AUTH-05 RefreshToken UTC035
        // [UTC035] Type: Normal
        // Pre-conditions: Can connect with server
        //   Account active
        //   Refresh token "old-refresh-token" is active
        //   Access token lifetime configured = 30 minutes
        // Input: refreshToken="old-refresh-token"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task RefreshTokenAsync_WithActiveToken_ShouldRevokeOldToken()
        {
            // Arrange
            var oldToken = ActiveOldToken();
            SetupOldToken(oldToken);
            SetupFindById(ActiveUser());

            // Act
            await _authService.RefreshTokenAsync(OldTokenRequest());

            // Assert: the old token cannot be used again
            _refreshTokenRepositoryMock.Verify(r => r.TryRevokeAsync(oldToken.Id, It.IsAny<DateTimeOffset>()), Times.Once);
        }

        // OZ-AUTH-05 RefreshToken UTC036
        // [UTC036] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Account active
        //   Refresh token "old-refresh-token" is active
        //   Token is revoked by another request at the same moment
        // Input: refreshToken="old-refresh-token"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Refresh token is expiry or not found"
        [Fact]
        public async Task RefreshTokenAsync_WhenAnotherCallRevokedTheTokenFirst_ShouldFailWithoutNewToken()
        {
            // Arrange: two calls with the same token at once; the other one revoked it first
            var oldToken = ActiveOldToken();
            SetupOldToken(oldToken);
            _refreshTokenRepositoryMock.Setup(r => r.TryRevokeAsync(oldToken.Id, It.IsAny<DateTimeOffset>())).ReturnsAsync(false);
            SetupFindById(ActiveUser());

            // Act
            var result = await _authService.RefreshTokenAsync(OldTokenRequest());

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.InvalidRefreshToken);
            _refreshTokenRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserRefreshToken>()), Times.Never);
        }

        // OZ-AUTH-05 RefreshToken UTC037
        // [UTC037] Type: Normal
        // Pre-conditions: Can connect with server
        //   Account active
        //   Refresh token "old-refresh-token" is active
        //   Access token lifetime configured = 30 minutes
        // Input: refreshToken="old-refresh-token"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task RefreshTokenAsync_WithActiveToken_ShouldSaveNewTokenValidForSevenDays()
        {
            // Arrange
            SetupOldToken(ActiveOldToken());
            SetupFindById(ActiveUser());
            UserRefreshToken? saved = null;
            _refreshTokenRepositoryMock
                .Setup(r => r.AddAsync(It.IsAny<UserRefreshToken>()))
                .Callback<UserRefreshToken>(t => saved = t);

            // Act
            await _authService.RefreshTokenAsync(OldTokenRequest());

            // Assert
            saved.Should().NotBeNull();
            saved!.UserId.Should().Be(UserId);
            saved.RefreshToken.Should().Be(RefreshToken);
            saved.ExpiryDate.Should().BeCloseTo(DateTimeOffset.UtcNow.AddDays(7), TimeSpan.FromMinutes(1));
            _refreshTokenRepositoryMock.Verify(r => r.SaveChangesAsync(), Times.Once);
        }

        // OZ-AUTH-05 RefreshToken UTC038
        // [UTC038] Type: Normal
        // Pre-conditions: Can connect with server
        //   Account active
        //   Refresh token "old-refresh-token" is active
        //   Access token lifetime configured = 30 minutes
        // Input: refreshToken="old-refresh-token"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task RefreshTokenAsync_WithActiveToken_AccessTokenShouldExpireAfterConfiguredMinutes()
        {
            // Arrange
            SetupOldToken(ActiveOldToken());
            SetupFindById(ActiveUser());

            // Act
            var result = await _authService.RefreshTokenAsync(OldTokenRequest());

            // Assert: the service was built with ExpiresInMinutes = 30
            result.Data!.ExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(30), TimeSpan.FromMinutes(1));
        }

        // OZ-AUTH-05 RefreshToken UTC039
        // [UTC039] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Account active
        //   Refresh token "old-refresh-token" is active
        //   Access token lifetime not configured (default 60 minutes)
        // Input: refreshToken="old-refresh-token"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task RefreshTokenAsync_WhenExpiryNotConfigured_AccessTokenShouldExpireAfterSixtyMinutes()
        {
            // Arrange
            var service = CreateService(jwtExpiresInMinutes: 0);
            SetupOldToken(ActiveOldToken());
            SetupFindById(ActiveUser());

            // Act
            var result = await service.RefreshTokenAsync(OldTokenRequest());

            // Assert
            result.Data!.ExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(60), TimeSpan.FromMinutes(1));
        }

        // OZ-AUTH-05 RefreshToken UTC040
        // [UTC040] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Refresh token "old-refresh-token" is unknown, expired or revoked
        // Input: refreshToken="old-refresh-token"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Refresh token is expiry or not found"
        [Fact]
        public async Task RefreshTokenAsync_WithUnknownExpiredOrRevokedToken_ShouldFail()
        {
            // Arrange: the repository only returns tokens that are still active
            SetupOldToken(null);

            // Act
            var result = await _authService.RefreshTokenAsync(OldTokenRequest());

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.InvalidRefreshToken);
            _userManagerMock.Verify(m => m.FindByIdAsync(It.IsAny<string>()), Times.Never);
            VerifyNoTokenIssued();
        }
    }
}
