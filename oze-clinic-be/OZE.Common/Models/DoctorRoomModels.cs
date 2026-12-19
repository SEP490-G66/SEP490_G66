namespace OZE.Common.Models
{
    // The signed-in doctor's room today: patients still to see (in call order) and the ones done. A doctor on shift in the
    // minor surgery room also has the patients sent there after their examination (QueueType MinorSurgery)
    public class DoctorRoomResponse
    {
        public List<DoctorRoomPatientResponse> Queue { get; set; } = new();
        // The doctor's patients sent to imaging and not back yet (Status PAUSED): shown on the queue page, not callable
        public List<DoctorRoomPatientResponse> AtImaging { get; set; } = new();
        public List<DoctorRoomDoneResponse> Done { get; set; } = new();
    }

    public class DoctorRoomPatientResponse
    {
        // Call and skip use the queue entry, start and complete use the appointment, the exam screens use the examination
        public long QueueEntryId { get; set; }
        // Examination, or MinorSurgery for a patient sent to this doctor's minor surgery room after the examination
        public string QueueType { get; set; } = string.Empty;
        public long AppointmentId { get; set; }
        public string AppointmentCode { get; set; } = string.Empty;
        public long? ExaminationId { get; set; }
        public string? ExaminationStatus { get; set; }
        public int QueueNumber { get; set; }
        // WAITING, CALLED, SKIPPED, ATTENDED or IN_PROGRESS; PAUSED in AtImaging
        public string Status { get; set; } = string.Empty;
        public int Priority { get; set; }
        // Why the patient is moved up (receptionist or check-in); null at normal priority
        public string? PriorityReason { get; set; }
        public int SkipCount { get; set; }
        // Back from an X-ray with the examination still open: resuming continues the same examination
        public bool IsReturning { get; set; }
        // DONE (đã có kết quả chụp) for a patient back from the X-ray, else null. A patient still at imaging is not in this queue
        public string? ImagingStage { get; set; }
        public DateTimeOffset? CalledAt { get; set; }
        // Called ahead of these waiting numbers ("1, 2"), null when called in turn
        public string? CalledAheadOf { get; set; }
        public DateTimeOffset? StartedAt { get; set; }
        // Examination time counted so far (seconds, imaging excluded), and since when it is still running (null: paused)
        public int ElapsedSeconds { get; set; }
        public DateTimeOffset? RunningSince { get; set; }
        public DateTimeOffset? CheckInAt { get; set; }
        public TimeOnly? TimeSlotStart { get; set; }
        // End of the time held for the visit (moves when the doctor extends it)
        public TimeOnly? TimeSlotEnd { get; set; }
        public string? Reason { get; set; }
        // Note of the queue entry, e.g. "Chuyển từ Phòng khám · BS. Lê Thu Hà" for a patient referred to the minor surgery room
        public string? Note { get; set; }
        public int PatientId { get; set; }
        public string PatientCode { get; set; } = string.Empty;
        public string PatientName { get; set; } = string.Empty;
        public string? Gender { get; set; }
        public DateOnly? DateOfBirth { get; set; }
        public string? PhoneNumber { get; set; }
        public string? Address { get; set; }
        public string? EmergencyContactPhone { get; set; }
        public List<DoctorRoomServiceResponse> Services { get; set; } = new();
        // Minor surgery only: the procedures recorded so far (charged on the visit invoice once the surgery is finished)
        public List<MinorSurgeryProcedureResponse> Procedures { get; set; } = new();
    }

    public class MinorSurgeryProcedureResponse
    {
        public long Id { get; set; }
        public int? ProcedureId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public decimal UnitPrice { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class DoctorRoomServiceResponse
    {
        public int ServiceId { get; set; }
        // The type of the service the patient booked ("Trám răng" of "Nha khoa tổng quát"), if any
        public int? VariantId { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    public class DoctorRoomDoneResponse
    {
        public long AppointmentId { get; set; }
        public string QueueType { get; set; } = string.Empty;
        public int QueueNumber { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public DateTimeOffset? CompletedAt { get; set; }
        // Called ahead of these waiting numbers ("1, 2"), null when called in turn
        public string? CalledAheadOf { get; set; }
    }
}
