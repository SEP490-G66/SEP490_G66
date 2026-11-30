using System.ComponentModel.DataAnnotations;

namespace OZE.Common.Models
{
    public class UpdateServiceRequest
    {
        [Required(ErrorMessage = "ServiceCode is required")]
        [MaxLength(20, ErrorMessage = "ServiceCode cannot exceed 20 characters")]
        public string ServiceCode { get; set; } = string.Empty;

        [Required(ErrorMessage = "ServiceName is required")]
        [MaxLength(200, ErrorMessage = "ServiceName cannot exceed 200 characters")]
        public string ServiceName { get; set; } = string.Empty;

        public string? Description { get; set; }

        [Range(0, double.MaxValue, ErrorMessage = "ReferencePrice must be greater than or equal to 0")]
        public decimal ReferencePrice { get; set; } = 0;

        [Range(1, int.MaxValue, ErrorMessage = "EstimatedMinutes must be greater than 0")]
        public int? EstimatedMinutes { get; set; }

        // Months until the patient should come back (periodic recall); empty = no recall
        [System.ComponentModel.DataAnnotations.Range(1, 60)]
        public int? RecallIntervalMonths { get; set; }

        [MaxLength(20, ErrorMessage = "RequiredRoomType cannot exceed 20 characters")]
        public string? RequiredRoomType { get; set; }

        // NONE / ALLOWED / REQUIRED; left out = NONE. The percent is needed unless the policy is NONE
        public string? DepositPolicy { get; set; }

        [Range(0.01, 100, ErrorMessage = "DepositPercent must be between 0 and 100")]
        public decimal? DepositPercent { get; set; }

        [MaxLength(500, ErrorMessage = "DepositPurpose cannot exceed 500 characters")]
        public string? DepositPurpose { get; set; }

        // Left out (null) keeps the current state, so a form that does not send it does not turn the service off
        public bool? IsActive { get; set; }
    }
}
