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
    [Trait("Tab", "OZ-PAT-01")]
    public class GetPatientsTests : PatientServiceTestBase
    {
        // OZ-PAT-01 GetPatients UTC001
        // [UTC001] Type: Normal
        // Pre-conditions: Can connect with server
        //   1 patient in system: Id 1, "Nguyen Van A", code "BN-261021-123456"
        // Input: PageNumber=1
        //   PageSize=10
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetPatientsAsync_ShouldReturnPagedPatients()
        {
            // Arrange
            var parameters = new PatientQueryParameters { PageNumber = 1, PageSize = 10 };
            var patients = new List<Patient>
            {
                new() { Id = 1, PatientCode = "BN-261021-123456", FullName = "Nguyen Van A" }
            };
            var pagedResult = new PagedResult<Patient>(patients, 1, 1, 10);

            _patientRepositoryMock
                .Setup(r => r.GetAllAsync(parameters, It.IsAny<CancellationToken>()))
                .ReturnsAsync(pagedResult);

            // Act
            var result = await _patientService.GetPatientsAsync(parameters);

            // Assert
            result.Success.Should().BeTrue();
            result.Data.Should().NotBeNull();
            result.Data!.Items.Should().HaveCount(1);
            result.Data.Items[0].FullName.Should().Be("Nguyen Van A");
        }
    }
}
