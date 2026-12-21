using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Application.Interfaces
{
    public interface IPatientAccountService
    {
        Task<PagedResult<PatientAccountResponse>> GetPageAsync(PatientAccountQueryRequest query);
        Task<PatientAccountDetailResponse> GetDetailAsync(string userId);
        Task<PatientAccountDetailResponse> DeactivateAsync(string userId);
        Task<PatientAccountDetailResponse> ActivateAsync(string userId);
    }
}
