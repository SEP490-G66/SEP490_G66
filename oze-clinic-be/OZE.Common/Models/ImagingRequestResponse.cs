namespace OZE.Common.Models
{
    public class ImagingRequestResponse
    {
        public long Id { get; set; }
        public long ExaminationId { get; set; }
        public int PatientId { get; set; }
        public int? ServiceId { get; set; }
        // Name of the imaging service ordered
        public string ImagingType { get; set; } = string.Empty;
        // Charged on the visit invoice; 0 for a free retake
        public decimal Price { get; set; }
        public bool IsRetake { get; set; }
        public string TargetArea { get; set; } = string.Empty;
        public string ClinicalIndication { get; set; } = string.Empty;
        public string RequestStatus { get; set; } = string.Empty;
        public string? CancelReason { get; set; }
        public int RequiredImageCount { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }
}
