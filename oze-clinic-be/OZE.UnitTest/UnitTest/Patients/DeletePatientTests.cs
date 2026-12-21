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
    [Trait("Tab", "OZ-PAT-05")]
    public class DeletePatientTests : PatientServiceTestBase
    {
        // OZ-PAT-05 DeletePatient UTC010
        // [UTC010] Type: Normal
        // Pre-conditions: Can connect with server
        //   Patient Id 1 "Old Name" (code "BN-261021-123456") exists, no login account
        //   Patient has no unfinished appointments
        // Input: Id=1
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task DeletePatientAsync_ShouldSoftDelete_WhenExists()
        {
            // Arrange
            var existingPatient = new Patient
            {
                Id = 1,
                PatientCode = "BN-261021-123456",
                FullName = "Old Name"
            };

            _patientRepositoryMock
                .Setup(r => r.GetByIdAsync(1, false, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existingPatient);

            _patientRepositoryMock
                .Setup(r => r.UpdateAsync(existingPatient, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _patientRepositoryMock
                .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _patientService.DeletePatientAsync(1);

            // Assert
            result.Success.Should().BeTrue();
            result.Data.Should().BeTrue();
            existingPatient.DeletedAt.Should().NotBeNull();
        }

        // a patient with an account is soft-deleted and the account is locked
        // OZ-PAT-05 DeletePatient UTC011
        // [UTC011] Type: Normal
        // Pre-conditions: Can connect with server
        //   Patient Id 2 "Tran Thi B" (code "BN-261021-222222") exists, has login account "user-2"
        //   Patient has no unfinished appointments
        // Input: Id=2
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task DeletePatientAsync_ShouldLockAccount_WhenPatientHasAccount()
        {
            // Arrange
            var patient = new Patient { Id = 2, PatientCode = "BN-261021-222222", FullName = "Tran Thi B", UserId = "user-2" };
            _patientRepositoryMock
                .Setup(r => r.GetByIdAsync(2, false, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(patient);

            // Act
            var result = await _patientService.DeletePatientAsync(2);

            // Assert
            result.Success.Should().BeTrue();
            patient.DeletedAt.Should().NotBeNull();
            _patientRepositoryMock.Verify(
                r => r.LockAccountAsync("user-2", It.IsAny<CancellationToken>()),
                Times.Once);
        }

        // an unknown patient id returns PatientNotFound
        // OZ-PAT-05 DeletePatient UTC012
        // [UTC012] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   No patient with Id 999
        // Input: Id=999
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Patient not found in system"
        [Fact]
        public async Task DeletePatientAsync_ShouldReturnFailure_WhenNotFound()
        {
            // Arrange
            _patientRepositoryMock
                .Setup(r => r.GetByIdAsync(999, false, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync((Patient?)null);

            // Act
            var result = await _patientService.DeletePatientAsync(999);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.PatientMessage.PatientNotFound);
            _patientRepositoryMock.Verify(
                r => r.SaveChangesAsync(It.IsAny<CancellationToken>()),
                Times.Never);
        }
    }
}
