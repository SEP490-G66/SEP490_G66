namespace OZE.Common.Constants
{
    // DICOM files the technician uploads: each one goes to the request named by its Accession Number (IR-{id})
    public static class ImagingDicomConstants
    {
        // Why a file cannot go to the store
        public const string ErrorNotDicom = "NOT_DICOM";
        public const string ErrorNoAccession = "NO_ACCESSION";
        public const string ErrorRequestNotFound = "REQUEST_NOT_FOUND";
        public const string ErrorOtherPatient = "OTHER_PATIENT";
        public const string ErrorNotReceived = "NOT_RECEIVED";
        public const string ErrorClosed = "CLOSED";
        public const string ErrorDuplicate = "DUPLICATE";
        public const string ErrorFull = "FULL";
        public const string ErrorMismatch = "MISMATCH";

        // Field checks
        public const string StatusOk = "ok";
        public const string StatusWarn = "warn";
        public const string StatusBad = "bad";

        public const string FieldAccession = "accession";
        public const string FieldPatientCode = "patientCode";
        public const string FieldPatientName = "patientName";
        public const string FieldBirthDate = "birthDate";
        public const string FieldSex = "sex";
        public const string FieldService = "service";
        public const string FieldArea = "area";

        // ImagingResults.Source
        public const string SourceDicom = "Dicom";
        public const string SourceManual = "Manual";
        public const string SourceDevice = "Device";

        public const string DicomExtension = ".dcm";
        public const string PngMimeType = "image/png";
        // Longest side of the picture shown before accepting
        public const int PreviewMaxSize = 1200;
        public const int InspectMaxFiles = 20;

        // Manual upload (when there is no DICOM file OZE can read)
        public const string ErrorReadableDicom = "READABLE_DICOM";
        public static readonly string[] ManualExtensions = { ".jpg", ".jpeg", ".png", ".dcm" };
        public const int ManualSourceMaxLength = 200;
        public const int ManualEvidenceMaxLength = 1000;
    }
}
