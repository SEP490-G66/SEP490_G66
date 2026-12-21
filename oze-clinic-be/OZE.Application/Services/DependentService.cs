using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Helpers;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    // A dependent is a patient record with no account (UserId null) and ManagedByUserId = the holder. It starts
    // provisional, like a booking without an account: at the first check-in the receptionist links it to the clinic's
    // existing record of that person or makes it a real record. Its optional phone is never used to match records
    // (guest booking, linking walk-in records when someone registers); without one the clinic reaches the holder.
    public class DependentService : IDependentService
    {
        private const int FullNameMaxLength = 100;

        private readonly IPatientRepository _patientRepository;

        public DependentService(IPatientRepository patientRepository)
        {
            _patientRepository = patientRepository;
        }

        public async Task<List<DependentResponse>> GetMineAsync(string userId, CancellationToken cancellationToken = default)
        {
            var today = DateOnly.FromDateTime(ClinicClock.Today);
            var result = new List<DependentResponse>();
            foreach (var dependent in await _patientRepository.GetDependentsAsync(userId, cancellationToken))
            {
                result.Add(ToResponse(dependent, await _patientRepository.HasUnfinishedAppointmentsAsync(dependent.Id, today, cancellationToken)));
            }
            return result;
        }

        public async Task<DependentResponse> CreateAsync(string userId, DependentRequest request, CancellationToken cancellationToken = default)
        {
            var (fullName, dateOfBirth, gender, relationship, phone) = Validate(request);
            var count = (await _patientRepository.GetDependentsAsync(userId, cancellationToken))?.Count ?? 0;
            ConditionGuard.ThrowIf(count >= PatientConstants.MaxDependents, ErrorConstants.DependentMessage.TooMany);
            var dependent = new Patient
            {
                ManagedByUserId = userId,
                IsProvisional = true,
                PatientCode = PatientCodeHelper.GenerateProvisional(),
                FullName = fullName,
                DateOfBirth = dateOfBirth,
                Gender = gender,
                Relationship = relationship,
                PhoneNumber = phone,
                CreatedAt = ClinicClock.UtcNow
            };
            await _patientRepository.AddAsync(dependent, cancellationToken);
            await _patientRepository.SaveChangesAsync(cancellationToken);
            return ToResponse(dependent, false);
        }

        public async Task<DependentResponse> UpdateAsync(string userId, int id, DependentRequest request, CancellationToken cancellationToken = default)
        {
            var dependent = await _patientRepository.GetDependentAsync(userId, id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(dependent != null, ErrorConstants.DependentMessage.NotFound);

            var (fullName, dateOfBirth, gender, relationship, phone) = Validate(request);
            dependent!.FullName = fullName;
            dependent.DateOfBirth = dateOfBirth;
            dependent.Gender = gender;
            dependent.Relationship = relationship;
            dependent.PhoneNumber = phone;
            dependent.UpdatedAt = ClinicClock.UtcNow;
            await _patientRepository.SaveChangesAsync(cancellationToken);

            var today = DateOnly.FromDateTime(ClinicClock.Today);
            return ToResponse(dependent, await _patientRepository.HasUnfinishedAppointmentsAsync(dependent.Id, today, cancellationToken));
        }

        // Soft delete: the visits, plans and invoices of the profile stay for the clinic's records
        public async Task DeleteAsync(string userId, int id, CancellationToken cancellationToken = default)
        {
            var dependent = await _patientRepository.GetDependentAsync(userId, id, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(dependent != null, ErrorConstants.DependentMessage.NotFound);
            var today = DateOnly.FromDateTime(ClinicClock.Today);
            ConditionGuard.ThrowIf(await _patientRepository.HasUnfinishedAppointmentsAsync(dependent!.Id, today, cancellationToken),
                ErrorConstants.DependentMessage.HasOpenAppointment);

            dependent.DeletedAt = ClinicClock.UtcNow;
            dependent.UpdatedAt = ClinicClock.UtcNow;
            await _patientRepository.SaveChangesAsync(cancellationToken);
        }

        private static (string FullName, DateOnly DateOfBirth, string Gender, string Relationship, string? Phone) Validate(DependentRequest? request)
        {
            var fullName = request?.FullName?.Trim() ?? string.Empty;
            ConditionGuard.Ensure(fullName.Length > 0, ErrorConstants.DependentMessage.FullNameRequired);
            ConditionGuard.Ensure(fullName.Length <= FullNameMaxLength, ErrorConstants.DependentMessage.FullNameTooLong);
            ConditionGuard.Ensure(request!.DateOfBirth.HasValue, ErrorConstants.DependentMessage.DateOfBirthRequired);
            ConditionGuard.Ensure(request.DateOfBirth!.Value <= DateOnly.FromDateTime(ClinicClock.Today), ErrorConstants.DependentMessage.DateOfBirthInFuture);
            ConditionGuard.Ensure(request.DateOfBirth.Value >= PatientConstants.EarliestDateOfBirth, ErrorConstants.PatientMessage.DateOfBirthTooEarly);
            ConditionGuard.Ensure(PatientConstants.IsOldEnoughToBook(request.DateOfBirth.Value, DateOnly.FromDateTime(ClinicClock.Today)), ErrorConstants.DependentMessage.TooYoungToBook);
            ConditionGuard.Ensure(!string.IsNullOrWhiteSpace(request.Gender), ErrorConstants.DependentMessage.GenderRequired);
            ConditionGuard.Ensure(PatientConstants.Gender.TryNormalize(request.Gender, out var gender), ErrorConstants.PatientMessage.InvalidGender);
            ConditionGuard.Ensure(PatientConstants.Relationship.TryNormalize(request.Relationship, out var relationship), ErrorConstants.DependentMessage.RelationshipInvalid);
            string? phone = null;
            if (!string.IsNullOrWhiteSpace(request.PhoneNumber))
            {
                ConditionGuard.Ensure(PhoneNumberHelper.TryNormalize(request.PhoneNumber, out var normalized), ErrorConstants.AuthMessage.InvalidPhone);
                phone = normalized;
            }
            return (fullName, request.DateOfBirth.Value, gender!, relationship, phone);
        }

        private static DependentResponse ToResponse(Patient patient, bool hasOpenAppointment) => new()
        {
            Id = patient.Id,
            PatientCode = patient.PatientCode,
            FullName = patient.FullName,
            DateOfBirth = patient.DateOfBirth,
            Gender = patient.Gender,
            Relationship = patient.Relationship,
            PhoneNumber = patient.PhoneNumber,
            IsProvisional = patient.IsProvisional,
            HasOpenAppointment = hasOpenAppointment
        };
    }
}
