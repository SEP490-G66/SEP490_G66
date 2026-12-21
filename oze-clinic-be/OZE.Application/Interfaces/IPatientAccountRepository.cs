using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Application.Interfaces
{
    public interface IPatientAccountRepository
    {
        Task<PagedResult<PatientAccountResponse>> GetPageAsync(PatientAccountQueryRequest query, DateOnly today);
        // Null when the user does not exist or is not a patient account
        Task<PatientAccountDetailResponse?> GetDetailAsync(string userId, DateOnly today);
        Task<bool> IsPatientAccountAsync(string userId);
    }
}
