namespace OZE.Common.Models
{
    // A procedure done in a treatment session: what was done and its price
    public class TreatmentProcedureRequest
    {
        // The procedure picked from the clinic's list (ProcedureCatalog). Left out for a typed name: when that name is an
        // active entry of the list it is that entry; otherwise it is saved as typed.
        public int? ProcedureId { get; set; }
        // The service picked and its type (required when the service has active types); the price comes from the type, or
        // from the service when it has none. Left out for a procedure typed freely ("Khác").
        public int? ServiceId { get; set; }
        public int? ServiceVariantId { get; set; }
        public string? Name { get; set; }
        public string? Unit { get; set; }
        public int Quantity { get; set; }
        public string? Description { get; set; }
        // Phát sinh (charged on top of the session's share); false = a procedure of the plan, recorded without a price
        public bool IsExtra { get; set; }
        // Of an extra: left out for an entry of the list = the list's price; required for a procedure the list lacks (0 = free)
        public decimal? UnitPrice { get; set; }
        // Why an extra's price differs from the list's price; required then
        public string? PriceNote { get; set; }
    }
}
