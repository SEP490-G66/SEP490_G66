using OZE.Common.Constants;
using System;
using System.ComponentModel.DataAnnotations;

namespace OZE.Common.Models
{
    // What every booking needs, whether a guest or a signed-in patient makes it
    public class BookingRequest
    {
        // Services the patient picked; the general exam is added by the system, so this may be empty
        [MaxLength(AppointmentConstants.MaxServicesPerBooking, ErrorMessage = AppointmentConstants.TooManyServicesMessage)]
        public List<int> ServiceId { get; set; } = new();

        // Variants the patient picked; each one belongs to a service, which the system finds from the variant
        [MaxLength(AppointmentConstants.MaxServicesPerBooking, ErrorMessage = AppointmentConstants.TooManyServicesMessage)]
        public List<int> VariantId { get; set; } = new();

        [Required]
        public DateOnly? Date { get; set; }

        [Required]
        public TimeOnly? SlotStart { get; set; }

        // Optional; null means the system picks the doctor with the fewest appointments
        public int? DoctorId { get; set; }

        [MaxLength(500)]
        public string? Note { get; set; }

        // Signed-in patient: one of their family members (null = themselves). Receptionist: an existing patient record.
        // Ignored for guest booking
        public int? PatientId { get; set; }
    }
}
