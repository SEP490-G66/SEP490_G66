using OZE.Common.Models;

namespace OZE.Application.Interfaces
{
    public interface IAppointmentChangeRequestService
    {
        Task<AppointmentChangeRequestResponse> CreateAsync(string patientUserId, CreateAppointmentChangeRequest request, CancellationToken cancellationToken = default);
        Task<List<AppointmentChangeRequestResponse>> GetMineAsync(string patientUserId, int? patientId = null, CancellationToken cancellationToken = default);
        Task<AppointmentChangeRequestResponse> WithdrawAsync(string patientUserId, long id, CancellationToken cancellationToken = default);
        Task<List<AppointmentChangeRequestResponse>> GetAllAsync(string? status, CancellationToken cancellationToken = default);
        Task<AppointmentChangeRequestResponse> ResolveAsync(string staffUserId, long id, ResolveAppointmentChangeRequest request, CancellationToken cancellationToken = default);
        Task<ChangeRequestFinanceResponse> GetFinanceAsync(long id, CancellationToken cancellationToken = default);
        Task<List<AppointmentChangeRequestResponse>> GetWaitingForDoctorAsync(string doctorUserId, CancellationToken cancellationToken = default);
        Task<AppointmentChangeRequestResponse> DecideAsync(string doctorUserId, long id, DecideAppointmentChangeRequest request, CancellationToken cancellationToken = default);
    }
}
