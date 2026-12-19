namespace OZE.Common.Models
{
    public class TreatmentProcedureResponse
    {
        public long Id { get; set; }
        // Catalog entry it was picked from (null on procedures typed before the catalog)
        public int? ProcedureId { get; set; }
        public int? ServiceId { get; set; }
        public int? ServiceVariantId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public string? Description { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal Amount { get; set; }
        public bool IsExtra { get; set; }
        public string? PriceNote { get; set; }
    }
}
