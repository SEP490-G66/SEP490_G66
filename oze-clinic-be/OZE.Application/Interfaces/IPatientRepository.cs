using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Domain.Entities;

namespace OZE.Application.Interfaces
{
    public interface IPatientRepository
    {
        // Next patient code from the PatientCodeNumbers sequence (BN000001, BN000002, ...)
        Task<string> NextPatientCodeAsync(CancellationToken cancellationToken = default);
        // The record is tracked, so its changes are saved together with the account by UserManager.UpdateAsync.
        Task<Patient?> GetByUserIdAsync(string userId);
        // Locks the account for good, ends its sessions and access tokens
        Task LockAccountAsync(string userId, CancellationToken cancellationToken = default);
        // Appointments of the given day or later that are not finished yet
        Task<bool> HasUnfinishedAppointmentsAsync(int patientId, DateOnly today, CancellationToken cancellationToken = default);
        Task<bool> IsPhoneInUseAsync(IReadOnlyCollection<string> phoneNumbers, int excludedPatientId);

        // Family members the account books for, oldest profile first
        Task<List<Patient>> GetDependentsAsync(string userId, CancellationToken cancellationToken = default);
        // One family member of the account (tracked), or null
        Task<Patient?> GetDependentAsync(string userId, int id, CancellationToken cancellationToken = default);
        // A profile the account may act for: its own (patientId null or its own id) or one of its family members; null otherwise
        Task<Patient?> GetAccessibleAsync(string userId, int? patientId, CancellationToken cancellationToken = default);

        Task<Patient?> GetByIdAsync(int id, bool includeMedicalProfiles = false, bool asNoTracking = false, CancellationToken cancellationToken = default);
        Task<Patient?> GetByCodeAsync(string patientCode, bool includeMedicalProfiles = false, CancellationToken cancellationToken = default);
        Task<PagedResult<Patient>> GetAllAsync(PatientQueryParameters parameters, CancellationToken cancellationToken = default);
        Task<bool> ExistsByPhoneAsync(string phone, int? excludeId = null, CancellationToken cancellationToken = default);
        Task<bool> ExistsByEmailAsync(string email, int? excludeId = null, CancellationToken cancellationToken = default);
        Task AddAsync(Patient patient, CancellationToken cancellationToken = default);
        Task UpdateAsync(Patient patient, CancellationToken cancellationToken = default);
        Task AddMedicalProfileAsync(PatientMedicalProfile profile, CancellationToken cancellationToken = default);
        Task SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
