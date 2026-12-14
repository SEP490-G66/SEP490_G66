using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OZE.Common.Constants
{
    // Static like the other constant classes, so it cannot be instantiated
    public static class WorkShiftConstants
    {
        public const int DaysInWeek = 7;
        public const DayOfWeek WeekStartDay = DayOfWeek.Monday;

        // A doctor can start a shift this long before it is due to begin, until it is over
        public const int ClockInEarlyMinutes = 30;

        // BR-073: a doctor who has not started the shift this long after it was due to begin is marked absent, and the
        // patients booked in it are told
        public const int AbsentAfterMinutes = 15;
        public const string AutoAbsenceReason = "Không bắt đầu ca sau 15 phút";

        // Bulk create (F-ADM-09): max inclusive span between fromDate and toDate
        public const int MaxBulkRangeDays = 62;
        public const int MaxBulkStaffCount = 20;
        public const int MaxBulkSlotCount = 3;
    }
}
