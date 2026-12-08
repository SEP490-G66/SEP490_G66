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
        // Active units in the room (Maintenance/Inactive excluded)
        public int ActiveUnitCount { get; set; }
        // Active units with no QueueEntry in CALLED or IN_PROGRESS
        public int FreeUnitCount { get; set; }
        public DateTimeOffset? CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
    }
}
