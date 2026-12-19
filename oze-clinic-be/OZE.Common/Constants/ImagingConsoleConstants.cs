namespace OZE.Common.Constants
{
    // The capture software of the X-ray machines, simulated inside OZE on "Chụp chiếu": one sample picture per imaging
    // service (Assets/ImagingSamples/{service code}.png), exported as a DICOM file like a real machine would
    public static class ImagingConsoleConstants
    {
        public const string SamplesFolder = "Assets/ImagingSamples";
        public const string Manufacturer = "OZE X-Ray Simulator";
        public const string DicomMimeType = "application/dicom";
        public const string PngMimeType = "image/png";

        // What the technician types on the machine: the OZE patient code (BN + 6 digits), the request (IR-{id}) and the
        // name as letters only; lengths within the DICOM tags they go to (SH 16, PN/LO 64)
        public const string PatientIdPattern = @"^BN\d{6,}$";
        public const string AccessionPattern = @"^IR-\d+$";
        public const string PatientNamePattern = @"^[\p{L}\p{M}\s.'-]+$";
        public const int PatientIdMaxLength = 16;
        public const int AccessionMaxLength = 16;
        public const int PatientNameMaxLength = 64;
        public const int AreaMaxLength = 64;

        // Id, name, device modalities it can take
        public static readonly (string Id, string Name, string[] Modalities)[] Devices =
        {
            ("XR-2D-01", "Máy 2D", new[] { "PANORAMIC", "CEPHALOMETRIC", "PERIAPICAL", "BITEWING" }),
            ("XR-3D-01", "Máy 3D", new[] { "CBCT" })
        };
    }
}
