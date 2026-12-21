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
    [Trait("Tab", "OZ-PAT-02")]
    public class GetPatientByIdTests : PatientServiceTestBase
    {
        // OZ-PAT-02 GetPatientById UTC002
        // [UTC002] Type: Normal
        // Pre-conditions: Can connect with server
        //   Patient Id 1 "Nguyen Van A" exists
        // Input: Id=1
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetPatientByIdAsync_ShouldReturnPatient_WhenExists()
        {
            // Arrange
            var patient = new Patient
            {
                Id = 1,
                PatientCode = "BN-261021-123456",
                FullName = "Nguyen Van A"
            };

            _patientRepositoryMock
                .Setup(r => r.GetByIdAsync(1, true, true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(patient);

            // Act
            var result = await _patientService.GetPatientByIdAsync(1);

            // Assert
            result.Success.Should().BeTrue();
            result.Data.Should().NotBeNull();
            result.Data!.Id.Should().Be(1);
            result.Data.FullName.Should().Be("Nguyen Van A");
        }

        // OZ-PAT-02 GetPatientById UTC003
        // [UTC003] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   No patient with Id 999
        // Input: Id=999
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Patient not found in system"
        [Fact]
        public async Task GetPatientByIdAsync_ShouldReturnFailure_WhenNotFound()
        {
            // Arrange
            _patientRepositoryMock
                .Setup(r => r.GetByIdAsync(999, true, true, It.IsAny<CancellationToken>()))
                .ReturnsAsync((Patient?)null);

            // Act
            var result = await _patientService.GetPatientByIdAsync(999);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.PatientMessage.PatientNotFound);
        }
    }
}
