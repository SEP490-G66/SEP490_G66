using System;
using System.Collections.Generic;

namespace OZE.Common.Models
{
    public class AppointmentResponse
    {
        public long Id { get; set; }
        public string AppointmentCode => $"LH{Id:D6}";
        public int PatientId { get; set; }
        public string PatientCode { get; set; } = string.Empty;
        public string PatientName { get; set; } = string.Empty;
        public string PatientPhoneNumber { get; set; } = string.Empty;
        // The patient's details, for the front desk (confirming a booking by phone)
        public string? PatientGender { get; set; }
        public DateOnly? PatientDateOfBirth { get; set; }
        public string? PatientAddress { get; set; }
        public string? PatientEmail { get; set; }
        // Booked without an account: the record is provisional until check-in
        public bool PatientProvisional { get; set; }

        // A family member booked by an account holder: the holder's name (the phone and email above are then the holder's)
        public string? ManagedByName { get; set; }
        public int? DoctorId { get; set; }
        public string? DoctorName { get; set; }
        // The kind of room the services need (RoomTypeConstants); only a doctor with a shift in such a room can take the patient
        public string RequiredRoomType { get; set; } = string.Empty;
        // Kept for the current frontend: the first service of the appointment
        public int ServiceId { get; set; }
        public string ServiceName { get; set; } = string.Empty;
        public List<AppointmentServiceResponse> Services { get; set; } = new();
        public string AppointmentType { get; set; } = string.Empty;
        public DateOnly AppointmentDate { get; set; }
        // Null for a walk-in, who has no booked time
        public TimeOnly? TimeSlotStart { get; set; }
        public TimeOnly? TimeSlotEnd { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTimeOffset? CheckInAt { get; set; }
        // Filled when the patient checks in: the room of the doctor's shift, where the patient goes
        public int? RoomId { get; set; }
        public string? RoomName { get; set; }
        // Number of the open examination queue entry (checked in, not yet done); given at check-in and kept for the day
        public int? QueueNumber { get; set; }
        // Checked in for a treatment session not paid yet: the patient pays at the desk before entering the queue
        public bool AwaitingPayment { get; set; }
        // What the patient pays at the desk first: EXAM_FEE or SESSION (CashierConstants.UrgentReason)
        public string? AwaitingPaymentFor { get; set; }
        public string? CancellationReason { get; set; }
        public string? Notes { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public long? ParentAppointmentId { get; set; }
        // True when the patient booked it themselves: they can move or cancel it online; otherwise the clinic arranged it
        // (a treatment session, a follow-up) and they send a change request instead
        public bool BookedByPatient { get; set; }
        // Set when the visit is booked for a session of a treatment plan
        public AppointmentPlanSessionResponse? PlanSession { get; set; }
        public long? ExaminationId { get; set; }
        public string? ExaminationStatus { get; set; }
        public FollowUpSummaryResponse? FollowUp { get; set; }

        /// <summary>
        /// Soft payment warnings (AD-9). Populated on complete-examination when patient has debt/overdue installments.
        /// Empty on other appointment endpoints.
        /// </summary>
        public List<PaymentWarning> PaymentWarnings { get; set; } = new();
    }
}
