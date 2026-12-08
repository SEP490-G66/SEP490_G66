using System.ComponentModel.DataAnnotations;

namespace OZE.Common.Models
{
    // Optional body of check-in; without it the patient is checked in with normal priority
    public class CheckInRequest
    {
        // 0 normal, 1 high, 2 urgent; null means normal
        public int? Priority { get; set; }

        // Required when the priority is above normal
        [MaxLength(500)]
        public string? Reason { get; set; }

        // Another doctor working today, when the booked one cannot see the patient; null keeps the booked doctor
        public int? DoctorId { get; set; }

        // Only for a booking made without an account (provisional record): the existing record the visit belongs to.
        // Null makes the provisional record a real one.
        public int? LinkPatientId { get; set; }
    }
}
