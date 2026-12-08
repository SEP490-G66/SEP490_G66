namespace OZE.Application.Interfaces
{
    // The tags OZE compares with the imaging request, read from one DICOM file
    public class DicomFileInfo
    {
        public string? AccessionNumber { get; set; }
        public string? PatientId { get; set; }
        public string? PatientName { get; set; }
        public DateOnly? BirthDate { get; set; }
        // Raw value when it is not a date (shown as it is)
        public string? BirthDateText { get; set; }
        // M, F or O
        public string? Sex { get; set; }
        // Imaging service the picture was taken for (Study Description)
        public string? StudyDescription { get; set; }
        // Area or teeth (Series Description, else Body Part Examined)
        public string? Area { get; set; }
        public string? SopInstanceUid { get; set; }
        public string? Modality { get; set; }
    }

    public interface IDicomReader
    {
        // Null when the bytes are not a DICOM file
        DicomFileInfo? Read(byte[] data);
        // The first picture of the file as a PNG whose longest side is at most maxSize; null when it cannot be drawn
        byte[]? RenderPng(byte[] data, int? maxSize = null);
    }
}
