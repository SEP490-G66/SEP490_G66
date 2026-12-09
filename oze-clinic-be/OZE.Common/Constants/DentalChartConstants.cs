namespace OZE.Common.Constants
{
    public static class DentalChartConstants
    {
        // Must match the column lengths in ExaminationToothFindingConfiguration
        public const int ToothNumberMaxLength = 5;
        // The notes column has no limit, so the service enforces this one
        public const int NotesMaxLength = 500;

        // FDI numbering: the first digit is the quadrant, the second is the tooth in it.
        // Quadrants 1-4 hold the permanent teeth (1-8), quadrants 5-8 hold the baby teeth (1-5).
        public const int LastPermanentQuadrant = 4;
        public const int PermanentTeethPerQuadrant = 8;
        public const int LastBabyToothQuadrant = 8;
        public const int BabyTeethPerQuadrant = 5;
    }
}
