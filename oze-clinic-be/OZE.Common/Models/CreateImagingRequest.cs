namespace OZE.Common.Models
{
    public class CreateImagingRequest
    {
<<<<<<< HEAD
        // The imaging service ordered (from GET imaging-requests/services)
        public int? ServiceId { get; set; }
        public string? TargetArea { get; set; }
        public string? ClinicalIndication { get; set; }
        // Tell the desk the patient comes to pay. Several orders sent one after another set it on the last one only, so
        // the receptionist gets one notice with the whole amount.
        public bool NotifyDesk { get; set; } = true;
    }

    // One line of the imaging price list
    public class ImagingServiceResponse
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public decimal Price { get; set; }
=======
        // Service code of the ordered imaging service (GET api/imaging-requests/services)
        public string? ImagingType { get; set; }
        public string? TargetArea { get; set; }
        public string? ClinicalIndication { get; set; }
        // Number of pictures to take (1–10); 1 when not given
        public int? ImageCount { get; set; }
>>>>>>> main
    }
}
