using OZE.Common.Constants;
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

        [MaxLength(500, ErrorMessage = "Description cannot exceed 500 characters")]
        public string? Description { get; set; }

        [Range(0, InvoiceConstants.MaxUnitPrice, ErrorMessage = ErrorConstants.InvoiceMessage.AmountTooLarge)]
        public decimal ReferencePrice { get; set; } = 0;

        [Range(1, ServiceLimits.MaxEstimatedMinutes, ErrorMessage = ServiceLimits.EstimatedMinutesMessage)]
        public int? EstimatedMinutes { get; set; }

        // Months until the patient should come back (periodic recall); empty = no recall
        [System.ComponentModel.DataAnnotations.Range(1, 60)]
        public int? RecallIntervalMonths { get; set; }

        [MaxLength(20, ErrorMessage = "RequiredRoomType cannot exceed 20 characters")]
        public string? RequiredRoomType { get; set; }

        // "Dịch vụ có nhiều loại"; null keeps the current value
        public bool? HasVariants { get; set; }

        // Imaging service the doctor orders (X-ray room only; ignored for other rooms). No modality = not orderable.
        // Area mode: TEETH / SIDES / FIXED; default area: needed by FIXED; options separated by ';': the choices of
        // SIDES (at least one), the jaws of TEETH (UPPER / LOWER, empty = both)
        public string? ImagingModality { get; set; }
        public string? ImagingAreaMode { get; set; }
        [MaxLength(100, ErrorMessage = "ImagingDefaultArea cannot exceed 100 characters")]
        public string? ImagingDefaultArea { get; set; }
        [MaxLength(300, ErrorMessage = "ImagingAreaOptions cannot exceed 300 characters")]
        public string? ImagingAreaOptions { get; set; }
        // Public website content; left out (null) keeps what the service has
        public ServiceWebsiteDto? Website { get; set; }

        // Left out (null) keeps the current state, so a form that does not send it does not turn the service off
        public bool? IsActive { get; set; }
    }
}
