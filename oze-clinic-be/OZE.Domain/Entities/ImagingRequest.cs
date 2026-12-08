namespace OZE.Domain.Entities
{
    public class ImagingRequest
    {
        public long Id { get; set; }
        public long ExaminationId { get; set; }
        public int RequestedByDoctorId { get; set; }
        // The imaging service ordered (price list of X-ray / CT); null on requests made before the price list
        public int? ServiceId { get; set; }
        // Name of the service when it was ordered (shown everywhere the request is listed)
        public string ImagingType { get; set; } = string.Empty;
        // Price charged on the visit invoice when ordered; 0 for a retake, which is free
        public decimal Price { get; set; }
        // A retake asked by the doctor after reviewing the film: no charge, it goes straight to the imaging queue
        public bool IsRetake { get; set; }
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
