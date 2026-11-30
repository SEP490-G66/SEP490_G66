using System.ComponentModel.DataAnnotations;

namespace OZE.Common.Models
{
    // BR-SCH-10: the doctor of a visit in progress asks to hold the doctor longer
    public class ExtendAppointmentRequest
    {
        // How much longer the doctor still needs from now (minutes)
        [Required]
        [Range(1, 240)]
        public int? ExtraMinutes { get; set; }

        [Required]
        [MaxLength(500)]
        public string? Reason { get; set; }
    }

    // What an extension would hold and why it can or cannot be saved; reading it holds nothing
    public class ExtendAppointmentCheckResponse
    {
        public TimeOnly CurrentEnd { get; set; }
        // When the doctor expects to finish: now (or the booked start, if later) plus the minutes asked for
        public TimeOnly PlannedFinish { get; set; }
        // False when the visit still ends in time: no extension is needed
        public bool Needed { get; set; }
        // The new end, rounded up to whole slots from the booked start
        public TimeOnly? NewEnd { get; set; }
        public bool WithinShift { get; set; }
        public TimeOnly? ShiftEnd { get; set; }
        // The first booking of the same doctor in the added time, if any
        public string? ConflictPatientName { get; set; }
        public TimeOnly? ConflictStart { get; set; }
        public bool PatientOverlap { get; set; }
        public bool CanExtend { get; set; }
    }
}
