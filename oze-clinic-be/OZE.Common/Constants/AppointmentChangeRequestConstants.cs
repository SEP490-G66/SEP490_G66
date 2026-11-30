namespace OZE.Common.Constants
{
    // "Xin đổi / huỷ lịch": a patient cannot move or cancel a visit the clinic arranged (a treatment session, a follow-up
    // booked by the front desk); they ask, and the front desk calls back and handles it.
    public static class AppointmentChangeRequestConstants
    {
        public static class Type
        {
            public const string Reschedule = "Reschedule";
            public const string Cancel = "Cancel";
        }

        public static readonly string[] Types = { Type.Reschedule, Type.Cancel };

        // Pending: waiting for the front desk. WaitingDoctor: the visit is cancelled and the doctor in charge decides about
        // the treatment session. The other ones are final.
        public static class Status
        {
            public const string Pending = "Pending";
            public const string WaitingDoctor = "WaitingDoctor";
            public const string Rescheduled = "Rescheduled";
            public const string Cancelled = "Cancelled";
            public const string Kept = "Kept";
            public const string Withdrawn = "Withdrawn";
        }

        // What the front desk did with a request
        public static readonly string[] Outcomes = { Status.Rescheduled, Status.Cancelled, Status.Kept };

        // Still open: the patient cannot send another request for the same visit
        public static readonly string[] OpenStatuses = { Status.Pending, Status.WaitingDoctor };

        // What the doctor decided about the session the patient does not want any more
        public static class Decision
        {
            public const string KeepSession = "KeepSession";
            public const string CancelSession = "CancelSession";
            public const string StopPlan = "StopPlan";
        }

        public static readonly string[] Decisions = { Decision.KeepSession, Decision.CancelSession, Decision.StopPlan };

        public const int ReasonMaxLength = 200;
        public const int NoteMaxLength = 500;
        public const int PreferredTimeMaxLength = 50;
        public const int MaxPreferredTimes = 3;
    }
}
