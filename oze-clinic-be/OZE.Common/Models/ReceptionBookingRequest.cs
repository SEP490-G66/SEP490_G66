using System.ComponentModel.DataAnnotations;
using OZE.Common.Constants;

namespace OZE.Common.Models
{
    // F-APT-09: the receptionist books for a patient on the phone or at the counter; the booking is confirmed at once
    public class ReceptionBookingRequest : BookingRequest
    {
        // PatientId (on BookingRequest): an existing patient record (with or without an account)

        // For a new patient, when PatientId is empty
        [MaxLength(100)]
        public string? FullName { get; set; }

        public string? PhoneNumber { get; set; }

        [MaxLength(256)]
        public string? Email { get; set; }

        // Optional; saved only when a new patient record is created
        public string? Gender { get; set; }

        public DateOnly? DateOfBirth { get; set; }

        [MaxLength(PatientConstants.Person.AddressMaxLength)]
        public string? Address { get; set; }

        // Optional: the treatment plan session this visit is for. Needs PatientId; when no service is picked the
        // session's service is booked
        public long? TreatmentPlanStageId { get; set; }
    }
}
