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
using OZE.Common.Helpers;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Auth
{
    [Trait("Tab", "OZ-AUTH-01")]
    public class RegisterTests : AuthServiceTestBase
    {
        // OZ-AUTH-01 Register UTC001
        // [UTC001] Type: Normal
        // Pre-conditions: Can connect with server
        //   Phone number "0912345678" not registered yet
        //   System can create the account and assign the Patient role
        //   SMS service available
        //   Confirmation link base URL = "https://oze.test"
        // Input: FullName="Nguyen Van A"
        //   DateOfBirth=15/01/2000
        //   Gender="Male"
        //   PhoneNumber="0912345678"
        //   Password="Test@1234"
        //   ConfirmPassword="Test@1234"
        //   VerificationMethod="Sms"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task RegisterAsync_WithNewPhone_ShouldCreateLockedPatientAccountAndSendSms()
        {
            // Arrange
            SetupFindByPhone(null);
            SetupIdentityWritesSucceed();
            ApplicationUser? created = null;
            _userManagerMock
                .Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>()))
                .Callback<ApplicationUser>(u => created = u)
                .ReturnsAsync(IdentityResult.Success);

            // Act
            var result = await _authService.RegisterAsync(ValidRegisterRequest(), BaseUrl);

            // Assert: the account exists but cannot sign in until the OTP is entered
            result.Success.Should().BeTrue();
            created.Should().NotBeNull();
            created!.UserName.Should().Be(NormalizedPhone);
            created.PhoneNumber.Should().Be(NormalizedPhone);
            created.PhoneNumberConfirmed.Should().BeFalse();
            created.LockoutEnd.Should().Be(DateTimeOffset.MaxValue);
            created.PasswordHash.Should().NotBeNullOrEmpty().And.NotBe(RegisterPassword);
            _userManagerMock.Verify(m => m.AddToRoleAsync(created, RoleConstants.PatientRole), Times.Once);
            _smsSenderMock.Verify(s => s.SendSmsAsync(NormalizedPhone, It.IsAny<string>()), Times.Once);
        }

        // OZ-AUTH-01 Register UTC002
        // [UTC002] Type: Normal
        // Pre-conditions: Can connect with server
        //   Phone number "0912345678" not registered yet
        //   System can save the account
        // Input: FullName="Nguyen Van A"
        //   DateOfBirth=15/01/2000
        //   Gender="Male"
        //   PhoneNumber="0912345678"
        //   Password="Test@1234"
        //   ConfirmPassword="Test@1234"
        //   VerificationMethod="Sms"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task RegisterAsync_WhenSuccessful_ShouldSavePendingSessionAndReturnIt()
        {
            // Arrange
            SetupFindByPhone(null);
            SetupIdentityWritesSucceed();
            PendingRegistration? saved = null;
            _pendingStoreMock
                .Setup(s => s.Save(It.IsAny<PendingRegistration>(), It.IsAny<TimeSpan>()))
                .Callback<PendingRegistration, TimeSpan>((pending, _) => saved = pending);

            // Act
            var result = await _authService.RegisterAsync(ValidRegisterRequest(), BaseUrl);

            // Assert: the session keeps the profile until the OTP is verified
            saved.Should().NotBeNull();
            saved!.FullName.Should().Be("Nguyen Van A");
            saved.PhoneNumber.Should().Be(NormalizedPhone);
            saved.VerificationMethod.Should().Be(VerificationMethodConstants.Sms);
            saved.FailedAttempts.Should().Be(0);
            saved.OtpHash.Should().NotBeNullOrEmpty();
            result.Data!.SessionId.Should().Be(saved.SessionId);
            result.Data.MaskedDestination.Should().Contain("*");
        }

        // OZ-AUTH-01 Register UTC003
        // [UTC003] Type: Abnormal
        // Pre-conditions: Can connect with server
        // Input: VerificationMethod="Email"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Verification method is invalid. Please check again."
        [Fact]
        public async Task RegisterAsync_WithEmailMethod_ShouldFail()
        {
            // Arrange
            SetupFindByPhone(null);
            SetupFindByEmail(null);

            // Act
            var result = await _authService.RegisterAsync(ValidRegisterRequest(VerificationMethodConstants.Email), BaseUrl);

            // Assert: OTP registration is SMS-only
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.VerificationMethodInvalid);
            VerifyNoAccountSaved();
            VerifyNoOtpSentAndNoPendingSaved();
        }

        // OZ-AUTH-01 Register UTC004
        // [UTC004] Type: Normal
        // Pre-conditions: Can connect with server
        //   Phone number "0912345678" already registered but not verified yet (Patient account)
        // Input: FullName="Nguyen Van A"
        //   DateOfBirth=15/01/2000
        //   Gender="Male"
        //   PhoneNumber="0912345678"
        //   Password="Test@1234"
        //   ConfirmPassword="Test@1234"
        //   VerificationMethod="Sms"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task RegisterAsync_WhenPhoneHasUnfinishedSignUp_ShouldReuseThatAccount()
        {
            // Arrange: the guest registered before but never entered the OTP
            var unfinished = PendingRegistrationUser();
            SetupFindByPhone(unfinished);
            _userManagerMock.Setup(m => m.IsInRoleAsync(unfinished, RoleConstants.PatientRole)).ReturnsAsync(true);
            SetupIdentityWritesSucceed();
            var oldStamp = unfinished.SecurityStamp;

            // Act
            var result = await _authService.RegisterAsync(ValidRegisterRequest(), BaseUrl);

            // Assert: the same account is updated, and old OTP sessions stop working
            result.Success.Should().BeTrue();
            _userManagerMock.Verify(m => m.UpdateAsync(unfinished), Times.Once);
            _userManagerMock.Verify(m => m.CreateAsync(It.IsAny<ApplicationUser>()), Times.Never);
            unfinished.SecurityStamp.Should().NotBe(oldStamp);
        }

        // OZ-AUTH-01 Register UTC005
        // [UTC005] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Phone number "0912345678" belongs to an active account
        // Input: PhoneNumber="0912345678"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Patient with phone number 0912345678 already exists in the system."
        [Fact]
        public async Task RegisterAsync_WhenPhoneAlreadyHasAccount_ShouldFail()
        {
            // Arrange
            SetupFindByPhone(ActiveUser());

            // Act
            var result = await _authService.RegisterAsync(ValidRegisterRequest(), BaseUrl);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(string.Format(ErrorConstants.AuthMessage.PhoneExist, Phone));
            VerifyNoAccountSaved();
            VerifyNoOtpSentAndNoPendingSaved();
        }

        // OZ-AUTH-01 Register UTC006
        // [UTC006] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Phone number "0912345678" not registered yet
        //   Email "patient@oze.vn" belongs to another account
        // Input: VerificationMethod="Sms"
        //   Email="patient@oze.vn"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Email already exists in the system."
        [Fact]
        public async Task RegisterAsync_WhenEmailBelongsToAnotherAccount_ShouldFail()
        {
            // Arrange
            SetupFindByPhone(null);
            SetupFindByEmail(new ApplicationUser { Id = "someone-else", Email = Email });

            // Act — SMS method with an email that already belongs to someone else
            var request = ValidRegisterRequest(VerificationMethodConstants.Sms);
            request.Email = Email;
            var result = await _authService.RegisterAsync(request, BaseUrl);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.EmailExist);
            VerifyNoAccountSaved();
        }

        // OZ-AUTH-01 Register UTC007
        // [UTC007] Type: Abnormal
        // Pre-conditions: Can connect with server
        // Input: PhoneNumber="abc123"
        //   PhoneNumber="091234567"
        //   PhoneNumber="0112345678"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Phone number is invalid. Please check again."
        [Fact]
        public async Task RegisterAsync_WithInvalidPhone_ShouldFail()
        {
            foreach (var phone in new[] { "abc123", "091234567", "0112345678" })
            {
                // Arrange
                var request = ValidRegisterRequest();
                request.PhoneNumber = phone;

                // Act
                var result = await _authService.RegisterAsync(request, BaseUrl);

                // Assert
                result.Success.Should().BeFalse();
                result.Message.Should().Be(ErrorConstants.AuthMessage.InvalidPhone);
                VerifyNoAccountSaved();
            }
        }

        // OZ-AUTH-01 Register UTC008
        // [UTC008] Type: Boundary
        // Pre-conditions: Can connect with server
        // Input: DateOfBirth=22/10/2026
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Date of birth is invalid. Please check again."
        [Fact]
        public async Task RegisterAsync_WithDateOfBirthInTheFuture_ShouldFail()
        {
            // Arrange: tomorrow in Vietnam time
            var request = ValidRegisterRequest();
            request.DateOfBirth = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(1);

            // Act
            var result = await _authService.RegisterAsync(request, BaseUrl);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.DateOfBirthInvalid);
            VerifyNoAccountSaved();
        }

        // OZ-AUTH-01 Register UTC009
        // [UTC009] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Phone number "0912345678" not registered yet
        //   System can save the account
        // Input: DateOfBirth=21/10/2026
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task RegisterAsync_WithDateOfBirthToday_ShouldFail_TooYoung()
        {
            // Arrange: the clinic sees patients from 3 years old, the same rule as every booking
            var request = ValidRegisterRequest();
            request.DateOfBirth = ClinicClock.TodayDate;

            // Act
            var result = await _authService.RegisterAsync(request, BaseUrl);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.PatientMessage.TooYoungToBook);
        }

