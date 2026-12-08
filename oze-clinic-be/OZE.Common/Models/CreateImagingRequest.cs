namespace OZE.Common.Models
{
    public class CreateImagingRequest
    {
        // Service code of the ordered imaging service (GET api/imaging-requests/services)
        public string? ImagingType { get; set; }
        public string? TargetArea { get; set; }
        public string? ClinicalIndication { get; set; }
        // Number of pictures to take (1–10); 1 when not given
        public int? ImageCount { get; set; }
    }
}
