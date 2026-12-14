namespace OZE.Common.Models
{
    public class ReceiveImagingRequests
    {
        // Every waiting request of one patient, received with one identity check
        public List<long> RequestIds { get; set; } = new();
    }

    // What one uploaded DICOM file holds and how it matches the request named by its Accession Number
    public class DicomInspectResponse
    {
        public string FileName { get; set; } = string.Empty;
        // Null when the file can go to the store; otherwise one of ImagingDicomConstants.Error*
        public string? Error { get; set; }
        public string? Accession { get; set; }
        // Patient ID written in the file (its own tag), so the screen can say whose picture it is
        public string? PatientId { get; set; }
        public long? RequestId { get; set; }
        public string? SopInstanceUid { get; set; }
        // One row per field: what the file says, what OZE has, ok / warn / bad
        public List<DicomFieldCheck> Checks { get; set; } = new();
        // PNG of the picture, as a data URL, to look at before accepting
        public string? PreviewDataUrl { get; set; }
    }

    // Pictures uploaded by hand (form fields next to "files"): why, from where, and each detail the technician read
    // on the source record; OZE compares those details with the request before keeping the pictures
    public class ManualImagingUpload
    {
        public string? Source { get; set; }
        public string? Evidence { get; set; }
        public string? PatientCode { get; set; }
        public string? PatientName { get; set; }
        // dd/mm/yyyy, yyyy-mm-dd or ddmmyyyy
        public string? BirthDate { get; set; }
        public string? Service { get; set; }
        public string? Area { get; set; }
    }

    public class DicomFieldCheck
    {
        public string Field { get; set; } = string.Empty;
        public string? FileValue { get; set; }
        public string? OzeValue { get; set; }
        public string Status { get; set; } = string.Empty;
    }
}
