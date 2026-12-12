using System;
using System.Collections.Generic;

namespace OZE.Common.Models
{
    public class ExaminationDetailResponse
    {
        public long Id { get; set; }
        public int PatientId { get; set; }
        public DateOnly AppointmentDate { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string? ChiefComplaint { get; set; }
        public string? ClinicalNotes { get; set; }
        public string ExaminationStatus { get; set; } = string.Empty;
        public DateOnly? FollowUpDate { get; set; }
        public string? FollowUpNotes { get; set; }
        public FollowUpSummaryResponse? FollowUp { get; set; }
        // The services of the visit ("Khám tổng quát", "Trám răng · Composite")
        public List<string> Services { get; set; } = new();
        public List<DiagnosisResponse> Diagnoses { get; set; } = new();
        public List<PrescriptionResponse> Prescriptions { get; set; } = new();
        public List<TreatmentPlanSummaryResponse> TreatmentPlans { get; set; } = new();
        public List<ImagingResponse> Images { get; set; } = new();
        // The plan sessions done in this visit, with the procedures the doctor recorded
        public List<VisitSessionResponse> Sessions { get; set; } = new();
        // Notes added to the visit after it was locked, oldest first
        public List<AddendumResponse> Addenda { get; set; } = new();
    }

    // One treatment session done in a visit ("Điều trị" step): the plan it belongs to, what was done and its result
    public class VisitSessionResponse
    {
        public long StageId { get; set; }
        public long TreatmentPlanId { get; set; }
        public string? PlanName { get; set; }
        public int StageNumber { get; set; }
        public string? StageName { get; set; }
        public string StageStatus { get; set; } = string.Empty;
        public List<TreatmentProcedureResponse> Procedures { get; set; } = new();
        public string? Result { get; set; }
        public string? Notes { get; set; }
    }
}
