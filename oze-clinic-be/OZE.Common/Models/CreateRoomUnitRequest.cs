using System.ComponentModel.DataAnnotations;
using OZE.Common.Constants;

namespace OZE.Common.Models
{
    public class CreateRoomUnitRequest
    {
        [Required(ErrorMessage = "Unit code is required")]
        [MaxLength(30, ErrorMessage = "Unit code must not exceed 30 characters")]
        public string Code { get; set; } = string.Empty;

        [Required(ErrorMessage = "Unit name is required")]
        [MaxLength(100, ErrorMessage = "Unit name must not exceed 100 characters")]
        public string Name { get; set; } = string.Empty;

        [Required(ErrorMessage = "Unit kind is required")]
        [AllowedValues(RoomUnitConstants.ChairKind, RoomUnitConstants.MachineKind,
            ErrorMessage = ErrorConstants.RoomUnitMessage.InvalidUnitKind)]
        public string UnitKind { get; set; } = string.Empty;

        [MaxLength(500, ErrorMessage = "Note must not exceed 500 characters")]
        public string? Note { get; set; }
    }
}
