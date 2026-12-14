using OZE.Domain.Entities;

namespace OZE.Application.Interfaces
{
    public interface IRegistrationRepository
    {
        // Next patient code from the PatientCodeNumbers sequence (BN000001, BN000002, ...)
        Task<string> NextPatientCodeAsync(CancellationToken cancellationToken = default);
        Task<ApplicationUser?> FindUserByPhoneAsync(IReadOnlyCollection<string> phoneNumbers);
        // Provisional records (booked without an account) of these phones
        Task<List<Patient>> FindProvisionalPatientsByPhoneAsync(IReadOnlyCollection<string> phoneNumbers);
        Task<List<Patient>> FindUnlinkedPatientsByPhoneAsync(IReadOnlyCollection<string> phoneNumbers);
        // Every patient record with one of these phone numbers, with or without an account
        Task<List<Patient>> FindPatientsByPhoneAsync(IReadOnlyCollection<string> phoneNumbers);
        Task<bool> IsPatientEmailInUseAsync(string email, int? excludedPatientId = null);

        // Commits only when shouldCommit returns true for the result; otherwise every change is rolled back.
        Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action, Func<T, bool> shouldCommit);
    }
}
