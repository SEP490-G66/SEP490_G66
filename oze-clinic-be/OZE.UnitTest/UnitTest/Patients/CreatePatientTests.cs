using AutoMapper;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.MappingProfiles;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Helpers;
using OZE.Common.Models.Base;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Patients
{
    [Trait("Tab", "OZ-PAT-04")]
    public class CreatePatientTests : PatientServiceTestBase
    {
        // OZ-PAT-04 CreatePatient UTC007
        // [UTC007] Type: Normal
        // Pre-conditions: Can connect with server
        //   Phone "0912345678" not used by another patient
        //   Next patient code is "BN000124"
        // Input: FullName="Tran Thi C"
        //   PhoneNumber="0912345678"
        //   Gender="female"
        //   BloodType="o+"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreatePatientAsync_ShouldCreatePatient_WhenValid()
        {
            // Arrange
            var request = new CreatePatientRequest
            {
                FullName = "Tran Thi C",
                PhoneNumber = "0912345678",
                Gender = "female",
                DateOfBirth = new DateOnly(1995, 5, 5),
                BloodType = "o+"
            };

            _patientRepositoryMock
                .Setup(r => r.ExistsByPhoneAsync(It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            _patientRepositoryMock
                .Setup(r => r.NextPatientCodeAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync("BN000124");

            _patientRepositoryMock
                .Setup(r => r.AddAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _patientRepositoryMock
                .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _patientService.CreatePatientAsync(request);

            // Assert
            result.Success.Should().BeTrue();
            result.Data.Should().NotBeNull();
            result.Data!.FullName.Should().Be("Tran Thi C");
            result.Data.Gender.Should().Be("Female"); // normalized
            result.Data.BloodType.Should().Be("O+"); // normalized
            result.Data.PatientCode.Should().Be("BN000124");

            _patientRepositoryMock.Verify(r => r.AddAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // OZ-PAT-04 CreatePatient UTC008
        // [UTC008] Type: Abnormal
        // Pre-conditions: Can connect with server
        // Input: FullName="Tran Thi C"
        //   Gender="InvalidGender"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Gender must be one of: Male, Female, Other"
        [Fact]
        public async Task CreatePatientAsync_ShouldFail_WhenInvalidGender()
        {
            // Arrange
            var request = new CreatePatientRequest
            {
                FullName = "Tran Thi C",
                Gender = "InvalidGender"
            };

            // Act
            var result = await _patientService.CreatePatientAsync(request);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.PatientMessage.InvalidGender);
        }

        // OZ-PAT-04 CreatePatient UTC009
        // [UTC009] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Today is 25/10/2026
        // Input: FullName="Tran Thi C"
        //   DateOfBirth=30/10/2026
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Date of birth cannot be in the future"
        [Fact]
        public async Task CreatePatientAsync_ShouldFail_WhenDateOfBirthInFuture()
        {
            // Arrange
            var request = new CreatePatientRequest
            {
                FullName = "Tran Thi C",
                Gender = "Female",
                DateOfBirth = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5))
            };

            // Act
            var result = await _patientService.CreatePatientAsync(request);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.PatientMessage.InvalidDateOfBirth);
        }

#if !REPORT_TESTS
        // the same date of birth and gender rules as every other form
        [Theory]
        [InlineData(null, "1990-01-01", ErrorConstants.AuthMessage.GenderRequired)]
        [InlineData("Other", "1990-01-01", ErrorConstants.PatientMessage.InvalidGender)]
        [InlineData("Male", null, ErrorConstants.AuthMessage.DateOfBirthRequired)]
        public async Task CreatePatientAsync_ShouldFail_WhenGenderOrDateOfBirthNotAllowed(string? gender, string? dateOfBirth, string message)
        {
            var request = new CreatePatientRequest
            {
                FullName = "Tran Thi C",
                Gender = gender,
                DateOfBirth = dateOfBirth == null ? null : DateOnly.Parse(dateOfBirth)
            };

            var result = await _patientService.CreatePatientAsync(request);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(message);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task CreatePatientAsync_ShouldFail_WhenUnderThree()
        {
            var request = new CreatePatientRequest
            {
                FullName = "Tran Thi C",
                Gender = "Female",
                DateOfBirth = DateOnly.FromDateTime(ClinicClock.Today).AddYears(-3).AddDays(1)
            };

            var result = await _patientService.CreatePatientAsync(request);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.PatientMessage.TooYoungToBook);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task CreatePatientAsync_ShouldFail_WhenEmergencyPhoneInvalid()
        {
            var request = new CreatePatientRequest
            {
                FullName = "Tran Thi C",
                Gender = "Female",
                DateOfBirth = new DateOnly(1995, 5, 5),
                EmergencyContactPhone = "12345"
            };

            var result = await _patientService.CreatePatientAsync(request);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.PatientMessage.InvalidEmergencyPhone);
        }
#endif
    }
}
