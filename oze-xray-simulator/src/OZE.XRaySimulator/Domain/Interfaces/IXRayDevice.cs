using OZE.XRaySimulator.Domain.Entities;
using OZE.XRaySimulator.Domain.Enums;

namespace OZE.XRaySimulator.Domain.Interfaces;

/// <summary>
/// Đại diện cho giao diện điều khiển và giám sát trạng thái của một thiết bị X-quang giả lập.
/// </summary>
public interface IXRayDevice
{
    /// <summary>Mã định danh duy nhất của thiết bị X-quang.</summary>
    string DeviceId { get; }

    /// <summary>Trạng thái vận hành hiện tại của thiết bị (READY, BUSY, OFFLINE, ERROR,...).</summary>
    DeviceState CurrentState { get; }

    /// <summary>Truy vấn thông tin trạng thái chi tiết hiện thời của thiết bị.</summary>
    Task<Device> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>Chuyển đổi trạng thái thiết bị sang trạng thái mục tiêu kèm lý do (nếu có).</summary>
    Task TransitionStateAsync(DeviceState targetState, string? reason = null, CancellationToken cancellationToken = default);
}
