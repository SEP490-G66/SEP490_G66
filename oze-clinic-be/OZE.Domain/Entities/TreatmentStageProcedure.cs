namespace OZE.Domain.Entities
{
    // One procedure the doctor did in a treatment session ("Trám composite", 2 Răng × 400.000 ₫). Typed by the doctor, not
    // picked from the service catalog. The session's ActualCost is the sum of their amounts.
    public class TreatmentStageProcedure
    {
        public long Id { get; set; }
        public long TreatmentPlanStageId { get; set; }
        // Order in the session's table
        public int SortOrder { get; set; }
        public string Name { get; set; } = string.Empty;
        // Răng, Hàm, Lần, ... (TreatmentPlanConstants.ProcedureUnits)
        public string Unit { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        // Quantity × UnitPrice, kept as it was billed
        public decimal Amount { get; set; }
        public virtual TreatmentPlanStage TreatmentPlanStage { get; set; } = null!;
    }
}
