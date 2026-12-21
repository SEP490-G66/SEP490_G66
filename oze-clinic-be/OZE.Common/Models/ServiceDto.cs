namespace OZE.Common.Models
{
    public class ServiceDto
    {
        public int Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string ServiceName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public decimal ReferencePrice { get; set; }
        public int? EstimatedMinutes { get; set; }
        public int? RecallIntervalMonths { get; set; }
        public string? RequiredRoomType { get; set; }
        // Imaging service the doctor orders (X-ray room only): device modality and how the area is given
        public string? ImagingModality { get; set; }
        public string? ImagingAreaMode { get; set; }
        public string? ImagingDefaultArea { get; set; }
        public string? ImagingAreaOptions { get; set; }
        public bool IsActive { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
        // How the service is shown on the public website
        public ServiceWebsiteDto Website { get; set; } = new();
        // The sessions filled in when the doctor plans this service; empty = no template
        public List<ServiceSessionTemplateItemDto> SessionTemplate { get; set; } = new();
        // "Dịch vụ có nhiều loại": planned by variant, each variant with its own template
        public bool HasVariants { get; set; }
        // Filled only when the list is asked with IncludeVariants; null otherwise
        public List<ServiceVariantDto>? Variants { get; set; }
    }
}
