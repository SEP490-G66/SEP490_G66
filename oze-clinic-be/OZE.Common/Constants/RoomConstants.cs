namespace OZE.Common.Constants
{
    public static class RoomConstants
    {
        public const string ActiveStatus = "Active";
        public const string InactiveStatus = "Inactive";

        // Legacy value still present in some DBs until migrated; not accepted on write.
        public const string MaintenanceStatus = "Maintenance";

        public const int MinSlotCount = 1;
        public const int MaxSlotCount = 20;
        public const int DefaultSlotCount = 1;

        // Must match the check constraints CK_Rooms_RoomType and CK_Rooms_Status in RoomConfiguration
        public static readonly string[] RoomTypes = RoomTypeConstants.AllowedTypes;
        public static readonly string[] Statuses = { ActiveStatus, InactiveStatus };
    }
}
