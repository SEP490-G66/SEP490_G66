namespace OZE.Domain.Entities
{
    // One ICD-10 code the doctor can choose as a final diagnosis; an item of the JSON list in SystemConfigurations. Managed by the clinic manager; a code is turned off,
    // never deleted, because past diagnoses keep it.
    public class Icd10Code
    {
        public int Id { get; set; }
        // "K02.1"
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        // Name of the 3-character group ("Sâu răng" for K02), to search by group too
        public string? GroupName { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
