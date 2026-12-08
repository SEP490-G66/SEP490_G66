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
        public string DepositPolicy { get; set; } = "NONE";
        public decimal? DepositPercent { get; set; }
        public string? DepositPurpose { get; set; }
        public bool IsActive { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
        // Filled only when the list is asked with IncludeVariants; null otherwise
        public List<ServiceVariantDto>? Variants { get; set; }
    }
}
