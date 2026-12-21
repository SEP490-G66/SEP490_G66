using AutoMapper;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.MappingProfiles;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models.Base;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Patients
{
    [Trait("Tab", "OZ-PAT-03")]
    public class GetPatientByCodeTests : PatientServiceTestBase
    {
        // an existing patient code returns the patient with medical profiles and appointment count
        // OZ-PAT-03 GetPatientByCode UTC004
        // [UTC004] Type: Normal
        // Pre-conditions: Can connect with server
        //   Patient "Nguyen Van A" (Id 1) with code "BN-261021-123456" exists, has 3 appointments and 1 medical record (Id 5)
        // Input: Code="BN-261021-123456"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetPatientByCodeAsync_ShouldReturnPatient_WhenCodeExists()
        {
            // Arrange
            var patient = new Patient
            {
                Id = 1,
                PatientCode = "BN-261021-123456",
                FullName = "Nguyen Van A",
                PhoneNumber = "+84912345678",
                Appointments = new List<Appointment> { new(), new(), new() },
                MedicalProfiles = new List<PatientMedicalProfile> { new() { Id = 5 } }
            };
            _patientRepositoryMock
                .Setup(r => r.GetByCodeAsync("BN-261021-123456", true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(patient);

            // Act
            var result = await _patientService.GetPatientByCodeAsync("BN-261021-123456");

            // Assert
            result.Success.Should().BeTrue();
            result.Data.Should().NotBeNull();
            result.Data!.Id.Should().Be(1);
            result.Data.PatientCode.Should().Be("BN-261021-123456");
            result.Data.FullName.Should().Be("Nguyen Van A");
            result.Data.PhoneNumber.Should().Be("+84912345678");
            result.Data.TotalAppointments.Should().Be(3);
            result.Data.MedicalProfiles.Should().ContainSingle().Which.Id.Should().Be(5);
        }

        // spaces around the code are trimmed before searching
        // OZ-PAT-03 GetPatientByCode UTC005
        // [UTC005] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Patient "Nguyen Van A" (Id 1) with code "BN-261021-123456" exists
        // Input: Code="  BN-261021-123456  "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetPatientByCodeAsync_ShouldTrimCode_WhenCodeHasSpaces()
        {
            // Arrange
            var patient = new Patient { Id = 1, PatientCode = "BN-261021-123456", FullName = "Nguyen Van A" };
            _patientRepositoryMock
                .Setup(r => r.GetByCodeAsync("BN-261021-123456", true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(patient);

            // Act
            var result = await _patientService.GetPatientByCodeAsync("  BN-261021-123456  ");

            // Assert
            result.Success.Should().BeTrue();
            result.Data!.PatientCode.Should().Be("BN-261021-123456");
            _patientRepositoryMock.Verify(
                r => r.GetByCodeAsync("BN-261021-123456", true, It.IsAny<CancellationToken>()), Times.Once);
        }

        // an unknown code returns PatientNotFound
        // OZ-PAT-03 GetPatientByCode UTC006
        // [UTC006] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   No patient with code "BN-000000-000000"
        // Input: Code="BN-000000-000000"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Patient not found in system"
        [Fact]
        public async Task GetPatientByCodeAsync_ShouldReturnFailure_WhenCodeNotFound()
        {
            // Arrange
            _patientRepositoryMock
                .Setup(r => r.GetByCodeAsync("BN-000000-000000", true, It.IsAny<CancellationToken>()))
                .ReturnsAsync((Patient?)null);

            // Act
            var result = await _patientService.GetPatientByCodeAsync("BN-000000-000000");

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.PatientMessage.PatientNotFound);
            result.Data.Should().BeNull();
        }
    }
}
