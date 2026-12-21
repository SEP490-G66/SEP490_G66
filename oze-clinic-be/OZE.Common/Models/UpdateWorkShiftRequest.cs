using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OZE.Common.Models
{
    public class UpdateWorkShiftRequest
    {
        [Required]
        public string StaffUserId { get; set; } = string.Empty;
        [Required]
        public DateOnly? ScheduleDate { get; set; }
        [Required]
        public TimeOnly? ShiftStart { get; set; }
        [Required]
        public TimeOnly? ShiftEnd { get; set; }
        public int? RoomId { get; set; }
        // Same limits as the bulk request and the StaffSchedules columns
        [MaxLength(200)]
        public string? Assignment { get; set; }
        [MaxLength(500)]
        public string? Note { get; set; }
    }
}
