namespace OZE.Domain.Entities
{
    // A procedure name the doctor picks when recording a treatment session ("Trám composite", unit "Răng"); an item of
    // the JSON list in SystemConfigurations.
    // Managed by the clinic manager; turned off, never deleted, because past sessions keep it.
    public class ProcedureCatalogItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        // Răng, Hàm, Lần, ... (TreatmentPlanConstants.ProcedureUnits)
        public string Unit { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
    }
}
