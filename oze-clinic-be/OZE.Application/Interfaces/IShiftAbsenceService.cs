namespace OZE.Application.Interfaces
{
    public interface IShiftAbsenceService
    {
        // Marks today's doctor shifts not started in time as absent and tells their patients; returns how many were marked
        Task<int> MarkMissedShiftsAsync(CancellationToken cancellationToken = default);
    }
}