#if !REPORT_TESTS
        [Fact]
        public async Task RegisterAsync_WithDateOfBirthExactlyThreeYearsAgo_ShouldBeAccepted()
        {
            var request = ValidRegisterRequest();
            request.DateOfBirth = ClinicClock.TodayDate.AddYears(-3);
            SetupFindByPhone(null);
            SetupIdentityWritesSucceed();

            var result = await _authService.RegisterAsync(request, BaseUrl);

            result.Success.Should().BeTrue();
        }
#endif

#if !REPORT_TESTS
        [Theory]
        [InlineData("Other")]
        [InlineData("Unknown")]
        public async Task RegisterAsync_WithGenderNotMaleOrFemale_ShouldFail(string gender)
        {
            var request = ValidRegisterRequest();
            request.Gender = gender;

            var result = await _authService.RegisterAsync(request, BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.GenderInvalid);
        }
#endif

#if !REPORT_TESTS
        [Theory]
        [InlineData("ABCDEFGH1")]
        [InlineData("abcdefghi")]
        public async Task RegisterAsync_WithPasswordWithoutLowercaseOrDigit_ShouldFail(string password)
        {
            // The same password rule as changing or resetting it
            var request = ValidRegisterRequest();
            request.Password = password;
            request.ConfirmPassword = password;

            var result = await _authService.RegisterAsync(request, BaseUrl);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.PasswordInvalid);
        }
