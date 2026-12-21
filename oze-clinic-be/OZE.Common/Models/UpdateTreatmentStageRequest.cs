using OZE.Common.Constants;
using System.ComponentModel.DataAnnotations;
namespace OZE.Common.Models
{
    public class UpdateTreatmentStageRequest
    {
        [MaxLength(TextLimits.LongText, ErrorMessage = TextLimits.LongTextMessage)]
        public string? Notes { get; set; }
        public decimal? ActualCost { get; set; }
        // "Kết quả điều trị" (null = keep, empty = clear)
        public string? Result { get; set; }
        // The session's procedures as a whole (null = keep). When sent, ActualCost is their total
        public List<TreatmentProcedureRequest>? Procedures { get; set; }
        public DateOnly? NextStageScheduledDate { get; set; }
    }
}
