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
        // The service and its type (variant) picked ("Nhổ răng khôn" / "Mọc ngầm"): the price comes from them. Null on
        // procedures recorded before, and on one typed freely ("Khác")
        public int? ServiceId { get; set; }
        public int? ServiceVariantId { get; set; }
        public string Name { get; set; } = string.Empty;
        // Răng, Hàm, Lần, ... (TreatmentPlanConstants.ProcedureUnits)
        public string Unit { get; set; } = string.Empty;
        public int Quantity { get; set; }
        // What exactly was done ("Hàn r37"), optional
        public string? Description { get; set; }
        // Price of one: the list's price, or the one the doctor typed (0 for a procedure of the plan)
        public decimal UnitPrice { get; set; }
        // Phát sinh: done beyond the plan, charged on top of the session's share. A procedure of the plan (false) is only
        // recorded; the session's share already covers it.
        public bool IsExtra { get; set; }
        // Why the price differs from the list's price (required then)
        public string? PriceNote { get; set; }
        public virtual TreatmentPlanStage TreatmentPlanStage { get; set; } = null!;
    }
}
