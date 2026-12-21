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
    [Trait("Tab", "OZ-SVC-07")]
    public class ToggleServiceStatusTests : ClinicServiceTestBase
    {
        // OZ-SVC-07 ToggleServiceStatus UTC014
        // [UTC014] Type: Normal
        // Pre-conditions: Can connect with server
        //   Service Id 1 "Lay cao rang" (code "DV-01") is active
        // Input: Id=1
        //   IsActive=false
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ToggleServiceStatusAsync_ShouldToggleStatusAndInvalidateCache()
        {
            // Arrange
            var service = new Service { Id = 1, ServiceCode = "DV-01", ServiceName = "Lay cao rang", IsActive = true };
            _serviceRepositoryMock
                .Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(service);

            _serviceRepositoryMock
                .Setup(r => r.UpdateAsync(service, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _serviceRepositoryMock
                .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _service.ToggleServiceStatusAsync(1, false);

            // Assert
            result.Success.Should().BeTrue();
            result.Data.Should().NotBeNull();
            result.Data!.IsActive.Should().BeFalse();
            _serviceRepositoryMock.Verify(r => r.UpdateAsync(service, It.IsAny<CancellationToken>()), Times.Once);
        }

        // OZ-SVC-07 ToggleServiceStatus UTC015
        // [UTC015] Type: Normal
        // Pre-conditions: Can connect with server
        //   Service Id 1 "Lay cao rang" (code "DV-01") is already active
        // Input: Id=1
        //   IsActive=true
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ToggleServiceStatusAsync_ShouldShortCircuit_WhenStatusUnchanged()
        {
            // Arrange
            var service = new Service { Id = 1, ServiceCode = "DV-01", ServiceName = "Lay cao rang", IsActive = true };
            _serviceRepositoryMock
                .Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(service);

            // Act: Toggle to true when already true
            var result = await _service.ToggleServiceStatusAsync(1, true);

            // Assert
            result.Success.Should().BeTrue();
            result.Data.Should().NotBeNull();
            result.Data!.IsActive.Should().BeTrue();

            // Should NOT execute Update or SaveChanges
            _serviceRepositoryMock.Verify(r => r.UpdateAsync(It.IsAny<Service>(), It.IsAny<CancellationToken>()), Times.Never);
            _serviceRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // OZ-SVC-07 ToggleServiceStatus UTC016
        // [UTC016] Type: Normal
        // Pre-conditions: Can connect with server
        //   Service Id 1 "Lay cao rang" (code "DV-01") is active
        //   Action: deactivate service
        // Input: Id=1
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task DeactivateServiceAsync_ShouldDeactivateService_WhenActive()
        {
            // Arrange
            var service = new Service { Id = 1, ServiceCode = "DV-01", ServiceName = "Lay cao rang", IsActive = true };
            _serviceRepositoryMock
                .Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(service);

            _serviceRepositoryMock
                .Setup(r => r.UpdateAsync(service, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _serviceRepositoryMock
                .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _service.DeactivateServiceAsync(1);

            // Assert
            result.Success.Should().BeTrue();
            result.Data.Should().NotBeNull();
            result.Data!.IsActive.Should().BeFalse();
            _serviceRepositoryMock.Verify(r => r.UpdateAsync(service, It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
