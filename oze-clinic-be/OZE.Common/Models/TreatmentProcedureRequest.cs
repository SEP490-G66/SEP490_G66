namespace OZE.Common.Models
{
    // A procedure done in a treatment session: what was done and how much, no price
    public class TreatmentProcedureRequest
    {
        // The procedure picked from the clinic's list (ProcedureCatalog); its name and unit are used. Left out only for a
        // procedure typed before the list existed and kept unchanged on the session.
        public int? ProcedureId { get; set; }
        public string? Name { get; set; }
        public string? Unit { get; set; }
        public int Quantity { get; set; }
    }
}
