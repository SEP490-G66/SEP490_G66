using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace OZE.Application.Interfaces
{
    public interface IAppointmentRepository
    {
        // True when the doctor has ended a shift on that date
        Task<bool> HasEndedShiftAsync(int doctorId, DateOnly date);
        // Doctor shifts still open from..to (pass from = to for one day): a shift the doctor has ended is not offered any more
        Task<List<StaffSchedule>> GetDoctorShiftsInRangeAsync(DateOnly from, DateOnly to, int? doctorId);
        // Appointments that still hold a slot (not cancelled or no-show) from..to (pass from = to for one day)
        Task<List<Appointment>> GetActiveAppointmentsInRangeAsync(DateOnly from, DateOnly to, IReadOnlyCollection<int> doctorIds);
        Task<string?> GetConfigValueAsync(string configKey);
        Task AddPatientAsync(Patient patient);
        Task<Patient?> GetPatientByUserIdAsync(string userId);
        // The account's own profile (patientId null) or one of its family members; null when the account may not act for it
        Task<Patient?> GetAccessiblePatientAsync(string userId, int? patientId);
        Task<Patient?> GetPatientByIdAsync(int patientId);        Task AddAsync(Appointment appointment);
        Task SaveChangesAsync();
        // Runs the action in one serializable transaction. Tries again when the database gives it up for another booking
        // (a deadlock, or another booking that took the same doctor and start time first); throws DuplicateRequestException
        // when a booking with the same idempotency key was saved first
        Task<T> ExecuteSerializableAsync<T>(Func<Task<T>> action);
        // Id and creator of the booking saved with this idempotency key, null when there is none
        Task<(long Id, string? CreatedByUserId)?> FindByIdempotencyKeyAsync(string key);

        Task<List<Appointment>> GetDoctorAppointmentsAsync(int doctorId, DateOnly fromDate, DateOnly toDate);

        Task<List<Service>> GetServicesByIdsAsync(IReadOnlyCollection<int> serviceIds);
        Task<List<ServiceVariant>> GetVariantsByIdsAsync(IReadOnlyCollection<int> variantIds);
        Task<List<Service>> GetBookableServicesAsync();

        // Checked-in appointments of one day, all doctors when doctorId is null
        Task<List<Appointment>> GetWaitingAppointmentsAsync(DateOnly date, int? doctorId, CancellationToken cancellationToken = default);
        Task<int?> GetStaffProfileIdByUserIdAsync(string userId);
        Task<Appointment?> GetByIdWithDetailsAsync(long id, CancellationToken cancellationToken = default);
        // Same as GetByIdWithDetailsAsync plus the examination of the appointment (tracked, so it can be updated)
        Task<Appointment?> GetByIdWithExaminationAsync(long id, CancellationToken cancellationToken = default);
        // Shifts of that day the doctor has ended
        Task<List<StaffSchedule>> GetEndedShiftsAsync(DateOnly date);
        // Appointments of these doctors on one day in these statuses, with the patient, the doctor, the examination and the queue entries
        Task<List<Appointment>> GetAppointmentsOfDoctorsAsync(DateOnly date, IReadOnlyCollection<int> doctorIds, IReadOnlyCollection<string> statuses);
        // PENDING appointments from that day on, with the patient and the doctor (read only)
        Task<List<Appointment>> GetPendingFromAsync(DateOnly fromDate, CancellationToken cancellationToken = default);
        // Pending, confirmed, checked-in and in-service appointments of the doctor on one day, with the patient and the examination (tracked, so they can be updated)
        Task<List<Appointment>> GetDoctorOpenAppointmentsAsync(int doctorId, DateOnly date, CancellationToken cancellationToken = default);
        // True when the doctor already has a patient being examined (IN_SERVICE) on that date
        // Another patient is with the doctor now: IN_SERVICE and not back in the waiting list (a patient sent for an X-ray
        // stays IN_SERVICE but waits in the examination queue)
        Task<bool> HasAppointmentInServiceAsync(int doctorId, DateOnly date, long exceptAppointmentId);
        // True when the patient has an appointment of today or later that is not finished yet
        Task<bool> HasUnfinishedAppointmentAsync(int patientId, long? excludeAppointmentId = null);
        // A family member's provisional record linked to an existing record: its other appointments follow
        Task MovePatientAppointmentsAsync(int fromPatientId, int toPatientId);
        Task<List<Appointment>> GetPatientAppointmentsOnDateAsync(int patientId, DateOnly date);
        // Whether the patient has another appointment (not cancelled, no-show or completed) overlapping [start, end) that day
        Task<bool> HasPatientOverlapAsync(int patientId, DateOnly date, TimeOnly start, TimeOnly end, long? excludeAppointmentId = null);

        // Cancels the PENDING bookings whose time is at or before cutoff (clinic time); returns them for the patient notice
        Task<List<Appointment>> CancelUnconfirmedAsync(DateTime cutoff, string reason, CancellationToken cancellationToken = default);
        // Visits up to that day still pending, confirmed or checked in, that no doctor has started
        Task<List<long>> GetOpenAppointmentIdsUntilAsync(DateOnly lastDate, CancellationToken cancellationToken = default);
        // True when the patient has a treatment plan being carried out (Approved or InProgress)
        Task<bool> HasActiveTreatmentPlanAsync(int patientId);
        // A session of a treatment plan with its plan and the plan's other sessions (read only)
        Task<TreatmentPlanStage?> GetTreatmentStageAsync(long stageId);
        // True when an appointment that is not cancelled or no-show is booked for this session
        Task<bool> IsTreatmentStageBookedAsync(long stageId, long? excludeAppointmentId = null);
        Task<PagedResult<Appointment>> GetAppointmentsAsync(AppointmentQueryParameters parameters, CancellationToken cancellationToken = default);
        Task UpdateAsync(Appointment appointment);

        // Swaps the service lines of a tracked appointment; saved with the next UpdateAsync
        void ReplaceServiceItems(Appointment appointment, IEnumerable<AppointmentServiceItem> items);

        // The appointment is already tracked. The examination insert and the status change are one save.
        // What an examination holds when the doctor completes it
        Task<(int Diagnoses, int DraftPrescriptionsWithItems)> GetExaminationCompletionCountsAsync(long examinationId, CancellationToken cancellationToken = default);
        // A treatment plan of the examination the patient has neither agreed to nor rejected
        Task<bool> HasUndecidedPlanAsync(long examinationId, CancellationToken cancellationToken = default);
        // A draft prescription with no medication is only a leftover
        Task RemoveEmptyDraftPrescriptionsAsync(long examinationId, CancellationToken cancellationToken = default);
        Task SaveStartedExaminationAsync(Appointment appointment, Examination examination, CancellationToken cancellationToken = default);
    }
}
