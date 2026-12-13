using System;
using System.Collections.Generic;

namespace OZE.Common.Models
{
    public class ExaminationSummaryResponse
    {
        public long Id { get; set; }
        public DateOnly AppointmentDate { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string? ChiefComplaint { get; set; }
        public string? PrimaryDiagnosis { get; set; }
        public string ExaminationStatus { get; set; } = string.Empty;
        public DateOnly? FollowUpDate { get; set; }
        public string? FollowUpNotes { get; set; }
        public string? NextAppointmentText { get; set; }
        // Notes added to the visit after it was locked, oldest first
        public List<AddendumResponse> Addenda { get; set; } = new();
    }
}
