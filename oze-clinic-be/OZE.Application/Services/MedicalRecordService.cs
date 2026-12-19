using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Common.Models.Base;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OZE.Application.Services
{
    public class MedicalRecordService : IMedicalRecordService
    {
        private readonly IMedicalRecordRepository _medicalRecordRepository;
        private readonly IStaffRepository _staffRepository;

        public MedicalRecordService(IMedicalRecordRepository medicalRecordRepository, IStaffRepository staffRepository)
        {
            _medicalRecordRepository = medicalRecordRepository;
            _staffRepository = staffRepository;
        }

        public async Task<PagedResult<DoctorPatientResponse>> GetMyPatientsAsync(string userId, DoctorPatientQuery query, CancellationToken cancellationToken = default)
        {
            var doctor = await _staffRepository.GetByUserIdAsync(userId);
            ConditionGuard.Ensure<NotFoundException>(doctor != null, ErrorConstants.MedicalRecordMessage.DoctorNotFound);

            var keyword = string.IsNullOrWhiteSpace(query.SearchKeyword) ? null : query.SearchKeyword.Trim();
            return await _medicalRecordRepository.GetDoctorPatientsAsync(
                doctor!.Id, keyword, PhoneDigitsOf(keyword), query.PageNumber, query.PageSize, cancellationToken);
        }

        // Phones are stored as +84…: "0912 345", "+84912" or "912345" all search the digits after the prefix.
        // Null when the keyword is not a phone number (a name or a patient code).
        internal static string? PhoneDigitsOf(string? keyword)
        {
            if (keyword == null)
            {
                return null;
            }

            var digits = Regex.Replace(keyword, @"[\s.\-]", string.Empty);
            if (!Regex.IsMatch(digits, @"^\+?\d{3,}$"))
            {
                return null;
            }

            if (digits.StartsWith("+84"))
            {
                digits = digits[3..];
            }
            else if (digits.StartsWith('0'))
            {
                digits = digits[1..];
            }

            return digits.Length > 0 ? digits : null;
        }

        public async Task<PatientMedicalRecordResponse> GetPatientRecordAsync(string userId, int patientId)
        {
            var patient = await _medicalRecordRepository.GetPatientAsync(patientId);
            ConditionGuard.Ensure<NotFoundException>(patient != null, ErrorConstants.MedicalRecordMessage.PatientNotFound);
            await EnsureAccessAsync(userId, patientId);

            var profiles = await _medicalRecordRepository.GetActiveMedicalProfilesAsync(patientId);
            var examinations = NewestFirst(await _medicalRecordRepository.GetExaminationsAsync(patientId));

            return new PatientMedicalRecordResponse
            {
                PatientId = patient!.Id,
                PatientCode = patient.PatientCode,
                FullName = patient.FullName,
                DateOfBirth = patient.DateOfBirth,
                Gender = patient.Gender,
                PhoneNumber = patient.PhoneNumber,
                BloodType = patient.BloodType,
                Notes = patient.Notes,
                MedicalProfiles = profiles.Select(x => new MedicalProfileResponse
                {
                    Id = x.Id,
                    RecordType = x.RecordType,
                    Title = x.Title,
                    Description = x.Description,
                    Severity = x.Severity
                }).ToList(),
                Examinations = examinations.Select(x => new ExaminationSummaryResponse
                {
                    Id = x.Id,
                    AppointmentDate = x.Appointment.AppointmentDate,
                    DoctorName = x.Doctor.FullName,
                    ChiefComplaint = x.ChiefComplaint,
                    PrimaryDiagnosis = x.Diagnoses.FirstOrDefault(d => d.IsPrimary)?.DiagnosisName,
                    ExaminationStatus = x.ExaminationStatus,
                    FollowUpDate = x.FollowUpDate,
                    FollowUpNotes = x.FollowUpNotes,
                    NextAppointmentText = x.FollowUpDate.HasValue ? $"Tái khám ngày {x.FollowUpDate.Value:dd/MM/yyyy}{(x.FollowUpAppointmentId != null ? string.Empty : " · chưa xác nhận")}" : null,
                    Addenda = ToAddendumResponses(x.Addenda)
                }).ToList()
            };
        }

        public async Task<ExaminationDetailResponse> GetExaminationDetailAsync(string userId, long examinationId)
        {
            var exam = await _medicalRecordRepository.GetExaminationDetailAsync(examinationId);
            ConditionGuard.Ensure<NotFoundException>(exam != null, ErrorConstants.MedicalRecordMessage.ExaminationNotFound);
            await EnsureAccessAsync(userId, exam!.PatientId);
            var sessions = await _medicalRecordRepository.GetSessionsOfVisitAsync(exam.AppointmentId) ?? new List<OZE.Domain.Entities.TreatmentPlanStage>();

            return new ExaminationDetailResponse
            {
                Id = exam.Id,
                PatientId = exam.PatientId,
                AppointmentDate = exam.Appointment.AppointmentDate,
                DoctorName = exam.Doctor.FullName,
                ChiefComplaint = exam.ChiefComplaint,
                ClinicalNotes = exam.ClinicalNotes,
                ExaminationStatus = exam.ExaminationStatus,
                FollowUpDate = exam.FollowUpDate,
                FollowUpNotes = exam.FollowUpNotes,
                FollowUp = exam.ToFollowUpSummary(),
                Services = exam.Appointment.ServiceItems
                    .OrderBy(i => i.CreatedAt)
                    .ThenBy(i => i.Id)
                    .Select(i => i.Variant == null ? i.Service.ServiceName : $"{i.Service.ServiceName} · {i.Variant.VariantName}")
                    .ToList(),
                Diagnoses = exam.Diagnoses
                    .OrderByDescending(d => d.IsPrimary)
                    .Select(d => new DiagnosisResponse
                    {
                        Id = d.Id,
                        DiagnosisCode = d.DiagnosisCode,
                        DiagnosisName = d.DiagnosisName,
                        Description = d.Description,
                        Teeth = string.IsNullOrWhiteSpace(d.Teeth)
                            ? new List<string>()
                            : d.Teeth.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
                        IsPrimary = d.IsPrimary
                    }).ToList(),
                Prescriptions = exam.Prescriptions.Select(p => new PrescriptionResponse
                {
                    Id = p.Id,
                    Status = p.Status,
                    Notes = p.Notes,
                    Items = p.Items.OrderBy(i => i.SortOrder).Select(i => new PrescriptionItemResponse
                    {
                        Id = i.Id,
                        MedicationName = i.MedicationName,
                        Dosage = i.Dosage,
                        Frequency = i.Frequency,
                        Duration = i.Duration,
                        Quantity = i.Quantity,
                        Instructions = i.Instructions
                    }).ToList()
                }).ToList(),
                TreatmentPlans = exam.TreatmentPlans.Select(t => new TreatmentPlanSummaryResponse
                {
                    Id = t.Id,
                    PlanName = t.PlanName,
                    Status = t.Status,
                    TotalStages = t.TotalStages,
                    EstimatedTotalCost = t.EstimatedTotalCost,
                    CompletedStages = t.Stages.Count(s => s.StageStatus == TreatmentPlanConstants.StageStatus.Completed),
                    CancelledStages = t.Stages.Count(s => s.StageStatus == TreatmentPlanConstants.StageStatus.Cancelled),
                    CreatedAt = t.CreatedAt
                }).ToList(),
                // Only the images the doctor read and kept: one still waiting for review, or rejected for poor quality, is hidden
                Images = exam.ImagingRequests
                    .SelectMany(r => r.Results
                        .Where(img => img.ReviewStatus == MedicalRecordConstants.ReviewedImageStatus)
                        .Select(img => new ImagingResponse
                        {
                            ResultId = img.Id,
                            ImagingType = r.ImagingType,
                            TargetArea = r.TargetArea,
                            FileName = img.FileName,
                            FilePath = img.FilePath,
                            ReviewStatus = img.ReviewStatus,
                            DoctorNotes = img.DoctorNotes,
                            ReviewedByDoctorName = img.ReviewedByDoctor?.FullName,
                            CreatedAt = img.CreatedAt
                        }))
                    .OrderBy(img => img.CreatedAt)
                    .ToList(),
                Sessions = sessions.Select(s => new VisitSessionResponse
                {
                    StageId = s.Id,
                    TreatmentPlanId = s.TreatmentPlanId,
                    PlanName = s.TreatmentPlan?.PlanName,
                    StageNumber = s.StageNumber,
                    StageName = s.StageName,
                    StageStatus = s.StageStatus,
                    Procedures = s.Procedures
                        .OrderBy(p => p.SortOrder)
                        .Select(p => new TreatmentProcedureResponse
                        {
                            Id = p.Id,
                            ProcedureId = p.ProcedureCatalogItemId,
                            ServiceId = p.ServiceId,
                            ServiceVariantId = p.ServiceVariantId,
                            Name = p.Name,
                            Unit = p.Unit,
                            Quantity = p.Quantity,
                            Description = p.Description,
                            UnitPrice = p.UnitPrice,
                            Amount = p.UnitPrice * p.Quantity,
                            IsExtra = p.IsExtra,
                            PriceNote = p.PriceNote
                        }).ToList(),
                    Result = s.Result,
                    Notes = s.Notes
                }).ToList(),
                Addenda = ToAddendumResponses(exam.Addenda)
            };
        }

        private static List<AddendumResponse> ToAddendumResponses(IEnumerable<OZE.Domain.Entities.ClinicalRecordAddendum> addenda) =>
            addenda
                .OrderBy(a => a.CreatedAt)
                .ThenBy(a => a.Id)
                .Select(a => new AddendumResponse
                {
                    Id = a.Id,
                    AddendumType = a.AddendumType,
                    Content = a.Content,
                    OriginalContent = a.OriginalContent,
                    CreatedByDoctorId = a.CreatedByDoctorId,
                    CreatedByDoctorName = a.CreatedByDoctor?.FullName ?? string.Empty,
                    CreatedAt = a.CreatedAt
                }).ToList();

        public async Task<PatientMedicalBookResponse> GetMyMedicalBookAsync(string userId, CancellationToken cancellationToken = default)
        {
            var patient = await _medicalRecordRepository.GetPatientByUserIdAsync(userId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(patient != null, ErrorConstants.AppointmentMessage.PatientProfileNotFound);

            var examinations = NewestFirst(await _medicalRecordRepository.GetFinishedExaminationsForBookAsync(patient!.Id, cancellationToken));
            var plans = await _medicalRecordRepository.GetTreatmentPlansForBookAsync(patient.Id, cancellationToken);
            var profiles = await _medicalRecordRepository.GetActiveMedicalProfilesAsync(patient.Id);

            return new PatientMedicalBookResponse
            {
                PatientCode = patient.PatientCode,
                FullName = patient.FullName,
                DateOfBirth = patient.DateOfBirth,
                Gender = patient.Gender,
                PhoneNumber = patient.PhoneNumber,
                Address = patient.Address,
                Examinations = examinations.Select(x => ToBookExamination(x, plans)).ToList(),
                TreatmentPlans = plans.Select(ToBookPlan).ToList(),
                Films = examinations
                    .SelectMany(x => x.ImagingRequests.SelectMany(r => r.Results
                        .Where(img => img.ReviewStatus == MedicalRecordConstants.ReviewedImageStatus)
                        .Select(img => new PatientBookFilmResponse
                        {
                            ResultId = img.Id,
                            ExaminationId = x.Id,
                            ImagingType = r.ImagingType,
                            TargetArea = r.TargetArea,
                            CreatedAt = img.CreatedAt,
                            DoctorName = img.ReviewedByDoctor?.FullName ?? x.Doctor?.FullName,
                            DoctorNotes = img.DoctorNotes
                        })))
                    .OrderByDescending(f => f.CreatedAt)
                    .ToList(),
                ToothFindings = examinations
                    .SelectMany(x => x.ToothFindings.Where(f => !f.IsReplaced).Select(f => new PatientBookToothFindingResponse
                    {
                        ExaminationId = x.Id,
                        Date = x.Appointment.AppointmentDate,
                        ToothNumber = f.ToothNumber,
                        Condition = f.Condition,
                        Surfaces = f.Surfaces,
                        Notes = f.Notes
                    }))
                    .ToList(),
                History = profiles.Select(x => new PatientBookHistoryResponse
                {
                    RecordType = x.RecordType,
                    Title = x.Title,
                    Description = x.Description,
                    Severity = x.Severity,
                    StartDate = x.StartDate,
                    UpdatedAt = x.UpdatedAt ?? x.CreatedAt
                }).ToList()
            };
        }

        // Visits newest first: by day, then by the time of the visit (its booked slot; a walk-in has none, so the check-in,
        // else when the exam was opened), so of two visits on 29/11 the one at 09:30 comes before the one at 09:00
        private static List<OZE.Domain.Entities.Examination> NewestFirst(IEnumerable<OZE.Domain.Entities.Examination>? examinations) =>
            (examinations ?? Enumerable.Empty<OZE.Domain.Entities.Examination>())
                .OrderByDescending(x => x.Appointment.AppointmentDate)
                .ThenByDescending(VisitTime)
                .ThenByDescending(x => x.CreatedAt)
                .ThenByDescending(x => x.Id)
                .ToList();

        private static TimeOnly VisitTime(OZE.Domain.Entities.Examination exam)
        {
            if (exam.Appointment.TimeSlotStart.HasValue) return exam.Appointment.TimeSlotStart.Value;
            var moment = exam.Appointment.CheckInAt ?? exam.CreatedAt;
            return TimeOnly.FromDateTime(ClinicClock.ToClinicTime(moment));
        }

        private static PatientBookExaminationResponse ToBookExamination(OZE.Domain.Entities.Examination exam, List<OZE.Domain.Entities.TreatmentPlan> plans)
        {
            var date = exam.Appointment.AppointmentDate;
            // The exam queue turn of this visit: its number and when the doctor actually started and finished
            var turn = exam.Appointment.QueueEntries
                .Where(q => q.QueueType == QueueConstants.ExaminationType && q.Status != QueueConstants.Cancelled && q.Status != QueueConstants.NoShow)
                .OrderByDescending(q => q.CreatedAt)
                .FirstOrDefault();
            return new PatientBookExaminationResponse
            {
                Id = exam.Id,
                AppointmentId = exam.AppointmentId,
                QueueNumber = turn?.QueueNumber,
                Date = date,
                TimeSlotStart = exam.Appointment.TimeSlotStart,
                TimeSlotEnd = exam.Appointment.TimeSlotEnd,
                CheckInAt = exam.Appointment.CheckInAt,
                StartedAt = turn?.StartedAt,
                CompletedAt = turn?.CompletedAt,
                ExamMinutes = turn?.CompletedAt == null ? null : (int)Math.Round(turn.ElapsedSeconds / 60.0),
                DoctorName = exam.Doctor?.FullName,
                Services = exam.Appointment.ServiceItems
                    .Select(i => i.Variant == null ? i.Service.ServiceName : $"{i.Service.ServiceName} · {i.Variant.VariantName}")
                    .ToList(),
                ChiefComplaint = exam.ChiefComplaint,
                Diagnoses = exam.Diagnoses
                    .OrderByDescending(d => d.IsPrimary)
                    .ThenBy(d => d.CreatedAt)
                    .Select(d => string.IsNullOrWhiteSpace(d.Teeth) ? d.DiagnosisName : $"{d.DiagnosisName} (răng {d.Teeth})")
                    .ToList(),
                ClinicalNotes = exam.ClinicalNotes,
                Addenda = exam.Addenda
                    .OrderBy(a => a.CreatedAt)
                    .Select(a => new PatientBookAddendumResponse { AddendumType = a.AddendumType, Content = a.Content, CreatedAt = a.CreatedAt })
                    .ToList(),
                Prescriptions = exam.Prescriptions
                    .Where(p => p.Status == MedicalRecordConstants.FinalizedPrescriptionStatus)
                    .OrderBy(p => p.CreatedAt)
                    .Select(p => new PatientBookPrescriptionResponse
                    {
                        Notes = p.Notes,
                        Items = p.Items.OrderBy(i => i.SortOrder).Select(i => new PatientBookPrescriptionItemResponse
                        {
                            MedicationName = i.MedicationName,
                            Dosage = i.Dosage,
                            Frequency = i.Frequency,
                            Duration = i.Duration,
                            Quantity = i.Quantity,
                            Instructions = i.Instructions
                        }).ToList()
                    })
                    .ToList(),
                FollowUpDate = exam.FollowUpDate,
                FollowUpNotes = exam.FollowUpNotes,
                FollowUpBooked = exam.FollowUpAppointmentId != null,
                TreatmentPlanIds = plans
                    .Where(p => p.ExaminationId == exam.Id || p.Stages.Any(s => s.ActualDate == date))
                    .Select(p => p.Id)
                    .ToList()
            };
        }

        private static PatientBookPlanResponse ToBookPlan(OZE.Domain.Entities.TreatmentPlan plan) => new()
        {
            Id = plan.Id,
            ExaminationId = plan.ExaminationId,
            PlanName = plan.PlanName,
            Description = plan.Description,
            Status = plan.Status,
            DoctorName = plan.CreatedByDoctor?.FullName,
            Diagnosis = plan.Examination?.Diagnoses
                .OrderByDescending(d => d.IsPrimary)
                .Select(d => d.DiagnosisName)
                .FirstOrDefault(),
            EstimatedTotalCost = plan.EstimatedTotalCost,
            CreatedAt = plan.CreatedAt,
            ApprovedAt = plan.ApprovedAt,
            Stages = plan.Stages
                .OrderBy(s => s.StageNumber)
                .Select(s => new PatientBookStageResponse
                {
                    Id = s.Id,
                    Number = s.StageNumber,
                    StageName = s.StageName ?? string.Empty,
                    Description = s.Description,
                    Status = s.StageStatus,
                    EstimatedCost = s.EstimatedCost,
                    ScheduledDate = s.ScheduledDate,
                    ActualDate = s.ActualDate,
                    Notes = SessionRecord(s),
                    ServiceId = s.ServiceId,
                    // The doctor given the session, else the one who made the plan
                    DoctorId = s.AssignedDoctorId ?? plan.CreatedByDoctorId
                })
                .ToList()
        };

        // 1500000 -> "1.500.000"
        private static string Money(decimal amount) => amount.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(",", ".");

        // What the book shows of a session done: one line per procedure (an extra with its price), the result, then the doctor's note
        private static string? SessionRecord(OZE.Domain.Entities.TreatmentPlanStage stage)
        {
            var lines = stage.Procedures
                .OrderBy(p => p.SortOrder)
                .Select(p => $"• {p.Name}{(string.IsNullOrWhiteSpace(p.Description) ? "" : $" ({p.Description})")}"
                    + (p.Quantity > 1 ? $" x{p.Quantity}" : "")
                    + (p.IsExtra ? $" — phát sinh {Money(p.UnitPrice * p.Quantity)} đ" : ""))
                .ToList();
            if (!string.IsNullOrWhiteSpace(stage.Result)) lines.Add($"Kết quả: {stage.Result}");
            if (!string.IsNullOrWhiteSpace(stage.Notes)) lines.Add(stage.Notes);
            return lines.Count > 0 ? string.Join("\n", lines) : null;
        }

        // AC5
        private async Task EnsureAccessAsync(string userId, int patientId)
        {
            var doctor = await _staffRepository.GetByUserIdAsync(userId);
            ConditionGuard.Ensure<NotFoundException>(doctor != null, ErrorConstants.MedicalRecordMessage.DoctorNotFound);

            var hasAccess = await _medicalRecordRepository.HasDoctorAccessAsync(doctor!.Id, patientId);
            ConditionGuard.Ensure<ForbiddenException>(hasAccess, ErrorConstants.MedicalRecordMessage.AccessDenied);
        }
    }
}
