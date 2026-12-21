using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Domain.Entities;

namespace OZE.Application.Interfaces
{
    public interface IExaminationRepository
    {
        // Tracked, with the appointment's services and the diagnoses, so changes are saved together
        Task<Examination?> GetForWorkAsync(long examinationId, CancellationToken cancellationToken = default);
        Task<Service?> GetServiceAsync(int serviceId, CancellationToken cancellationToken = default);
        Task<ServiceVariant?> GetVariantAsync(int variantId, CancellationToken cancellationToken = default);
        Task<string?> GetConfigValueAsync(string configKey);
        void RemoveServiceItem(AppointmentServiceItem item);
        void RemoveDiagnosis(ClinicalDiagnosis diagnosis);
        void RemoveToothFinding(ExaminationToothFinding finding);
        void RemovePrescriptionItem(PrescriptionItem item);
        // Removes the prescription together with all of its medications
        void RemovePrescription(Prescription prescription);
        Task<Examination?> GetByIdWithFollowUpAsync(long examinationId, CancellationToken cancellationToken = default);
        // The examination whose follow-up was booked as this appointment
        Task<long?> GetIdByFollowUpAppointmentAsync(long appointmentId, CancellationToken cancellationToken = default);
        Task<PagedResult<Examination>> GetFollowUpsAsync(FollowUpQueryParameters parameters, CancellationToken cancellationToken = default);
        Task<List<Examination>> GetDueFollowUpsAsync(DateOnly targetDate, CancellationToken cancellationToken = default);
        Task<Patient?> GetPatientByUserIdAsync(string userId, CancellationToken cancellationToken = default);
        Task<List<Examination>> GetPatientFollowUpsAsync(int patientId, CancellationToken cancellationToken = default);
        // Addenda of a locked examination, oldest first, with the doctor who wrote each
        Task<List<ClinicalRecordAddendum>> GetAddendaAsync(long examinationId, CancellationToken cancellationToken = default);
        Task AddAddendumAsync(ClinicalRecordAddendum addendum, CancellationToken cancellationToken = default);
        Task SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
