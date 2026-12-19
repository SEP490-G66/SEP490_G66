using OZE.Application.Helpers;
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

            // A patient at imaging is PAUSED and only in the imaging queue: back here (WAITING) once the result is sent.
            // Same order as "call next" (WaitingOrder: priority first), so the patient on top is the one called
            var lateValue = await _queueRepository.GetConfigValueAsync(ConfigKeyConstants.CheckInLateMinutes, cancellationToken);
            var lateMinutes = int.TryParse(lateValue, out var late) ? late : 0;
            var examEntries = (await _queueRepository.GetActiveEntriesAsync(QueueConstants.ExaminationType, null, doctorId, cancellationToken))
                ?? new List<QueueEntry>();
            var entries = WaitingOrder.Sort(examEntries.Where(x => x.Status != QueueConstants.Paused), e => e.Appointment, e => e.SkipCount, lateMinutes);
            // This doctor's patients away at imaging: shown apart, after the queue, and never called from here
            var atImaging = examEntries.Where(x => x.Status == QueueConstants.Paused).OrderBy(x => x.QueueNumber).ToList();
            // Patients sent to this doctor's minor surgery room once their examination was finished (priority, missed calls, number)
            var surgery = QueueOrder.Sort((await _queueRepository.GetActiveEntriesAsync(QueueConstants.MinorSurgeryType, null, doctorId, cancellationToken))
                ?? new List<QueueEntry>());
            // One list for the doctor: the higher priority first, each queue keeping its own order inside a priority
            var all = entries.Concat(surgery).OrderByDescending(x => x.Priority).ToList();
            var appointmentIds = all.Concat(atImaging).Select(x => x.AppointmentId).Distinct().ToList();

            var imaged = (await _queueRepository.GetAppointmentsWithImagingTakenAsync(appointmentIds, cancellationToken) ?? new HashSet<long>())
                .ToHashSet();
            var services = appointmentIds.Count == 0
                ? new List<AppointmentServiceItem>()
                : await _queueRepository.GetServiceItemsAsync(appointmentIds, cancellationToken) ?? new List<AppointmentServiceItem>();
            var procedures = surgery.Count == 0
                ? new List<MinorSurgeryProcedure>()
                : await _queueRepository.GetMinorSurgeryProceduresAsync(surgery.Select(x => x.Id).ToList(), cancellationToken) ?? new List<MinorSurgeryProcedure>();
            var done = ((await _queueRepository.GetCompletedTodayAsync(QueueConstants.ExaminationType, doctorId!.Value, cancellationToken)) ?? new List<QueueEntry>())
                .Concat((await _queueRepository.GetCompletedTodayAsync(QueueConstants.MinorSurgeryType, doctorId.Value, cancellationToken)) ?? new List<QueueEntry>())
                .OrderByDescending(x => x.CompletedAt)
                .ToList();

            return new DoctorRoomResponse
            {
                Queue = all.Select(entry => ToPatient(entry, imaged.Contains(entry.AppointmentId), services, procedures)).ToList(),
                AtImaging = atImaging.Select(entry => ToPatient(entry, false, services, procedures)).ToList(),
                Done = done.Select(entry => new DoctorRoomDoneResponse
                {
                    AppointmentId = entry.AppointmentId,
                    QueueType = entry.QueueType,
                    QueueNumber = entry.QueueNumber,
                    PatientName = entry.Appointment?.Patient?.FullName?.Trim() ?? string.Empty,
                    CompletedAt = entry.CompletedAt,
                    CalledAheadOf = entry.CalledAheadOf
                }).ToList()
            };
        }

        private static DoctorRoomPatientResponse ToPatient(QueueEntry entry, bool imagingTaken, List<AppointmentServiceItem> services, List<MinorSurgeryProcedure> procedures)
        {
            var appointment = entry.Appointment;
            var patient = appointment?.Patient;
            var examination = appointment?.Examination;
            var returning = entry.QueueType == QueueConstants.ExaminationType
                && imagingTaken && examination?.ExaminationStatus == ExaminationConstants.InProgress && entry.Status != QueueConstants.InProgress;
            return new DoctorRoomPatientResponse
            {
                QueueEntryId = entry.Id,
                QueueType = entry.QueueType,
                AppointmentId = entry.AppointmentId,
                AppointmentCode = $"LH{entry.AppointmentId:D6}",
                ExaminationId = examination?.Id,
                ExaminationStatus = examination?.ExaminationStatus,
                QueueNumber = entry.QueueNumber,
                Status = entry.Status,
                Priority = entry.Priority,
                PriorityReason = QueueOrder.PriorityReasonOf(entry),
                SkipCount = entry.SkipCount,
                // Back from the imaging room with an X-ray taken; not after an order cancelled before it was paid, nor
                // back from the desk after paying a treatment session
                IsReturning = returning,
                ImagingStage = returning ? QueueConstants.ImagingStageDone : null,
                CalledAt = entry.CalledAt,
                CalledAheadOf = entry.CalledAheadOf,
                StartedAt = entry.StartedAt,
                ElapsedSeconds = entry.ElapsedSeconds,
                RunningSince = entry.RunningSince,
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
                    }).ToList(),
                Procedures = procedures
                    .Where(x => x.QueueEntryId == entry.Id)
                    .Select(x => new MinorSurgeryProcedureResponse
                    {
                        Id = x.Id,
                        ProcedureId = x.ProcedureCatalogItemId,
                        Name = x.Name,
                        Description = x.Description,
                        UnitPrice = x.UnitPrice,
                        CreatedAt = x.CreatedAt
                    }).ToList()
            };
        }
    }
}
