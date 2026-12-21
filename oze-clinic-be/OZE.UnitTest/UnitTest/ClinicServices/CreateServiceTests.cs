using AutoMapper;
using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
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
    [Trait("Tab", "OZ-SVC-05")]
    public class CreateServiceTests : ClinicServiceTestBase
    {
        // OZ-SVC-05 CreateService UTC007
        // [UTC007] Type: Normal
        // Pre-conditions: Can connect with server
        //   Code "DV-NEW" not used by another service
        //   Active service list is cached
        // Input: ServiceCode="dv-new"
        //   ServiceName=" Tram rang "
        //   RequiredRoomType="generaltreatment"
        //   ReferencePrice=250000
        //   EstimatedMinutes=30
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateServiceAsync_ShouldCreateServiceAndInvalidateCache_WhenValid()
        {
            // Arrange: Seed cache first to verify invalidation
            var activeListKey = "ClinicServices_ActiveList";
            _cache.SetString(activeListKey, "[]");

            var request = new CreateServiceRequest
            {
                ServiceCode = "dv-new",
                ServiceName = " Tram rang ",
                RequiredRoomType = "generaltreatment", // test case-insensitivity
                ReferencePrice = 250000m,
                EstimatedMinutes = 30
            };

            _serviceRepositoryMock
                .Setup(r => r.ExistsByCodeAsync("DV-NEW", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            _serviceRepositoryMock
                .Setup(r => r.AddAsync(It.IsAny<Service>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _serviceRepositoryMock
                .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _service.CreateServiceAsync(request);

            // Assert
            result.Success.Should().BeTrue();
            result.Data.Should().NotBeNull();
            result.Data!.ServiceCode.Should().Be("DV-NEW");
            result.Data.ServiceName.Should().Be("Tram rang");
            result.Data.RequiredRoomType.Should().Be("GeneralTreatment"); // normalized to PascalCase

            _cache.GetString(activeListKey).Should().BeNull(); // Cache invalidated
            _serviceRepositoryMock.Verify(r => r.AddAsync(It.Is<Service>(s => s.ServiceCode == "DV-NEW" && s.RequiredRoomType == "GeneralTreatment"), It.IsAny<CancellationToken>()), Times.Once);
        }

        // OZ-SVC-05 CreateService UTC008
        // [UTC008] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Code "DV-EXIST" already used by another service
        // Input: ServiceCode="DV-EXIST"
        //   ServiceName="Dich vu ton tai"
        //   ReferencePrice=100000
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Service code already exists in system"
        [Fact]
        public async Task CreateServiceAsync_ShouldFail_WhenCodeAlreadyExists()
        {
            // Arrange
            var request = new CreateServiceRequest
            {
                ServiceCode = "DV-EXIST",
                ServiceName = "Dich vu ton tai",
                ReferencePrice = 100000m
            };

            _serviceRepositoryMock
                .Setup(r => r.ExistsByCodeAsync("DV-EXIST", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            // Act
            var result = await _service.CreateServiceAsync(request);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ServiceMessage.ServiceCodeExist);
        }

        // OZ-SVC-05 CreateService UTC009
        // [UTC009] Type: Abnormal
        // Pre-conditions: Can connect with server
        // Input: ServiceCode="DV-INVALID"
        //   ServiceName="Dich vu"
        //   RequiredRoomType="InvalidRoomType"
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Required room type must be one of: GeneralTreatment, MinorSurgery, XRay"
        [Fact]
        public async Task CreateServiceAsync_ShouldFail_WhenInvalidRoomType()
        {
            // Arrange
            var request = new CreateServiceRequest
            {
                ServiceCode = "DV-INVALID",
                ServiceName = "Dich vu",
                RequiredRoomType = "InvalidRoomType"
            };

            // Act
            var result = await _service.CreateServiceAsync(request);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ServiceMessage.InvalidRoomType);
        }

        // OZ-SVC-05 CreateService UTC010
        // [UTC010] Type: Boundary
        // Pre-conditions: Can connect with server
        // Input: ServiceCode="DV-NEG"
        //   ServiceName="Dich vu"
        //   ReferencePrice=-100
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Reference price must be greater than or equal to 0"
        [Fact]
        public async Task CreateServiceAsync_ShouldFail_WhenPriceNegative()
        {
            // Arrange
            var request = new CreateServiceRequest
            {
                ServiceCode = "DV-NEG",
                ServiceName = "Dich vu",
                ReferencePrice = -100m
            };

            // Act
            var result = await _service.CreateServiceAsync(request);

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ServiceMessage.InvalidPrice);
        }
    }
}
