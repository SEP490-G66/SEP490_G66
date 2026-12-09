namespace OZE.Domain.Entities
{
    public class Patient
    {
        public int Id { get; set; }
        public string? UserId { get; set; }
        // A dependent (family member) has no account of its own: the account holder who books and manages it
        public string? ManagedByUserId { get; set; }
        // How the family member is related to the account holder (PatientConstants.Relationship), null for other records
        public string? Relationship { get; set; }
        public string PatientCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public string? Email { get; set; }
        public DateOnly? DateOfBirth { get; set; }
        public string? Gender { get; set; }
        public string? Address { get; set; }
        public string? InsuranceNumber { get; set; }
        public string? EmergencyContactName { get; set; }
        public string? EmergencyContactPhone { get; set; }
        public string? BloodType { get; set; }
        public string? Notes { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
        public DateTimeOffset? DeletedAt { get; set; }
        // Made by an online or phone booking of someone without an account: not a real record yet. Hidden from patient
        // lists and phone matching; at check-in the receptionist links the visit to an existing record or turns this one
        // into a real record with a real code.
        public bool IsProvisional { get; set; }

        public virtual ApplicationUser? User { get; set; }
        public virtual ApplicationUser? ManagedBy { get; set; }
        public virtual ICollection<PatientMedicalProfile> MedicalProfiles { get; set; } = new List<PatientMedicalProfile>();
        public virtual ICollection<PatientDocument> Documents { get; set; } = new List<PatientDocument>();
        public virtual ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
    }
}
