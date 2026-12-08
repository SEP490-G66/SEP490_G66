namespace OZE.Common.Constants
{
    public static class RoomUnitConstants
    {
        public const string ChairKind = "Chair";
        public const string MachineKind = "Machine";

        public const string ActiveStatus = "Active";
        public const string MaintenanceStatus = "Maintenance";
        public const string InactiveStatus = "Inactive";

        // Must match CK_RoomUnits_UnitKind and CK_RoomUnits_Status in RoomUnitConfiguration
        public static readonly string[] UnitKinds = { ChairKind, MachineKind };
        public static readonly string[] Statuses = { ActiveStatus, MaintenanceStatus, InactiveStatus };

        public const int MaxInitialUnitCount = 20;

        public static string ExpectedKindForRoomType(string roomType)
            => roomType == RoomTypeConstants.XRay ? MachineKind : ChairKind;

        public static string CodeSuffixForKind(string unitKind)
            => unitKind == MachineKind ? "M" : "G";
    }
}
