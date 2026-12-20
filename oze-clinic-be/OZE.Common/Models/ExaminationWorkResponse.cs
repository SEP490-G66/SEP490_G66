using System;
using System.Collections.Generic;

namespace OZE.Common.Models
{
    // Everything the doctor edits during one examination
    public class ExaminationWorkResponse
    {
        public long ExaminationId { get; set; }
        public long AppointmentId { get; set; }
        public int PatientId { get; set; }
        public string ExaminationStatus { get; set; } = string.Empty;
        // The visit is for a session of a treatment plan: symptoms were taken when the plan was made, so none are required
        public bool IsPlanSessionVisit { get; set; }
        public string? ChiefComplaint { get; set; }
        public string? ClinicalNotes { get; set; }
        public List<string> Symptoms { get; set; } = new();
        public List<ToothFindingResponse> ToothFindings { get; set; } = new();
        public DateOnly? FollowUpDate { get; set; }
        public string? FollowUpNotes { get; set; }
        public long? FollowUpAppointmentId { get; set; }
        public FollowUpSummaryResponse? FollowUp { get; set; }
        public List<ExaminationServiceResponse> Services { get; set; } = new();
        public List<DiagnosisResponse> Diagnoses { get; set; } = new();
        public PrescriptionResponse Prescription { get; set; } = new();
    }
}
