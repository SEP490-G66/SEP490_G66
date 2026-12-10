namespace OZE.Common.Models
{
    // A procedure done in a treatment session: what was done and how much, no price
    public class TreatmentProcedureRequest
    {
        public string? Name { get; set; }
        public string? Unit { get; set; }
        public int Quantity { get; set; }
    }
}
