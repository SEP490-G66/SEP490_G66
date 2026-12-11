using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    public class DoctorRoomService : IDoctorRoomService
    {
        private readonly IQueueRepository _queueRepository;

        public DoctorRoomService(IQueueRepository queueRepository)
        {
            _queueRepository = queueRepository;
        }

        public async Task<DoctorRoomResponse> GetAsync(string doctorUserId, CancellationToken cancellationToken = default)
        {
            var doctorId = await _queueRepository.GetStaffProfileIdByUserIdAsync(doctorUserId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(doctorId.HasValue, ErrorConstants.MedicalRecordMessage.DoctorNotFound);

            // Already in call order (skipped last, then priority, then number)
            var entries = await _queueRepository.GetActiveEntriesAsync(QueueConstants.ExaminationType, null, doctorId, cancellationToken);
            var appointmentIds = entries.Select(x => x.AppointmentId).ToList();

            // Open imaging entry of each patient of this room (one per appointment is enough to tell the stage)
            var imagingEntries = (await _queueRepository.GetActiveEntriesAsync(QueueConstants.ImagingType, null, null, cancellationToken))
                .Where(x => appointmentIds.Contains(x.AppointmentId))
                .GroupBy(x => x.AppointmentId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Status != QueueConstants.Waiting).First());
            var atImaging = imagingEntries.Keys.ToHashSet();
            var paying = (await _queueRepository.GetAppointmentsAwaitingImagingPaymentAsync(cancellationToken) ?? new HashSet<long>())
                .Where(appointmentIds.Contains)
                .ToHashSet();
            var imaged = (await _queueRepository.GetAppointmentsWithImagingTakenAsync(appointmentIds, cancellationToken) ?? new HashSet<long>())
                .ToHashSet();
            var services = appointmentIds.Count == 0
                ? new List<AppointmentServiceItem>()
                : await _queueRepository.GetServiceItemsAsync(appointmentIds, cancellationToken);
            var done = await _queueRepository.GetCompletedTodayAsync(QueueConstants.ExaminationType, doctorId!.Value, cancellationToken);

            return new DoctorRoomResponse
            {
                Queue = entries.Select(entry => ToPatient(entry, imagingEntries.GetValueOrDefault(entry.AppointmentId), paying.Contains(entry.AppointmentId),
                    imaged.Contains(entry.AppointmentId), services)).ToList(),
                Done = done.Select(entry => new DoctorRoomDoneResponse
                {
                    AppointmentId = entry.AppointmentId,
                    QueueNumber = entry.QueueNumber,
                    PatientName = entry.Appointment?.Patient?.FullName?.Trim() ?? string.Empty,
                    CompletedAt = entry.CompletedAt
                }).ToList()
            };
        }

        private static DoctorRoomPatientResponse ToPatient(QueueEntry entry, QueueEntry? imagingEntry, bool payingForImaging, bool imagingTaken, List<AppointmentServiceItem> services)
        {
            var atImaging = imagingEntry != null;
            var appointment = entry.Appointment;
            var patient = appointment?.Patient;
            var examination = appointment?.Examination;
            return new DoctorRoomPatientResponse
            {
                QueueEntryId = entry.Id,
                AppointmentId = entry.AppointmentId,
                AppointmentCode = $"LH{entry.AppointmentId:D6}",
                ExaminationId = examination?.Id,
                ExaminationStatus = examination?.ExaminationStatus,
                QueueNumber = entry.QueueNumber,
                Status = entry.Status,
                Priority = entry.Priority,
                SkipCount = entry.SkipCount,
                // Paying for the X-ray at the desk counts as away at imaging: the doctor cannot call the patient yet
                AtImaging = atImaging || payingForImaging,
                PayingForImaging = payingForImaging,
                // Back from the imaging room with an X-ray taken; not after an order cancelled before it was paid, nor
                // back from the desk after paying a treatment session
                IsReturning = imagingTaken && !atImaging && !payingForImaging
                    && examination?.ExaminationStatus == ExaminationConstants.InProgress && entry.Status != QueueConstants.InProgress,
                ImagingStage = imagingEntry != null
                    ? (imagingEntry.Status == QueueConstants.Waiting ? QueueConstants.ImagingStageWaiting : QueueConstants.ImagingStageInProgress)
                    : imagingTaken && !payingForImaging && examination?.ExaminationStatus == ExaminationConstants.InProgress && entry.Status != QueueConstants.InProgress
                        ? QueueConstants.ImagingStageDone
                        : null,
                IsImagingRetake = imagingEntry?.Priority == PriorityConstants.Urgent,
                CalledAt = entry.CalledAt,
                StartedAt = entry.StartedAt,
                CheckInAt = appointment?.CheckInAt,
                TimeSlotStart = appointment?.TimeSlotStart,
                TimeSlotEnd = appointment?.TimeSlotEnd,
                Reason = examination?.ChiefComplaint ?? appointment?.Notes,
                Note = entry.Notes,
                PatientId = appointment?.PatientId ?? 0,
                PatientCode = patient?.PatientCode ?? string.Empty,
                PatientName = patient?.FullName?.Trim() ?? string.Empty,
                Gender = patient?.Gender,
                DateOfBirth = patient?.DateOfBirth,
                PhoneNumber = patient?.PhoneNumber,
                Address = patient?.Address,
                EmergencyContactPhone = patient?.EmergencyContactPhone,
                Services = services
                    .Where(x => x.AppointmentId == entry.AppointmentId)
                    .Select(x => new DoctorRoomServiceResponse
                    {
                        ServiceId = x.ServiceId,
                        VariantId = x.VariantId,
                        Name = x.Variant == null ? x.Service.ServiceName : $"{x.Service.ServiceName} - {x.Variant.VariantName}"
                    }).ToList()
            };
        }
    }
}
