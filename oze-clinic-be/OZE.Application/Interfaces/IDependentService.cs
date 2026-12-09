using OZE.Common.Models;

namespace OZE.Application.Interfaces
{
    // Family members a patient account manages and books for
    public interface IDependentService
    {
        Task<List<DependentResponse>> GetMineAsync(string userId, CancellationToken cancellationToken = default);
        Task<DependentResponse> CreateAsync(string userId, DependentRequest request, CancellationToken cancellationToken = default);
        Task<DependentResponse> UpdateAsync(string userId, int id, DependentRequest request, CancellationToken cancellationToken = default);
        Task DeleteAsync(string userId, int id, CancellationToken cancellationToken = default);
    }
}
