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
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }

        public virtual Examination Examination { get; set; } = null!;
        public virtual StaffProfile RequestedByDoctor { get; set; } = null!;
        public virtual Service? Service { get; set; }
        public virtual ICollection<ImagingResult> Results { get; set; } = new List<ImagingResult>();
    }
}
