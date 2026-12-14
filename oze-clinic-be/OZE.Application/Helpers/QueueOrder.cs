using OZE.Common.Constants;
using OZE.Domain.Entities;

namespace OZE.Application.Helpers
{
    // The order of the imaging and minor surgery queues (and of the queue board): the higher priority first, then the
    // patients who never missed a call before those who did (fewer misses first), then the queue number. The examination queue
    // uses WaitingOrder, which also starts with the priority.
    public static class QueueOrder
    {
        public static List<QueueEntry> Sort(IEnumerable<QueueEntry> entries) =>
            entries
                .OrderByDescending(x => x.Priority)
                .ThenBy(x => x.SkipCount)
                .ThenBy(x => x.QueueNumber)
                .ThenBy(x => x.Id)
                .ToList();

        // Set by the receptionist on this entry, or (an entry that took the visit's priority) the visit's reason
        public static string? PriorityReasonOf(QueueEntry x)
        {
            if (x.Priority == PriorityConstants.Normal)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(x.PriorityReason))
            {
                return x.PriorityReason;
            }

            return x.Appointment != null && x.Appointment.Priority == x.Priority ? x.Appointment.PriorityReason : null;
        }
    }
}
