using AutoMapper;
using Microsoft.Extensions.Logging;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    public class PatientService : IPatientService
    {
        private readonly IPatientRepository _patientRepository;
        private readonly IMapper _mapper;
        private readonly ILogger<PatientService> _logger;

        public PatientService(
            IPatientRepository patientRepository,
            IMapper mapper,
            ILogger<PatientService> logger)
        {
            _patientRepository = patientRepository;
            _mapper = mapper;
            _logger = logger;
        }

        public async Task<ApiResponse<PagedResult<PatientDto>>> GetPatientsAsync(
            PatientQueryParameters parameters,
            CancellationToken cancellationToken = default)
        {
            var pagedPatients = await _patientRepository.GetAllAsync(parameters, cancellationToken);
            return pagedPatients.ToPagedApiResponse<Patient, PatientDto>(_mapper);
        }

        public async Task<ApiResponse<PatientDetailDto>> GetPatientByIdAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            var patient = await _patientRepository.GetByIdAsync(id, includeMedicalProfiles: true, asNoTracking: true, cancellationToken);
            if (patient == null)
            {
                return ApiResponse<PatientDetailDto>.FailureResult(ErrorConstants.PatientMessage.PatientNotFound);
            }

            var dto = _mapper.Map<PatientDetailDto>(patient);
            return ApiResponse<PatientDetailDto>.SuccessResult(dto);
        }

        public async Task<ApiResponse<PatientDetailDto>> GetPatientByCodeAsync(
            string code,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return ApiResponse<PatientDetailDto>.FailureResult(ErrorConstants.PatientMessage.PatientNotFound);
            }

            var patient = await _patientRepository.GetByCodeAsync(code.Trim(), includeMedicalProfiles: true, cancellationToken);
            if (patient == null)
            {
                return ApiResponse<PatientDetailDto>.FailureResult(ErrorConstants.PatientMessage.PatientNotFound);
            }

            var dto = _mapper.Map<PatientDetailDto>(patient);
            return ApiResponse<PatientDetailDto>.SuccessResult(dto);
        }

        public async Task<ApiResponse<PatientDto>> CreatePatientAsync(
            CreatePatientRequest request,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(request.FullName))
            {
                return ApiResponse<PatientDto>.FailureResult("FullName is required.");
            }

            if (!PatientConstants.Gender.TryNormalize(request.Gender, out var normalizedGender))
            {
                return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.InvalidGender);
            }

            if (!PatientConstants.BloodType.TryNormalize(request.BloodType, out var normalizedBloodType))
            {
                return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.InvalidBloodType);
            }

            // The clinic works in Vietnam time: today's date of birth is valid from 00:00 local time
            if (request.DateOfBirth.HasValue && request.DateOfBirth.Value > DateOnly.FromDateTime(ClinicClock.Today))
            {
                return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.InvalidDateOfBirth);
            }

            if (request.DateOfBirth.HasValue && request.DateOfBirth.Value < PatientConstants.EarliestDateOfBirth)
            {
                return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.DateOfBirthTooEarly);
            }

            // Same rule as a walk-in: a Vietnamese mobile number, stored normalized
            string? emergencyPhone = null;
            if (!string.IsNullOrWhiteSpace(request.EmergencyContactPhone))
            {
                if (!PhoneNumberHelper.TryNormalize(request.EmergencyContactPhone, out var validEmergency))
                {
                    return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.InvalidEmergencyPhone);
                }
                emergencyPhone = validEmergency;
            }

            string? normalizedPhone = null;
            if (!string.IsNullOrWhiteSpace(request.PhoneNumber))
            {
                if (PhoneNumberHelper.TryNormalize(request.PhoneNumber, out var validPhone))
                {
                    normalizedPhone = validPhone;
                }
                else
                {
                    return ApiResponse<PatientDto>.FailureResult(ErrorConstants.AuthMessage.InvalidPhone);
                }

                var isPhoneInUse = await _patientRepository.ExistsByPhoneAsync(normalizedPhone, null, cancellationToken);
                if (isPhoneInUse)
                {
                    return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.PhoneExist);
                }
            }

            // One email belongs to one patient record (a family member's record leaves it empty)
            if (!string.IsNullOrWhiteSpace(request.Email) && await _patientRepository.ExistsByEmailAsync(request.Email, null, cancellationToken))
            {
                return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.EmailExist);
            }

            var patientCode = await _patientRepository.NextPatientCodeAsync(cancellationToken);

            var patient = _mapper.Map<Patient>(request);
            patient.PatientCode = patientCode;
            patient.FullName = request.FullName.Trim();
            patient.PhoneNumber = normalizedPhone;
            patient.Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim().ToLowerInvariant();
            patient.Gender = normalizedGender;
            patient.BloodType = normalizedBloodType;
            patient.Address = request.Address?.Trim();
            patient.InsuranceNumber = request.InsuranceNumber?.Trim();
            patient.EmergencyContactName = request.EmergencyContactName?.Trim();
            patient.EmergencyContactPhone = emergencyPhone;
            patient.Notes = request.Notes?.Trim();
            patient.CreatedAt = ClinicClock.UtcNow;

            await _patientRepository.AddAsync(patient, cancellationToken);
            await _patientRepository.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("New patient created: {FullName} (Code: {PatientCode})", patient.FullName, patient.PatientCode);

            var dto = _mapper.Map<PatientDto>(patient);
            return ApiResponse<PatientDto>.SuccessResult(dto, "Patient created successfully");
        }

        public async Task<ApiResponse<PatientDto>> UpdatePatientAsync(
            int id,
            UpdatePatientRequest request,
            CancellationToken cancellationToken = default)
        {
            var patient = await _patientRepository.GetByIdAsync(id, cancellationToken: cancellationToken);
            if (patient == null)
            {
                return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.PatientNotFound);
            }

            if (string.IsNullOrWhiteSpace(request.FullName))
            {
                return ApiResponse<PatientDto>.FailureResult(ErrorConstants.AuthMessage.FullNameRequired);
            }

            if (!PatientConstants.Gender.TryNormalize(request.Gender, out var normalizedGender))
            {
                return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.InvalidGender);
            }

            if (!PatientConstants.BloodType.TryNormalize(request.BloodType, out var normalizedBloodType))
            {
                return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.InvalidBloodType);
            }

            // The clinic works in Vietnam time: today's date of birth is valid from 00:00 local time
            if (request.DateOfBirth.HasValue && request.DateOfBirth.Value > DateOnly.FromDateTime(ClinicClock.Today))
            {
                return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.InvalidDateOfBirth);
            }

            if (request.DateOfBirth.HasValue && request.DateOfBirth.Value < PatientConstants.EarliestDateOfBirth)
            {
                return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.DateOfBirthTooEarly);
            }

            // Same rule as a walk-in: a Vietnamese mobile number, stored normalized. A number saved before this rule
            // is kept as it is when the receptionist did not change it.
            string? emergencyPhone = request.EmergencyContactPhone?.Trim();
            if (!string.IsNullOrWhiteSpace(request.EmergencyContactPhone) && emergencyPhone != patient.EmergencyContactPhone)
            {
                if (!PhoneNumberHelper.TryNormalize(request.EmergencyContactPhone, out var validEmergency))
                {
                    return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.InvalidEmergencyPhone);
                }
                emergencyPhone = validEmergency;
            }

            // An empty phone number or email keeps the current one, so a form that leaves them out does not erase them
            var phoneNumber = patient.PhoneNumber;
            if (!string.IsNullOrWhiteSpace(request.PhoneNumber))
            {
                if (!PhoneNumberHelper.TryNormalize(request.PhoneNumber, out var validPhone))
                {
                    return ApiResponse<PatientDto>.FailureResult(ErrorConstants.AuthMessage.InvalidPhone);
                }

                phoneNumber = validPhone;
            }

            var email = string.IsNullOrWhiteSpace(request.Email) ? patient.Email : request.Email.Trim().ToLowerInvariant();

            var phoneChanged = phoneNumber != null
                && (patient.PhoneNumber == null || !PhoneNumberHelper.GetLookupVariants(phoneNumber).Contains(patient.PhoneNumber));
            var emailChanged = !string.Equals(email, patient.Email, StringComparison.OrdinalIgnoreCase);

            // A patient with an account signs in with this phone number or email and confirms a new one by OTP,
            // so only the patient can change them (PUT /api/me); staff would put the account out of step
            if (!string.IsNullOrEmpty(patient.UserId) && (phoneChanged || emailChanged))
            {
                return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.ContactManagedByAccount);
            }

            if (phoneChanged && await _patientRepository.ExistsByPhoneAsync(phoneNumber!, id, cancellationToken))
            {
                return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.PhoneExist);
            }

            // Checked only when the email changes, so a record that already shared one can still be edited
            if (emailChanged && email != null && await _patientRepository.ExistsByEmailAsync(email, id, cancellationToken))
            {
                return ApiResponse<PatientDto>.FailureResult(ErrorConstants.PatientMessage.EmailExist);
            }

            patient.FullName = request.FullName.Trim();
            patient.PhoneNumber = phoneNumber;
            patient.Email = email;
            patient.DateOfBirth = request.DateOfBirth;
            patient.Gender = normalizedGender;
            patient.BloodType = normalizedBloodType;
            patient.Address = request.Address?.Trim();
            patient.InsuranceNumber = request.InsuranceNumber?.Trim();
            patient.EmergencyContactName = request.EmergencyContactName?.Trim();
            patient.EmergencyContactPhone = emergencyPhone;
            patient.Notes = request.Notes?.Trim();
            patient.UpdatedAt = ClinicClock.UtcNow;

            await _patientRepository.UpdateAsync(patient, cancellationToken);
            await _patientRepository.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("Patient {PatientId} updated: {FullName} (Code: {PatientCode})", id, patient.FullName, patient.PatientCode);

            var dto = _mapper.Map<PatientDto>(patient);
            return ApiResponse<PatientDto>.SuccessResult(dto, "Patient updated successfully");
        }

        public async Task<ApiResponse<bool>> DeletePatientAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            var patient = await _patientRepository.GetByIdAsync(id, cancellationToken: cancellationToken);
            if (patient == null)
            {
                return ApiResponse<bool>.FailureResult(ErrorConstants.PatientMessage.PatientNotFound);
            }

            // A patient with appointments still to come keeps the record; they are cancelled or completed first
            if (await _patientRepository.HasUnfinishedAppointmentsAsync(id, DateOnly.FromDateTime(ClinicClock.Today), cancellationToken))
            {
                return ApiResponse<bool>.FailureResult(ErrorConstants.PatientMessage.HasOpenAppointments);
            }

            patient.DeletedAt = ClinicClock.UtcNow;
            await _patientRepository.UpdateAsync(patient, cancellationToken);
            await _patientRepository.SaveChangesAsync(cancellationToken);

            // A deleted patient no longer signs in: the linked account is locked and its sessions end
            if (!string.IsNullOrEmpty(patient.UserId))
            {
                await _patientRepository.LockAccountAsync(patient.UserId, cancellationToken);
            }

            _logger.LogInformation("Patient {PatientId} soft-deleted.", id);
            return ApiResponse<bool>.SuccessResult(true, "Patient deleted successfully");
        }

        public async Task<ApiResponse<PatientMedicalProfileDto>> AddMedicalProfileAsync(
            int patientId,
            CreateMedicalProfileRequest request,
            string? createdByUserId = null,
            CancellationToken cancellationToken = default)
        {
            var patient = await _patientRepository.GetByIdAsync(patientId, cancellationToken: cancellationToken);
            if (patient == null)
            {
                return ApiResponse<PatientMedicalProfileDto>.FailureResult(ErrorConstants.PatientMessage.PatientNotFound);
            }

            if (!PatientConstants.MedicalProfile.TryNormalizeRecordType(request.RecordType, out var normalizedRecordType))
            {
                return ApiResponse<PatientMedicalProfileDto>.FailureResult(ErrorConstants.PatientMessage.InvalidRecordType);
            }

            if (!PatientConstants.MedicalProfile.TryNormalizeSeverity(request.Severity, out var normalizedSeverity))
            {
                return ApiResponse<PatientMedicalProfileDto>.FailureResult(ErrorConstants.PatientMessage.InvalidSeverity);
            }

            if (!PatientConstants.MedicalProfile.TryNormalizeStatus(request.Status, out var normalizedStatus))
            {
                return ApiResponse<PatientMedicalProfileDto>.FailureResult(ErrorConstants.PatientMessage.InvalidStatus);
            }

            if (request.StartDate.HasValue && request.EndDate.HasValue && request.StartDate.Value > request.EndDate.Value)
            {
                return ApiResponse<PatientMedicalProfileDto>.FailureResult(ErrorConstants.PatientMessage.MedicalProfileDateRange);
            }

            var profile = _mapper.Map<PatientMedicalProfile>(request);
            profile.PatientId = patientId;
            profile.RecordType = normalizedRecordType!;
            profile.Title = request.Title.Trim();
            profile.Description = request.Description?.Trim();
            profile.Severity = normalizedSeverity;
            profile.Status = normalizedStatus!;
            profile.CreatedByUserId = createdByUserId;
            profile.CreatedAt = ClinicClock.UtcNow;

            await _patientRepository.AddMedicalProfileAsync(profile, cancellationToken);
            await _patientRepository.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("Medical profile added for patient {PatientId}: {Title} ({RecordType})", patientId, profile.Title, profile.RecordType);

            var dto = _mapper.Map<PatientMedicalProfileDto>(profile);
            return ApiResponse<PatientMedicalProfileDto>.SuccessResult(dto, "Medical profile added successfully");
        }
    }
}
