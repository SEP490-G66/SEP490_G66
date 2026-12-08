namespace OZE.Domain.Entities
{
    // A chair or imaging machine inside a room. Occupancy is derived from QueueEntry, not stored here.
    public class RoomUnit
    {
        public int Id { get; set; }
        public int RoomId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string UnitKind { get; set; } = string.Empty;
        public string Status { get; set; } = "Active";
        public string? Note { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }

        public virtual Room Room { get; set; } = null!;
    }
}
