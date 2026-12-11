namespace OZE.Domain.Entities
{
    public class ImagingRequest
    {
        public long Id { get; set; }
        public long ExaminationId { get; set; }
        public int RequestedByDoctorId { get; set; }
        // Name of the ordered imaging service at the time of the order
        public string ImagingType { get; set; } = string.Empty;
        // The ordered imaging service; null on orders made before imaging services were kept in the database
        public int? ServiceId { get; set; }
        public string? TargetArea { get; set; }
        public string RequestStatus { get; set; } = "Pending";
        public string? ClinicalIndication { get; set; }
        public string? CancelReason { get; set; }
        public string? Notes { get; set; }
        // Number of pictures the doctor asks for; the technician cannot send fewer
        public int RequiredImageCount { get; set; } = 1;
        // Set on a retake the doctor asked for after reviewing that request: free, and first in the imaging queue
        public long? RetakeOfRequestId { get; set; }
        // Technician who took the patient in for this request (null while it waits in the queue)
        public int? ReceivedByTechnicianId { get; set; }
        public DateTimeOffset? ReceivedAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }

        public virtual Examination Examination { get; set; } = null!;
        public virtual StaffProfile RequestedByDoctor { get; set; } = null!;
        public virtual Service? Service { get; set; }
        public virtual StaffProfile? ReceivedByTechnician { get; set; }
        public virtual ICollection<ImagingResult> Results { get; set; } = new List<ImagingResult>();
    }
}
