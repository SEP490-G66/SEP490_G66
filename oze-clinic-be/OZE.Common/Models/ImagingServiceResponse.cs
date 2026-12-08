namespace OZE.Common.Models
{
    // An imaging service the doctor can order (GET api/imaging-requests/services)
    public class ImagingServiceResponse
    {
        public int ServiceId { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string ServiceName { get; set; } = string.Empty;
        public decimal ReferencePrice { get; set; }
        public string Modality { get; set; } = string.Empty;
        // TEETH / SIDES / FIXED (ImagingServiceConstants)
        public string AreaMode { get; set; } = string.Empty;
        public string? DefaultArea { get; set; }
        // SIDES: the choices; TEETH: the jaws shown (UPPER / LOWER), empty = both
        public List<string> AreaOptions { get; set; } = new();
    }
}