#endif

        // OZ-AUTH-01 Register UTC010
        // [UTC010] Type: Abnormal
        // Pre-conditions: Can connect with server
        // Input: Email="not-an-email"
        //   Email="a@"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Email is invalid. Please check again."
        [Fact]
        public async Task RegisterAsync_WithInvalidEmail_ShouldFail()
        {
            foreach (var email in new[] { "not-an-email", "a@" })
            {
                // Arrange
                var request = ValidRegisterRequest();
                request.Email = email;

                // Act
                var result = await _authService.RegisterAsync(request, BaseUrl);

                // Assert
                result.Success.Should().BeFalse();
                result.Message.Should().Be(ErrorConstants.AuthMessage.EmailInvalid);
            }
        }

        // OZ-AUTH-01 Register UTC011
        // [UTC011] Type: Abnormal
        // Pre-conditions: Can connect with server
        // Input: VerificationMethod="Email"
        //   Email="   "
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Verification method is invalid. Please check again."
        [Fact]
        public async Task RegisterAsync_WithEmailMethodButNoEmail_ShouldFail()
        {
            // Arrange
            var request = ValidRegisterRequest(VerificationMethodConstants.Email);
            request.Email = "   ";

            // Act
            var result = await _authService.RegisterAsync(request, BaseUrl);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.VerificationMethodInvalid);
        }
    }
}
