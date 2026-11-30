using System.ComponentModel.DataAnnotations;

namespace OZE.Common.Models
{
    // "Chỉ định chuyển phòng · tiểu phẫu": the doctor sends the visit to the queue of the minor surgery room
    public class ReferMinorSurgeryRequest
    {
        // What to do there, shown in the room's queue
        [MaxLength(300)]
        public string? Note { get; set; }
    }
}
