namespace OZE.Common.Models
{
    // A procedure done in a treatment session; its amount is worked out by the server (Quantity × UnitPrice)
    public class TreatmentProcedureRequest
    {
        public string? Name { get; set; }
        public string? Unit { get; set; }
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
    }
}
