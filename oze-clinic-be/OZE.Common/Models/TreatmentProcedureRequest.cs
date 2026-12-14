namespace OZE.Common.Models
{
    // A procedure done in a treatment session: what was done and its price
    public class TreatmentProcedureRequest
    {
        // The procedure picked from the clinic's list (ProcedureCatalog). Left out for a typed name: when that name is an
        // active entry of the list it is that entry; otherwise it is saved as typed.
        public int? ProcedureId { get; set; }
        public string? Name { get; set; }
        public string? Unit { get; set; }
        public int Quantity { get; set; }
        public string? Description { get; set; }
        // Ignored for an active entry of the list (its price is used); required for a procedure the list lacks (0 = free)
        public decimal? UnitPrice { get; set; }
    }
}
