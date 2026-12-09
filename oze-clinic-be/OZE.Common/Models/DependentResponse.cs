using System;

namespace OZE.Common.Models
{
    public class DependentResponse
    {
        public int Id { get; set; }
        public string PatientCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public DateOnly? DateOfBirth { get; set; }
        public string? Gender { get; set; }
        public string? Relationship { get; set; }
        public string? PhoneNumber { get; set; }
        // Not seen at the clinic yet: the receptionist links or makes the real record at the first check-in
        public bool IsProvisional { get; set; }
        // Has an appointment of today or later that is not finished: the profile cannot be removed yet
        public bool HasOpenAppointment { get; set; }
    }
}
