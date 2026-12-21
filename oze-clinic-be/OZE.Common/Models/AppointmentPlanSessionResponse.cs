namespace OZE.Common.Models
{
    // The treatment plan session an appointment is booked for ("Buổi 4/6 · Niềng răng")
    public class AppointmentPlanSessionResponse
    {
        public long TreatmentPlanId { get; set; }
        public string? PlanName { get; set; }
        public long StageId { get; set; }
        public int StageNumber { get; set; }
        public string? StageName { get; set; }
        // Sessions of the plan, cancelled ones left out
        public int TotalStages { get; set; }
        public string StageStatus { get; set; } = string.Empty;
        // The doctor chosen for the session in the plan (the planning doctor when none was chosen): the session stays
        // with them unless they have no free time on the day it is moved to
        public int? DoctorId { get; set; }
    }
}
