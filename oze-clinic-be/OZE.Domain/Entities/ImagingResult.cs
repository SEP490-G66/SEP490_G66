namespace OZE.Domain.Entities
{
    public class ImagingResult
    {
        public long Id { get; set; }
        public long ImagingRequestId { get; set; }
        public int UploadedByTechnicianId { get; set; }
        public string FilePath { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public long? FileSize { get; set; }
        public string? MimeType { get; set; }
        // Dicom: read from a DICOM file the technician uploaded; Manual: picture uploaded by hand; Device: taken from OZE on the simulator
        public string? Source { get; set; }
        // Original DICOM file kept next to the rendered picture (FilePath)
        public string? DicomFilePath { get; set; }
        public string? SopInstanceUid { get; set; }
        // SHA-256 of the uploaded file, to refuse the same file twice
        public string? ContentHash { get; set; }
        // Manual upload: where the picture came from and what the technician checked it against
        public string? ManualSource { get; set; }
        public string? ManualEvidence { get; set; }
        public string? TechnicianNotes { get; set; }
        public int? ReviewedByDoctorId { get; set; }
        public string ReviewStatus { get; set; } = "Pending";
        public string? DoctorNotes { get; set; }
        public DateTimeOffset? ReviewedAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; }

        public virtual ImagingRequest ImagingRequest { get; set; } = null!;
        public virtual StaffProfile UploadedByTechnician { get; set; } = null!;
        public virtual StaffProfile? ReviewedByDoctor { get; set; }
    }
}
