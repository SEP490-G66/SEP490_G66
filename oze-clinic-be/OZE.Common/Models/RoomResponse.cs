namespace OZE.Common.Models
{
    public class RoomResponse
    {
        public int Id { get; set; }
        public string RoomName { get; set; } = string.Empty;
        public string RoomType { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string? Floor { get; set; }
        public string? Description { get; set; }
        public int SlotCount { get; set; }
        // SlotCount minus queue entries currently CALLED or IN_PROGRESS in this room
        public int FreeSlotCount { get; set; }
        public DateTimeOffset? CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
    }
}
