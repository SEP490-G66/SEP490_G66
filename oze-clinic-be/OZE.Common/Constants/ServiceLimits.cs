namespace OZE.Common.Constants
{
    public static class ServiceLimits
    {
        // A service takes at most one working day
        public const int MaxEstimatedMinutes = 480;
        public const string EstimatedMinutesMessage = "Estimated minutes must be between 1 and 480.";
    }
}
