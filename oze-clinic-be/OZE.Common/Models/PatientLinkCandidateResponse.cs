namespace OZE.Common.Models
{
    // An existing patient record a booking made without an account may belong to (same phone)
    public class PatientLinkCandidateResponse
    {
        public int PatientId { get; set; }
        public string PatientCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public DateOnly? DateOfBirth { get; set; }
        public string? Gender { get; set; }
        public bool HasAccount { get; set; }
        // Same name as the one given at booking (accents and case ignored): likely the same person
        public bool SameName { get; set; }
    }
}
