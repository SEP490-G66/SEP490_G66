namespace OZE.Domain.Entities
{
    // A procedure the doctor records in a treatment session ("Lấy cao răng", 300.000 ₫); an item of the JSON list in
    // SystemConfigurations. A procedure whose name is in the list (active) is charged at the list's price.
    // Managed by the clinic manager; turned off, never deleted, because past sessions keep it.
    public class ProcedureCatalogItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        // Price in VND, a whole number (0 = free)
        public decimal Price { get; set; }
        // Răng, Hàm, Lần, ... (TreatmentPlanConstants.ProcedureUnits); optional, only older entries have one
        public string Unit { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
    }
}
