namespace OZE.Common.Models
{
    // Contact details of the clinic that every visitor sees (api/clinic/contact)
    public class ClinicContactResponse
    {
        // As the clinic manager typed it, e.g. "0866 866 010"; null when it is not set
        public string? Hotline { get; set; }
    }
}
