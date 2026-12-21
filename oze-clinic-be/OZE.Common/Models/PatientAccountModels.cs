namespace OZE.Common.Models
{
    // Patient accounts on the manager's "Tài khoản & nhân sự" page (api/PatientAccounts, ClinicManager only).
    public class PatientAccountQueryRequest
    {
        // Matches the full name, patient code, email or phone number.
        public string? Keyword { get; set; }
        public bool? IsActive { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    public class PatientAccountResponse
    {
        public string UserId { get; set; } = string.Empty;
        public int? PatientId { get; set; }
        public string? PatientCode { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public string? Email { get; set; }
        public bool PhoneNumberConfirmed { get; set; }
        // Signed up with Google (no password of its own)
        public bool UsesGoogle { get; set; }
        public bool IsActive { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public int DependentCount { get; set; }
        // Unfinished appointments from today on, of the account holder and the dependents it manages
        public int UpcomingAppointmentCount { get; set; }
    }

    public class PatientAccountDetailResponse : PatientAccountResponse
    {
        public DateOnly? DateOfBirth { get; set; }
        public string? Gender { get; set; }
        public string? Address { get; set; }
        public List<PatientAccountDependentResponse> Dependents { get; set; } = new();
    }

    public class PatientAccountDependentResponse
    {
        public int PatientId { get; set; }
        public string PatientCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? Relationship { get; set; }
        public DateOnly? DateOfBirth { get; set; }
        public string? Gender { get; set; }
    }
}
