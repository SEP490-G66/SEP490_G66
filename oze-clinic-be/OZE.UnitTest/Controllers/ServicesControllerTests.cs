using Microsoft.AspNetCore.Mvc;
using Moq;
using OZE.Application.Interfaces;
using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Controllers;
using Xunit;

namespace OZE.UnitTest.Controllers
{
    public class ServicesControllerTests
    {
        private readonly Mock<IClinicServiceService> _clinicServiceMock;
        private readonly ServicesController _controller;

        public ServicesControllerTests()
        {
            _clinicServiceMock = new Mock<IClinicServiceService>();
            _controller = new ServicesController(_clinicServiceMock.Object);
        }

#if !REPORT_TESTS
        [Fact]
        public async Task GetServicesAsync_ShouldReturnOk_WhenServicesExist()
        {
            // Arrange
            var query = new ServiceQueryParameters
            {
                PageNumber = 1,
                PageSize = 10,
                IsActive = true
            };

            var sampleServices = new List<ServiceDto>
            {
                new()
                {
                    Id = 1,
                    ServiceCode = "DV-001",
                    ServiceName = "Lấy cao răng",
                    ReferencePrice = 200000m,
                    IsActive = true,
                    CreatedAt = DateTimeOffset.UtcNow
                }
            };

            var pagedResult = new PagedResult<ServiceDto>(sampleServices, totalCount: 1, pageNumber: 1, pageSize: 10);
            var expectedResponse = ApiResponse<PagedResult<ServiceDto>>.SuccessResult(pagedResult);

            _clinicServiceMock
                .Setup(s => s.GetServicesAsync(query, It.IsAny<CancellationToken>()))
                .ReturnsAsync(expectedResponse);

            // Act
            var actionResult = await _controller.GetServicesAsync(query, CancellationToken.None);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
            var response = Assert.IsType<ApiResponse<PagedResult<ServiceDto>>>(okResult.Value);
            Assert.True(response.Success);
            Assert.NotNull(response.Data);
            Assert.Single(response.Data.Items);
            Assert.Equal("DV-001", response.Data.Items[0].ServiceCode);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task CreateServiceAsync_ShouldReturnCreatedAtAction_WhenValidRequest()
        {
            // Arrange
            var request = new CreateServiceRequest
            {
                ServiceCode = "DV-002",
                ServiceName = "Tẩy trắng răng",
                ReferencePrice = 1500000m,
                EstimatedMinutes = 60,
                RequiredRoomType = "GeneralTreatment",
                IsActive = true
            };

            var createdDto = new ServiceDto
            {
                Id = 2,
                ServiceCode = "DV-002",
                ServiceName = "Tẩy trắng răng",
                ReferencePrice = 1500000m,
                EstimatedMinutes = 60,
                RequiredRoomType = "GeneralTreatment",
                IsActive = true,
                CreatedAt = DateTimeOffset.UtcNow
            };

            var expectedResponse = ApiResponse<ServiceDto>.SuccessResult(createdDto, "Service created successfully");

            _clinicServiceMock
                .Setup(s => s.CreateServiceAsync(request, It.IsAny<CancellationToken>()))
                .ReturnsAsync(expectedResponse);

            // Act
            var actionResult = await _controller.CreateServiceAsync(request, CancellationToken.None);

            // Assert
            var createdAtActionResult = Assert.IsType<CreatedAtActionResult>(actionResult.Result);
            Assert.Equal(nameof(ServicesController.GetServiceByIdAsync), createdAtActionResult.ActionName);
            var response = Assert.IsType<ApiResponse<ServiceDto>>(createdAtActionResult.Value);
            Assert.True(response.Success);
            Assert.NotNull(response.Data);
            Assert.Equal(2, response.Data.Id);
            Assert.Equal("DV-002", response.Data.ServiceCode);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task ToggleStatusAsync_ShouldReturnOk_WhenServiceExists()
        {
            // Arrange
            var serviceId = 1;
            var request = new ToggleServiceStatusRequest { IsActive = false };
            var updatedDto = new ServiceDto
            {
                Id = serviceId,
                ServiceCode = "DV-001",
                ServiceName = "Lấy cao răng",
                IsActive = false
            };

            var expectedResponse = ApiResponse<ServiceDto>.SuccessResult(updatedDto, "Service deactivated successfully");

            _clinicServiceMock
                .Setup(s => s.ToggleServiceStatusAsync(serviceId, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(expectedResponse);

            // Act
            var actionResult = await _controller.ToggleStatusAsync(serviceId, request, CancellationToken.None);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
            var response = Assert.IsType<ApiResponse<ServiceDto>>(okResult.Value);
            Assert.True(response.Success);
            Assert.NotNull(response.Data);
            Assert.False(response.Data.IsActive);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task DeactivateServiceAsync_ShouldReturnOk_WhenServiceDeactivatedSuccessfully()
        {
            // Arrange
            var serviceId = 1;
            var updatedDto = new ServiceDto
            {
                Id = serviceId,
                ServiceCode = "DV-001",
                ServiceName = "Lấy cao răng",
                IsActive = false
            };

            var expectedResponse = ApiResponse<ServiceDto>.SuccessResult(updatedDto, "Service deactivated successfully");

            _clinicServiceMock
                .Setup(s => s.DeactivateServiceAsync(serviceId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(expectedResponse);

            // Act
            var actionResult = await _controller.DeactivateServiceAsync(serviceId, CancellationToken.None);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
            var response = Assert.IsType<ApiResponse<ServiceDto>>(okResult.Value);
            Assert.True(response.Success);
            Assert.NotNull(response.Data);
            Assert.False(response.Data.IsActive);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task ActivateServiceAsync_ShouldReturnOk_WhenServiceActivatedSuccessfully()
        {
            // Arrange
            var serviceId = 1;
            var updatedDto = new ServiceDto
            {
                Id = serviceId,
                ServiceCode = "DV-001",
                ServiceName = "Lấy cao răng",
                IsActive = true
            };

            var expectedResponse = ApiResponse<ServiceDto>.SuccessResult(updatedDto, "Service activated successfully");

            _clinicServiceMock
                .Setup(s => s.ActivateServiceAsync(serviceId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(expectedResponse);

            // Act
            var actionResult = await _controller.ActivateServiceAsync(serviceId, CancellationToken.None);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
            var response = Assert.IsType<ApiResponse<ServiceDto>>(okResult.Value);
            Assert.True(response.Success);
            Assert.NotNull(response.Data);
            Assert.True(response.Data.IsActive);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task DeleteServiceAsync_ShouldReturnOk_WhenServiceDeletedSuccessfully()
        {
            // Arrange
            var serviceId = 1;
            var expectedResponse = ApiResponse<bool>.SuccessResult(true, "Service deleted successfully");

            _clinicServiceMock
                .Setup(s => s.DeleteServiceAsync(serviceId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(expectedResponse);

            // Act
            var actionResult = await _controller.DeleteServiceAsync(serviceId, CancellationToken.None);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
            var response = Assert.IsType<ApiResponse<bool>>(okResult.Value);
            Assert.True(response.Success);
            Assert.True(response.Data);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task UpdateServiceAsync_ShouldReturnOk_WhenServiceUpdatedSuccessfully()
        {
            // Arrange
            var serviceId = 1;
            var request = new UpdateServiceRequest
            {
                ServiceCode = "DV-001-UPDATED",
                ServiceName = "Lấy cao răng chuyên sâu",
                ReferencePrice = 300000m,
                EstimatedMinutes = 45,
                RequiredRoomType = "GeneralTreatment",
                IsActive = true
            };

            var updatedDto = new ServiceDto
            {
                Id = serviceId,
                ServiceCode = "DV-001-UPDATED",
                ServiceName = "Lấy cao răng chuyên sâu",
                ReferencePrice = 300000m,
                EstimatedMinutes = 45,
                RequiredRoomType = "GeneralTreatment",
                IsActive = true,
                UpdatedAt = DateTimeOffset.UtcNow
            };

            var expectedResponse = ApiResponse<ServiceDto>.SuccessResult(updatedDto, "Service updated successfully");

            _clinicServiceMock
                .Setup(s => s.UpdateServiceAsync(serviceId, request, It.IsAny<CancellationToken>()))
                .ReturnsAsync(expectedResponse);

            // Act
            var actionResult = await _controller.UpdateServiceAsync(serviceId, request, CancellationToken.None);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
            var response = Assert.IsType<ApiResponse<ServiceDto>>(okResult.Value);
            Assert.True(response.Success);
            Assert.NotNull(response.Data);
            Assert.Equal("DV-001-UPDATED", response.Data.ServiceCode);
            Assert.Equal(300000m, response.Data.ReferencePrice);
        }
#endif
    }
}
