using System;

namespace OZE.Common.Models
{
    public class FollowUpQueryParameters
    {
        public DateOnly? FromDate { get; set; }
        public DateOnly? ToDate { get; set; }
        public int? DoctorId { get; set; }
        // true: only follow-ups that have an appointment scheduled; false: only those without an appointment scheduled; null: all
        public bool? HasAppointment { get; set; }
        // need (PENDING + CONFIRMED + NONE), PENDING, CONFIRMED, NONE (no booked time yet), MISSED (the day passed unconfirmed or NO_SHOW),
        // DONE (arrived or completed); empty: all
        public string? State { get; set; }
        // Also list follow-ups the patient declined (hidden by default)
        public bool IncludeClosed { get; set; }
        public string? SearchKeyword { get; set; }
        // Same bounds as PagedRequestBase: page from 1, at most 100 rows
        private int _pageNumber = 1;
        public int PageNumber
        {
            get => _pageNumber;
            set => _pageNumber = value < 1 ? 1 : value;
        }

        private int _pageSize = 10;
        public int PageSize
        {
            get => _pageSize;
            set => _pageSize = value switch { < 1 => 10, > 100 => 100, _ => value };
        }
    }
}
