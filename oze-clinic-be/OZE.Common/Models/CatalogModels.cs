namespace OZE.Common.Models
{
    // Search of a catalog: by code, name or group; the clinic manager also sees entries turned off
    public class CatalogQueryRequest
    {
        public string? Search { get; set; }
        public bool IncludeInactive { get; set; }
    }

    public class Icd10CodeResponse
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? GroupName { get; set; }
        public bool IsActive { get; set; }
    }

    // Used to add a code and to change one
    public class SaveIcd10CodeRequest
    {
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? GroupName { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class ProcedureCatalogItemResponse
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public string Unit { get; set; } = string.Empty;
        public bool IsActive { get; set; }
    }

    // Used to add a procedure name and to change one
    public class SaveProcedureCatalogItemRequest
    {
        public string? Name { get; set; }
        // VND, a whole number from 0; required
        public decimal? Price { get; set; }
        // Optional; one of TreatmentPlanConstants.ProcedureUnits when given
        public string? Unit { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
