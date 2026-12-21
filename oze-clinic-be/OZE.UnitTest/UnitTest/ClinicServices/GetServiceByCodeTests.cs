using AutoMapper;
using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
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

namespace OZE.UnitTest.Services.ClinicServices
{
    [Trait("Tab", "OZ-SVC-04")]
    public class GetServiceByCodeTests : ClinicServiceTestBase
    {
        // OZ-SVC-04 GetServiceByCode UTC005
        // [UTC005] Type: Normal
        // Pre-conditions: Can connect with server
        //   Service "Nho rang" (Id 1) with code "DV-01" exists
        // Input: Code="DV-01"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetServiceByCodeAsync_ShouldReturnService_WhenExists()
        {
            // Arrange
            var service = new Service { Id = 1, ServiceCode = "DV-01", ServiceName = "Nho rang" };
            _serviceRepositoryMock
                .Setup(r => r.GetByCodeAsync("DV-01", It.IsAny<CancellationToken>()))
                .ReturnsAsync(service);

            // Act
            var result = await _service.GetServiceByCodeAsync("DV-01");

            // Assert
            result.Success.Should().BeTrue();
            result.Data.Should().NotBeNull();
            result.Data!.ServiceCode.Should().Be("DV-01");
        }

        // OZ-SVC-04 GetServiceByCode UTC006
        // [UTC006] Type: Boundary
        // Pre-conditions: Can connect with server
        // Input: Code=""
        //   Code="   "
        //   Code=null
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Service not found in system"
        [Fact]
        public async Task GetServiceByCodeAsync_ShouldReturnFailure_WhenCodeIsInvalid()
        {
            foreach (var code in new[] { "", "   ", null })
            {
                // Act
                var result = await _service.GetServiceByCodeAsync(code!);

                // Assert
                result.Success.Should().BeFalse();
                result.Message.Should().Be(ErrorConstants.ServiceMessage.ServiceNotFound);
            }
        }
    }
}
