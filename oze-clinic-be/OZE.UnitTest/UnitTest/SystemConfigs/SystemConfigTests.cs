using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.SystemConfigs
{
    // Settings of the clinic: slot length (Int), opening and closing time, general exam service code
    public abstract class SystemConfigTestBase
    {
        protected readonly Mock<ISystemConfigurationRepository> _repo = new();
        protected readonly Mock<IServiceRepository> _serviceRepo = new();
        protected readonly Mock<IAuditLogService> _audit = new();
        protected readonly SystemConfigurationService _service;
        protected readonly SystemConfiguration _slot = new() { ConfigKey = ConfigKeyConstants.SlotDurationMinutes, ConfigValue = "30", DataType = "Int" };
        protected readonly SystemConfiguration _start = new() { ConfigKey = ConfigKeyConstants.ClinicWorkStartTime, ConfigValue = "08:00", DataType = "String" };
        protected readonly SystemConfiguration _end = new() { ConfigKey = ConfigKeyConstants.ClinicWorkEndTime, ConfigValue = "17:00", DataType = "String" };
        protected readonly SystemConfiguration _examCode = new() { ConfigKey = ConfigKeyConstants.GeneralExamServiceCode, ConfigValue = "DV-001", DataType = "String" };

        protected SystemConfigTestBase()
        {
            _service = new SystemConfigurationService(_repo.Object, _serviceRepo.Object, _audit.Object);
            foreach (var config in new[] { _slot, _start, _end, _examCode })
            {
                _repo.Setup(r => r.GetByKeyAsync(config.ConfigKey, It.IsAny<CancellationToken>())).ReturnsAsync(config);
            }
            _repo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<SystemConfiguration> { _slot, _start, _end, _examCode });
        }
    }

    // OZ-CFG-01 GetSystemConfig
    [Trait("Tab", "OZ-CFG-01")]
    public class GetSystemConfigTests : SystemConfigTestBase
    {
        // every setting is listed
        // OZ-CFG-01 GetSystemConfig UTC001
        // [UTC001] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "admin-user"
        //   The clinic has 4 settings
        // Input: N/A
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetAllAsync_ShouldReturnAllSettings()
        {
            var result = await _service.GetAllAsync();

            result.Should().HaveCount(4);
            result.Should().Contain(x => x.Key == ConfigKeyConstants.SlotDurationMinutes && x.Value == "30" && x.DataType == "Int");
        }

        // one setting by its key, spaces around the key are ignored
        // OZ-CFG-01 GetSystemConfig UTC002
        // [UTC002] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "admin-user"
        //   Opening time is 08:00
        // Input: Key=" Clinic.WorkStartTime "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetByKeyAsync_ShouldReturnSetting()
        {
            var result = await _service.GetByKeyAsync(" " + ConfigKeyConstants.ClinicWorkStartTime + " ");

            result.Value.Should().Be("08:00");
        }

        // a key that does not exist
        // OZ-CFG-01 GetSystemConfig UTC003
        // [UTC003] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "admin-user"
        //   Key Clinic.Unknown does not exist
        // Input: Key="Clinic.Unknown"
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Configuration not found."
        [Fact]
        public async Task GetByKeyAsync_ShouldThrow_WhenNotFound()
        {
            var act = () => _service.GetByKeyAsync("Clinic.Unknown");

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.SystemConfigMessage.NotFound);
        }
    }

    // OZ-CFG-02 UpdateSystemConfig
    [Trait("Tab", "OZ-CFG-02")]
    public class UpdateSystemConfigTests : SystemConfigTestBase
    {
        // the slot length is changed, the change is audited
        // OZ-CFG-02 UpdateSystemConfig UTC004
        // [UTC004] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "admin-user"
        //   Slot length is 30 minutes
        // Input: Key="Clinic.SlotDurationMinutes"
        //   Value=" 45 "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateAsync_ShouldSaveNewValue()
        {
            var result = await _service.UpdateAsync(ConfigKeyConstants.SlotDurationMinutes, " 45 ", "admin-user");

            result.Value.Should().Be("45");
            _slot.UpdatedByUserId.Should().Be("admin-user");
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
            _audit.Verify(a => a.LogAsync(AuditConstants.SystemConfigUpdated, AuditConstants.SystemConfigEntity, ConfigKeyConstants.SlotDurationMinutes,
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()), Times.Once);
        }

        // the general exam code is saved in capitals when an active service has it
        // OZ-CFG-02 UpdateSystemConfig UTC005
        // [UTC005] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "admin-user"
        //   Service DV-002 is active
        // Input: Key="Booking.GeneralExamServiceCode"
        //   Value="dv-002"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateAsync_ShouldSaveServiceCode_WhenServiceActive()
        {
            _serviceRepo.Setup(r => r.GetByCodeAsync("DV-002", It.IsAny<CancellationToken>())).ReturnsAsync(new Service { ServiceCode = "DV-002", IsActive = true });

            var result = await _service.UpdateAsync(ConfigKeyConstants.GeneralExamServiceCode, "dv-002", "admin-user");

            result.Value.Should().Be("DV-002");
        }

        // the same value saves nothing
        // OZ-CFG-02 UpdateSystemConfig UTC006
        // [UTC006] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "admin-user"
        //   Slot length is already 30 minutes
        // Input: Key="Clinic.SlotDurationMinutes"
        //   Value="30"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateAsync_ShouldDoNothing_WhenValueUnchanged()
        {
            await _service.UpdateAsync(ConfigKeyConstants.SlotDurationMinutes, "30", "admin-user");

            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // a key that does not exist
        // OZ-CFG-02 UpdateSystemConfig UTC007
        // [UTC007] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "admin-user"
        //   Key Clinic.Unknown does not exist
        // Input: Key="Clinic.Unknown"
        //   Value="1"
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Configuration not found."
        [Fact]
        public async Task UpdateAsync_ShouldThrow_WhenNotFound()
        {
            var act = () => _service.UpdateAsync("Clinic.Unknown", "1", "admin-user");

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.SystemConfigMessage.NotFound);
        }

        // a slot of 0 minutes
        // OZ-CFG-02 UpdateSystemConfig UTC008
        // [UTC008] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "admin-user"
        //   Slot length is 30 minutes
        // Input: Key="Clinic.SlotDurationMinutes"
        //   Value="0"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Value must be greater than 0."
        [Fact]
        public async Task UpdateAsync_ShouldThrow_WhenSlotZero()
        {
            var act = () => _service.UpdateAsync(ConfigKeyConstants.SlotDurationMinutes, "0", "admin-user");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.SystemConfigMessage.MustBePositive);
        }

        // a time not in HH:mm
        // OZ-CFG-02 UpdateSystemConfig UTC009
        // [UTC009] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "admin-user"
        //   Opening time is 08:00
        // Input: Key="Clinic.WorkStartTime"
        //   Value="8h"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Value must be a time in HH:mm format."
        [Fact]
        public async Task UpdateAsync_ShouldThrow_WhenTimeInvalid()
        {
            var act = () => _service.UpdateAsync(ConfigKeyConstants.ClinicWorkStartTime, "8h", "admin-user");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.SystemConfigMessage.InvalidTime);
        }

        // opening at the closing time
        // OZ-CFG-02 UpdateSystemConfig UTC010
        // [UTC010] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "admin-user"
        //   Closing time is 17:00
        // Input: Key="Clinic.WorkStartTime"
        //   Value="17:00"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Opening time must be earlier than closing time."
        [Fact]
        public async Task UpdateAsync_ShouldThrow_WhenOpeningNotBeforeClosing()
        {
            var act = () => _service.UpdateAsync(ConfigKeyConstants.ClinicWorkStartTime, "17:00", "admin-user");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.SystemConfigMessage.WorkTimeOrder);
        }
    }
}
