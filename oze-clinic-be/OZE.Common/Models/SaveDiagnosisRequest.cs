using System.ComponentModel.DataAnnotations;

namespace OZE.Common.Models
{
    // Used to add a diagnosis and to change one
    public class SaveDiagnosisRequest
    {
        // ICD-10 code from the clinic's list (Icd10Codes); the name is taken from the list
        public string? DiagnosisCode { get; set; }

        // Kept for older callers: ignored when the code is in the list
        public string? DiagnosisName { get; set; }

        public string? Description { get; set; }

        // An examination has one primary diagnosis, choosing this one makes the others secondary
        // FDI numbers of the teeth concerned (optional)
        public List<string>? Teeth { get; set; }
        public bool IsPrimary { get; set; }
    }
}
