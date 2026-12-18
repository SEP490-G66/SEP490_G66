namespace OZE.Domain.Entities
{
    public class QueueEntry
    {
        public long Id { get; set; }
        public long AppointmentId { get; set; }
        public string QueueType { get; set; } = string.Empty;
        public int? RoomId { get; set; }
        public int? AssignedStaffId { get; set; }
        public int QueueNumber { get; set; }
        public int Priority { get; set; }
        // Why the receptionist moved the patient up in this queue (null at normal priority)
        public string? PriorityReason { get; set; }
        // How many times the patient was called and not there; the more times, the further back in the queue
        public int SkipCount { get; set; }
        public string Status { get; set; } = "WAITING";
        public DateTimeOffset? CalledAt { get; set; }
        // Called ahead of others who were waiting before them ("1, 2"): the numbers passed over; kept for the day
        public string? CalledAheadOf { get; set; }
        // When the patient was first marked present ("Có mặt") in the room, else when the work started
        public DateTimeOffset? StartedAt { get; set; }
        // Examination time already counted, in seconds, without the time spent at imaging
        public int ElapsedSeconds { get; set; }
        // The examination clock is running since this moment; null while paused (at imaging) or not started
        public DateTimeOffset? RunningSince { get; set; }
        public DateTimeOffset? CompletedAt { get; set; }
        public string? Notes { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();
        public DateTimeOffset CreatedAt { get; set; }

        public virtual Appointment Appointment { get; set; } = null!;
        public virtual Room? Room { get; set; }
        public virtual StaffProfile? AssignedStaff { get; set; }
    }
}
