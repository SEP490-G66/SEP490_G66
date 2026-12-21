namespace OZE.Common.Models
{
    public class BookableServiceResponse
    {
        public int ServiceId { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string ServiceName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? ImageUrl { get; set; }
        public decimal ReferencePrice { get; set; }
        public int? EstimatedMinutes { get; set; }
        // X-ray services are ordered by the doctor during the visit, so the booking forms leave them out
        public string? RequiredRoomType { get; set; }
        // The general exam is added to every booking, so the screen shows it ticked and locked
        public bool IsMandatory { get; set; }
        // The sessions filled in when the doctor plans this service; empty = no template
        public List<ServiceSessionTemplateItemDto> SessionTemplate { get; set; } = new();
        public List<BookableVariantResponse> Variants { get; set; } = new();
    }
}
