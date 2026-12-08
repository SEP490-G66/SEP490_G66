namespace OZE.Common.Models
{
    public class RoomUnitResponse
    {
        public int Id { get; set; }
        public int RoomId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string UnitKind { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string? Note { get; set; }
        // Derived: a QueueEntry with this unit is CALLED or IN_PROGRESS
        public bool InUse { get; set; }
        public DateTimeOffset? CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
    }
}
