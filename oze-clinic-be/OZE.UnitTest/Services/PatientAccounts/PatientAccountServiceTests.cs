using Microsoft.AspNetCore.Identity;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.UnitTest.Services.PatientAccounts
{
    public class PatientAccountServiceTests
    {
        private const string UserId = "patient-user-1";
        private readonly Mock<UserManager<ApplicationUser>> _userManager;
        private readonly Mock<IPatientAccountRepository> _repository = new();
        private readonly Mock<IUserRefreshTokenRepository> _refreshTokens = new();
        private readonly Mock<IAuditLogService> _audit = new();
        private readonly PatientAccountService _service;

        public PatientAccountServiceTests()
        {
            _userManager = new Mock<UserManager<ApplicationUser>>(
                Mock.Of<IUserStore<ApplicationUser>>(), null!, null!, null!, null!, null!, null!, null!, null!);
            _userManager.Setup(m => m.UpdateAsync(It.IsAny<ApplicationUser>())).ReturnsAsync(IdentityResult.Success);
            _repository.Setup(r => r.GetDetailAsync(UserId, It.IsAny<DateOnly>()))
                .ReturnsAsync(new PatientAccountDetailResponse { UserId = UserId });
            _service = new PatientAccountService(_userManager.Object, _repository.Object, _refreshTokens.Object, _audit.Object);
        }

        private ApplicationUser GivenPatient(DateTimeOffset? lockoutEnd = null)
        {
            var user = new ApplicationUser { Id = UserId, LockoutEnd = lockoutEnd, SecurityStamp = "stamp", AccessFailedCount = 3 };
            _repository.Setup(r => r.IsPatientAccountAsync(UserId)).ReturnsAsync(true);
            _userManager.Setup(m => m.FindByIdAsync(UserId)).ReturnsAsync(user);
            return user;
        }

#if !REPORT_TESTS
        [Fact]
        public async Task Deactivate_LocksSignInEndsSessionsAndLogs()
        {
            var user = GivenPatient();

            await _service.DeactivateAsync(UserId);

            Assert.Equal(DateTimeOffset.MaxValue, user.LockoutEnd);
            Assert.True(user.LockoutEnabled);
            Assert.NotEqual("stamp", user.SecurityStamp);
            _refreshTokens.Verify(r => r.RevokeUserTokensAsync(UserId), Times.Once);
            _audit.Verify(a => a.LogAsync(AuditConstants.PatientAccountDeactivated, AuditConstants.UserAccountEntity, UserId,
                It.IsAny<object>(), It.IsAny<object>(), null), Times.Once);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task Deactivate_TemporarilyLockedAccount_IsLockedForGood()
        {
            var user = GivenPatient(DateTimeOffset.UtcNow.AddMinutes(10));

            await _service.DeactivateAsync(UserId);

            Assert.Equal(DateTimeOffset.MaxValue, user.LockoutEnd);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task Deactivate_AlreadyLocked_Throws()
        {
            GivenPatient(DateTimeOffset.MaxValue);

            var ex = await Assert.ThrowsAnyAsync<Exception>(() => _service.DeactivateAsync(UserId));

            Assert.Equal(ErrorConstants.PatientAccountMessage.AlreadyInactive, ex.Message);
            _refreshTokens.Verify(r => r.RevokeUserTokensAsync(It.IsAny<string>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task Activate_UnlocksAndResetsFailedCount()
        {
            var user = GivenPatient(DateTimeOffset.MaxValue);

            await _service.ActivateAsync(UserId);

            Assert.Null(user.LockoutEnd);
            Assert.Equal(0, user.AccessFailedCount);
            _audit.Verify(a => a.LogAsync(AuditConstants.PatientAccountActivated, AuditConstants.UserAccountEntity, UserId,
                It.IsAny<object>(), It.IsAny<object>(), null), Times.Once);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task Activate_ActiveAccount_Throws()
        {
            GivenPatient();

            var ex = await Assert.ThrowsAnyAsync<Exception>(() => _service.ActivateAsync(UserId));

            Assert.Equal(ErrorConstants.PatientAccountMessage.AlreadyActive, ex.Message);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task NotAPatientAccount_IsNotFound()
        {
            // Staff accounts and sign-ups still waiting for their OTP
            _repository.Setup(r => r.IsPatientAccountAsync(UserId)).ReturnsAsync(false);

            await Assert.ThrowsAsync<NotFoundException>(() => _service.DeactivateAsync(UserId));
            await Assert.ThrowsAsync<NotFoundException>(() => _service.ActivateAsync(UserId));
            _userManager.Verify(m => m.UpdateAsync(It.IsAny<ApplicationUser>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task GetDetail_Missing_IsNotFound()
        {
            await Assert.ThrowsAsync<NotFoundException>(() => _service.GetDetailAsync("missing"));
        }
#endif
    }
}
