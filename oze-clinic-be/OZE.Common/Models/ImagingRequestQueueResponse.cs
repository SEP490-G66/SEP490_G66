namespace OZE.Common.Models
{
    public class ImagingRequestQueueResponse
    {
        public long Id { get; set; }
        // Visit of the order: call and absent act on every open order of it at once
        public long AppointmentId { get; set; }
        public int PatientId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        // What the technician types into the capture software
        public string PatientCode { get; set; } = string.Empty;
        public DateOnly? DateOfBirth { get; set; }
        public string? Gender { get; set; }
        public string? ServiceCode { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string ImagingType { get; set; } = string.Empty;
        // Device modality the order needs; null when no X-ray device takes it (uploaded by hand)
        public string? Modality { get; set; }
        public string TargetArea { get; set; } = string.Empty;
        public string ClinicalIndication { get; set; } = string.Empty;
        public string RequestStatus { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }
        public int RequiredImageCount { get; set; }
        // A retake the doctor asked for: taken before the other orders
        public bool IsRetake { get; set; }
        // Why the doctor asked for the retake (null for a first order)
        public string? RetakeReason { get; set; }
        // Where the patient is in the imaging queue: WAITING, CALLED (told to come in) or IN_PROGRESS (received); the same for
        // every order of the visit. Null when the patient has no open imaging queue entry
        public string? QueueStatus { get; set; }
        // Times the patient was called and not there: such a patient goes after the others
        public int SkipCount { get; set; }
        public DateTimeOffset? CalledAt { get; set; }
        // Null while the request waits to be received
        public string? ReceivedByName { get; set; }
        public DateTimeOffset? ReceivedAt { get; set; }
        // Pictures already accepted into the store (Kho ảnh), not sent to the doctor yet
        public List<ImagingStoredImageResponse> Images { get; set; } = new();
    }

    public class ImagingStoredImageResponse
    {
        public long ResultId { get; set; }
        public string FileName { get; set; } = string.Empty;
        public string FileUrl { get; set; } = string.Empty;
        public string? Source { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }
}
