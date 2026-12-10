using System.ComponentModel.DataAnnotations;

namespace OZE.Common.Models
{
    /// <summary>Khoảng ngày cần đếm số ca trống (lịch tuần ở trang Đặt lịch khám).</summary>
    public class AvailableDaysRequest
    {
        // Services the patient picked; the general exam is added by the system, so this may be empty
        public List<int> ServiceId { get; set; } = new();

        // Variants the patient picked; each one belongs to a service, which the system finds from the variant
        public List<int> VariantId { get; set; } = new();

        // The treatment plan session being booked (receptionist): the slot then lasts as long as the doctor set for the session,
        // and a minor surgery session is held in a minor surgery room. Left out, the booking is an exam visit of one slot.
        public long? TreatmentPlanStageId { get; set; }

        // Moving an existing appointment: with no ServiceId / VariantId sent, its own services and plan session are used
        // (as the reschedule itself does), and its current time does not count as taken
        public long? AppointmentId { get; set; }

        [Required]
        public DateOnly? From { get; set; }

        [Required]
        public DateOnly? To { get; set; }

        // Optional; null means "any suitable doctor"
        public int? DoctorId { get; set; }
    }

    /// <summary>Số ca còn trống của một ngày.</summary>
    public class AvailableDayResponse
    {
        public DateOnly Date { get; set; }
        // Free slots of the day: each doctor free at a start time counts one (two doctors free at 14:00 = 2)
        public int FreeSlotCount { get; set; }
        // A suitable doctor works that day; false = day off, true with 0 free slots = full
        public bool IsWorkingDay { get; set; }
        public TimeOnly? FirstSlotStart { get; set; }
    }
}
