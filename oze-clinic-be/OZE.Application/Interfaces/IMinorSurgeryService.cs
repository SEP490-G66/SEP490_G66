using OZE.Common.Models;

namespace OZE.Application.Interfaces
{
    // The surgery doctor's side of the minor surgery queue, after "Gọi" and "Có mặt" (IQueueService):
    // "Bắt đầu" -> procedures (name, content, price from the catalog when the name matches) -> "Hoàn thành".
    public interface IMinorSurgeryService
    {
        // "Bắt đầu tiểu phẫu": the patient marked present is taken in (IN_PROGRESS)
        Task<MinorSurgeryResponse> StartAsync(long queueEntryId, string doctorUserId, CancellationToken cancellationToken = default);

        // Replaces the procedures recorded so far (while the surgery is in progress)
        Task<MinorSurgeryResponse> SaveProceduresAsync(long queueEntryId, SaveMinorSurgeryProceduresRequest request, string doctorUserId,
            CancellationToken cancellationToken = default);

        // "Hoàn thành tiểu phẫu": the procedures go on the visit invoice, the entry is COMPLETED and so is the visit
        Task<MinorSurgeryResponse> CompleteAsync(long queueEntryId, string doctorUserId, CancellationToken cancellationToken = default);
    }
}
