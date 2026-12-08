namespace OZE.Domain.Entities
{
    public class Service
    {
        public int Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string ServiceName { get; set; } = string.Empty;
        public string? Description { get; set; }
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
        // Used only while the service has no variants; a service with variants sets it per variant
        public string DepositPolicy { get; set; } = "NONE";
        // Percent of the price taken as deposit (1-100); null when the policy is NONE
        public decimal? DepositPercent { get; set; }
        public string? DepositPurpose { get; set; }
        public bool IsActive { get; set; } = true;
        // Kept only for past visits and invoices: off the admin list and never bookable
        public bool IsArchived { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }

        public virtual ICollection<ServiceVariant> Variants { get; set; } = new List<ServiceVariant>();
    }
}
