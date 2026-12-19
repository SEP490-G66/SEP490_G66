using System.ComponentModel.DataAnnotations;

namespace OZE.Common.Models
{
    // A visit for a plan session: the doctor chooses whether its exam fee is collected (the patient was checked again)
    public class SetExamFeeRequest
    {
        [Required]
        public bool? Charge { get; set; }
    }
}
