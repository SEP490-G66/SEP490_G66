using System.ComponentModel.DataAnnotations;
using OZE.Common.Constants;

namespace OZE.Common.Models
{
    public class UpdateRoomUnitRequest : CreateRoomUnitRequest
    {
        [Required(ErrorMessage = "Unit status is required")]
        [AllowedValues(RoomUnitConstants.ActiveStatus, RoomUnitConstants.MaintenanceStatus, RoomUnitConstants.InactiveStatus,
            ErrorMessage = ErrorConstants.RoomUnitMessage.InvalidStatus)]
        public string Status { get; set; } = string.Empty;
    }
}
