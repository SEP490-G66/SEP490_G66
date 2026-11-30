using OZE.Common.Models;

namespace OZE.Application.Interfaces
{
    // The fake clinic time a clinic manager sets on the admin screen (test servers only)
    public interface IClinicClockService
    {
        Task<ClinicClockSettingResponse> GetAsync(CancellationToken cancellationToken = default);
        Task<ClinicClockSettingResponse> SetAsync(SetClinicClockRequest request, string userId, CancellationToken cancellationToken = default);
        Task<ClinicClockSettingResponse> ClearAsync(string userId, CancellationToken cancellationToken = default);
        // At startup: puts the saved fake time back in force; a running clock carries on as if it never stopped
        Task ApplySavedAsync(CancellationToken cancellationToken = default);
    }
}
