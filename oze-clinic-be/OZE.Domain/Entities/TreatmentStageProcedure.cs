namespace OZE.Domain.Entities
{
    // One procedure the doctor did in a treatment session ("Hàn răng", "Hàn r37", 1 x 320.000). A session done costs the
    // sum of its procedures (unit price x quantity); the plan's cost is only an estimate.
    public class TreatmentStageProcedure
    {
        public long Id { get; set; }
        public long TreatmentPlanStageId { get; set; }
        // Order in the session's table
        public int SortOrder { get; set; }
        // The catalog entry picked (null on procedures typed before the catalog existed); Name and Unit are copied from it
        public int? ProcedureCatalogItemId { get; set; }
        public string Name { get; set; } = string.Empty;
        // Răng, Hàm, Lần, ... (TreatmentPlanConstants.ProcedureUnits)
        public string Unit { get; set; } = string.Empty;
        public int Quantity { get; set; }
        // What exactly was done ("Hàn r37"), optional
        public string? Description { get; set; }
        // Price of one, entered by the doctor
        public decimal UnitPrice { get; set; }
        public virtual TreatmentPlanStage TreatmentPlanStage { get; set; } = null!;
    }
}
