using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OZE.Common.Constants
{
    public static class ConfigKeyConstants
    {
        public const string BookingMaxDaysAhead = "Booking.MaxDaysAhead";
        public const string BookingMinHoursAhead = "Booking.MinHoursAhead";
        // A patient cannot cancel online when the appointment starts in fewer hours than this
        public const string BookingCancelCutoffHours = "Booking.CancelCutoffHours";
        public const string SlotDurationMinutes = "Clinic.SlotDurationMinutes";
        // Code of the service that every appointment starts with
        public const string GeneralExamServiceCode = "Booking.GeneralExamServiceCode";
        // A booked patient who checks in more than this many minutes after the slot start is "late" in the waiting list
        public const string CheckInLateMinutes = "CheckIn.LateMinutes";
        public const string CheckInEarlyMinutes = "CheckIn.EarlyMinutes";
        public const string ClinicWorkStartTime = "Clinic.WorkStartTime";
        public const string ClinicWorkEndTime = "Clinic.WorkEndTime";
        // Lunch break (HH:mm): no appointment slot starts or runs inside it
        public const string ClinicBreakStartTime = "Clinic.BreakStartTime";
        public const string ClinicBreakEndTime = "Clinic.BreakEndTime";
        // Time (HH:mm) after which the visits of the day still open are closed: no-show, or cancelled
        public const string ClinicEndOfDayTime = "Clinic.EndOfDayTime";
        // Missed calls ("Vắng mặt") allowed before a patient not examined yet leaves the examination queue as no-show
        public const string QueueMaxSkips = "Queue.MaxSkips";
        // A PENDING appointment not confirmed within this many hours of being booked (or rescheduled) is overdue
        public const string BookingPendingConfirmHours = "Booking.PendingConfirmHours";
        // A PENDING appointment whose visit starts within this many hours is overdue, however recently it was booked
        public const string BookingPendingVisitSoonHours = "Booking.PendingVisitSoonHours";
        // The desk must confirm an online booking at least this many hours before its time; later ones are auto-cancelled
        public const string BookingConfirmCutoffHours = "Booking.ConfirmCutoffHours";
        // The clinic's hotline, shown on the website and the patient screens (e.g. "0866 866 010")
        public const string ClinicHotline = "Clinic.Hotline";
        // The fake clinic time the clinic manager set on the admin screen (JSON, test servers only); not listed with the other settings
        public const string FakeClock = "Clinic.FakeClock";
        // Catalogs kept as JSON lists; managed on their own admin pages, not on the settings page
        public const string Icd10Catalog = "Catalog.Icd10Codes";
        public const string ProcedureCatalog = "Catalog.Procedures";
    }
}
