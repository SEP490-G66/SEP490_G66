using System;
using System.ComponentModel.DataAnnotations;

namespace OZE.Common.Models
{
    // A family member the account holder books for. The phone is optional (a child may have none): without one the
    // clinic reaches the account holder.
    public class DependentRequest
    {
        [Required]
        [MaxLength(100)]
        public string FullName { get; set; } = string.Empty;

        [Required]
        public DateOnly? DateOfBirth { get; set; }

        [Required]
        public string Gender { get; set; } = string.Empty;

        // PatientConstants.Relationship
        [Required]
        public string Relationship { get; set; } = string.Empty;

        public string? PhoneNumber { get; set; }
    }
}
