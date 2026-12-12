namespace OZE.Common.Models
{
    // A booked (pending or confirmed) appointment of today or later that uses a service being turned off
    public record ServiceUpcomingAppointment(long AppointmentId, int PatientId, DateOnly AppointmentDate, TimeOnly? TimeSlotStart);

    // What the manager is warned about before turning a service off
    public class ServiceDeactivationImpactDto
    {
        public int ServiceId { get; set; }
        public int UpcomingAppointmentCount { get; set; }
    }
}
