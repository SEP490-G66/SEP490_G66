using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using OZE.XRaySimulator.Domain.Entities;
using OZE.XRaySimulator.Domain.Enums;
using OZE.XRaySimulator.Infrastructure.Options;

namespace OZE.XRaySimulator.Application;

/// <summary>
/// Quản lý danh sách, trạng thái khởi tạo và cơ chế khóa/giải phóng các thiết bị X-quang ảo.
/// </summary>
public interface IDeviceManager
{
    /// <summary>Khởi tạo danh sách thiết bị từ cấu hình và chuyển trạng thái sang READY.</summary>
    Task InitializeDevicesAsync(CancellationToken cancellationToken = default);

    /// <summary>Lấy danh sách toàn bộ các thiết bị đang được quản lý.</summary>
    IReadOnlyList<Device> GetAllDevices();

    /// <summary>Tìm kiếm thiết bị theo mã định danh.</summary>
    bool TryGetDevice(string id, out Device? device);

    /// <summary>Thử đặt trước (khóa) thiết bị cho một phiên chụp cụ thể.</summary>
    bool TryReserveDevice(string deviceId, string simulationId, out Device? device, out string? errorMessage);

    /// <summary>Giải phóng thiết bị sau khi phiên chụp hoàn tất hoặc bị hủy.</summary>
    void ReleaseDevice(string deviceId, string simulationId);

    /// <summary>Cập nhật thủ công trạng thái vận hành của thiết bị.</summary>
    void SetDeviceState(string deviceId, DeviceState state, string? reason = null);
}

/// <summary>
/// Trình quản lý thiết bị X-quang lưu trạng thái trong bộ nhớ (thread-safe).
/// </summary>
public sealed class DeviceManager : IDeviceManager
{
    private readonly ConcurrentDictionary<string, Device> _devices = new();
    private readonly IConfiguration _configuration;
    private readonly ILogger<DeviceManager> _logger;

    public DeviceManager(IConfiguration configuration, ILogger<DeviceManager> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public async Task InitializeDevicesAsync(CancellationToken cancellationToken = default)
    {
        var deviceConfigs = _configuration.GetSection("Devices").Get<List<DeviceConfig>>() ?? new List<DeviceConfig>();

        if (deviceConfigs.Count == 0)
        {
            // Default virtual devices if not specified in appsettings
            deviceConfigs.Add(new DeviceConfig
            {
                Id = "XR-2D-01",
                Name = "Máy 2D",
                SerialNumber = "VXR-2D-9081",
                Modalities = new List<string> { "PANORAMIC", "CEPHALOMETRIC", "PERIAPICAL", "BITEWING" }
            });
            deviceConfigs.Add(new DeviceConfig
            {
                Id = "XR-3D-01",
                Name = "Máy 3D",
                SerialNumber = "VXR-3D-7301",
                Modalities = new List<string> { "CBCT" }
            });
        }

        foreach (var cfg in deviceConfigs)
        {
            var modalities = cfg.Modalities
                .Select(m => Enum.TryParse<ImagingModality>(m, true, out var mod) ? mod : (ImagingModality?)null)
                .Where(m => m.HasValue)
                .Select(m => m!.Value)
                .ToList();

            var device = new Device(cfg.Id, cfg.Name, cfg.SerialNumber, modalities);
            // Simulate power-on sequence: OFFLINE -> INITIALIZING -> READY
            device.TransitionTo(DeviceState.INITIALIZING);
            _devices[cfg.Id] = device;
        }

        // Simulate short warm-up delay before READY
        await Task.Delay(500, cancellationToken);
        foreach (var device in _devices.Values)
        {
            if (device.State == DeviceState.INITIALIZING)
            {
                device.TransitionTo(DeviceState.READY);
                _logger.LogInformation("Virtual Device '{DeviceId}' ({Name}) is now READY.", device.Id, device.Name);
            }
        }
    }

    public IReadOnlyList<Device> GetAllDevices()
    {
        return _devices.Values.ToList().AsReadOnly();
    }

    public bool TryGetDevice(string id, out Device? device)
    {
        return _devices.TryGetValue(id, out device);
    }

    public bool TryReserveDevice(string deviceId, string simulationId, out Device? device, out string? errorMessage)
    {
        if (!_devices.TryGetValue(deviceId, out device))
        {
            errorMessage = $"Device '{deviceId}' does not exist.";
            return false;
        }

        return device.TryReserve(simulationId, out errorMessage);
    }

    public void ReleaseDevice(string deviceId, string simulationId)
    {
        if (_devices.TryGetValue(deviceId, out var device))
        {
            device.Release(simulationId);
        }
    }

    public void SetDeviceState(string deviceId, DeviceState state, string? reason = null)
    {
        if (_devices.TryGetValue(deviceId, out var device))
        {
            device.TransitionTo(state, reason);
            _logger.LogInformation("Device '{DeviceId}' state explicitly set to '{State}'.", deviceId, state);
        }
    }
}
