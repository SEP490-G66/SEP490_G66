namespace OZE.Common.Constants
{
    // Customer care (follow-up and periodic recall)
    public static class CareConstants
    {
        // Outcome of a follow-up call made by the receptionist
        public const string OutcomeBooked = "Booked";
        public const string OutcomeCallBack = "CallBack";
        public const string OutcomeUnreachable = "Unreachable";
        public const string OutcomeDeclined = "Declined";

        public static readonly string[] Outcomes = { OutcomeBooked, OutcomeCallBack, OutcomeUnreachable, OutcomeDeclined };

        public const int RecallMaxMonths = 60;
        public const int NoteMaxLength = 500;
    }
}
