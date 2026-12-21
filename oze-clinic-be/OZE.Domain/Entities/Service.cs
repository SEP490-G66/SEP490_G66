namespace OZE.Domain.Entities
{
    public class Service
    {
        public int Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string ServiceName { get; set; } = string.Empty;
        public string? Description { get; set; }
        // Public website (set by the clinic manager): shown or not, page address, menu order, picture (path under the
        // website's /images), longer text, and the benefit cards and process steps as JSON lists
        public bool ShowOnWebsite { get; set; }
        public string? Slug { get; set; }
        public int? WebsiteOrder { get; set; }
        public string? ImageUrl { get; set; }
        public string? WebsiteDetails { get; set; }
        public string? WebsiteBenefits { get; set; }
        public string? WebsiteSteps { get; set; }
        public decimal ReferencePrice { get; set; }
        public int? EstimatedMinutes { get; set; }
        public string? RequiredRoomType { get; set; }
        // X-ray device modality (PANORAMIC, PERIAPICAL, CEPHALOMETRIC, CBCT) of an imaging service the doctor can order; null for other services
        public string? ImagingModality { get; set; }
        // How the doctor gives the area of an imaging service: TEETH, SIDES or FIXED (ImagingServiceConstants)
        public string? ImagingAreaMode { get; set; }
        // Area always written on the order ("Hai hàm"); the whole area of a FIXED service
        public string? ImagingDefaultArea { get; set; }
        // SIDES: the choices; TEETH: the jaws shown (UPPER / LOWER); separated by ';'
        public string? ImagingAreaOptions { get; set; }
        // Months until the patient should come back for this service (e.g. scaling every 6 months); null = no recall
        public int? RecallIntervalMonths { get; set; }
        // Treatment template (JSON list of { content, percent }): the sessions filled in when the doctor plans this service
        public string? SessionTemplate { get; set; }
        // "Dịch vụ có nhiều loại": the service is booked and planned by variant, and each variant has its own treatment
        // template; off = no variant, and the template is set on the service itself
        public bool HasVariants { get; set; }
        public bool IsActive { get; set; } = true;
        // Kept only for past visits and invoices: off the admin list and never bookable
        public bool IsArchived { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }

        public virtual ICollection<ServiceVariant> Variants { get; set; } = new List<ServiceVariant>();
    }
}
