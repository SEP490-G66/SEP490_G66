namespace OZE.Common.Models
{
    public class TreatmentProcedureResponse
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;
        public int Quantity { get; set; }
    }
}
