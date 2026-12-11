namespace OZE.Domain.Entities
{
    // One procedure the doctor did in a treatment session ("Trám composite", 2 Răng). Typed by the doctor, not picked from
    // the service catalog. It records what was done, not money: the session costs what its service costs.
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
        public virtual TreatmentPlanStage TreatmentPlanStage { get; set; } = null!;
    }
}
