using System;
using System.ComponentModel.DataAnnotations;
using OZE.Common.Constants;

namespace OZE.Common.Models
{
    // A guest also sends who they are; a signed-in patient does not, because that comes from the patient record
    public class GuestBookingRequest : BookingRequest
    {
        [Required]
        [MaxLength(100)]
        public string FullName { get; set; } = string.Empty;

        // The format is checked in the service
        [Required]
        public string PhoneNumber { get; set; } = string.Empty;

        // Optional; the format is checked in the service only when a value is given
        public string? Email { get; set; }

        // The guest's details, kept on the patient record so the front desk sees them when it calls to confirm
        public string? Gender { get; set; }
        public DateOnly? DateOfBirth { get; set; }
        [MaxLength(PatientConstants.Person.AddressMaxLength)]
        public string? Address { get; set; }
    }
}
