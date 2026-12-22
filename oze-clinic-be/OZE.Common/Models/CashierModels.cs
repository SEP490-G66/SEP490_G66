using System.ComponentModel.DataAnnotations;
using OZE.Common.Constants;
using OZE.Common.Models.Base;

namespace OZE.Common.Models
{
    // ---------- Requests ----------

    /// <summary>Truy vấn danh sách bệnh nhân trên màn hình thu ngân kèm bộ lọc trạng thái và ngày.</summary>
    public class CashierPatientQuery : PagedRequestBase
    {
        public DateOnly? Date { get; set; }
        // OWED | PENDING | REFUND | UPCOMING | SETTLED; empty = all
        public string? Status { get; set; }
    }

    /// <summary>Truy vấn danh sách công nợ bệnh nhân theo độ tuổi nợ và khoảng thời gian.</summary>
    public class CashierDebtQuery : PagedRequestBase
    {
        public string? Age { get; set; }
        public DateOnly? FromDate { get; set; }
        public DateOnly? ToDate { get; set; }
    }

    /// <summary>Yêu cầu tạo biên lai thu tiền.</summary>
    public class CreateReceiptRequest
    {
        [Required]
        public int PatientId { get; set; }

        [Required]
        [MaxLength(20)]
        public string PaymentMethod { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? TransactionReference { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        [Required]
        [MinLength(1)]
        public List<CreateReceiptLineRequest> Lines { get; set; } = new();
    }

    /// <summary>Sửa phiếu chuyển khoản đang chờ: thay các khoản, số tiền và hình thức, giữ mã phiếu.</summary>
    public class UpdateReceiptRequest
    {
        [Required]
        [MaxLength(20)]
        public string PaymentMethod { get; set; } = string.Empty;

        [Required]
        [MinLength(1)]
        public List<CreateReceiptLineRequest> Lines { get; set; } = new();
    }

    public class CreateReceiptLineRequest
    {
        [Required]
        [MaxLength(20)]
        public string Kind { get; set; } = string.Empty;

        // PERIOD: the plan of the session
        public long? PlanId { get; set; }

        // PERIOD: id of the treatment session (TreatmentPlanStage)
        public long? PeriodId { get; set; }

        // VISIT_SERVICE: id of the appointment of the visit
        public long? VisitId { get; set; }

        [Range(1, double.MaxValue)]
        public decimal Amount { get; set; }

        // The items this line pays (each at its full price): invoice lines of the visit, or procedures of the session.
        // Left out for a session without procedures (paid as a whole)
        [MaxLength(200)]
        public List<long>? ItemIds { get; set; }
    }

    // ---------- Raw data, same shape as the FE mock (utils/data/mockCashier.jsx) ----------

    public class CashierPatientInfo
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Phone { get; set; }
        // The account that receives the patient's notifications (a family member's go to the account holder)
        public string? NotifyUserId { get; set; }
    }

    // "Nhắc thanh toán" on Công nợ: how much was asked for, and whether the patient has an account to receive it
    public class CashierDebtReminderResponse
    {
        public decimal Owed { get; set; }
        public bool Sent { get; set; }
    }

    public class CashierPlanData
    {
        public long Id { get; set; }
        public int PatientId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public decimal PlanPrice { get; set; }
        public long? InvoiceId { get; set; }
        public List<CashierPeriodData> Periods { get; set; } = new();
    }

    // One treatment session (đợt) of a plan
    public class CashierPeriodData
    {
        public long Id { get; set; }
        public int Seq { get; set; }
        public string? Name { get; set; }
        public long? AppointmentId { get; set; }
        public DateOnly? Date { get; set; }
        // Clinic local HH:mm of the session's appointment, when it has one
        public string? Time { get; set; }
        public decimal PlanAmount { get; set; }
        public decimal ExtraAmount { get; set; }
        // Paid once it is done, for its estimate plus phát sinh
        public bool Finished { get; set; }
        // The session's share of the plan and what the doctor did in it (procedure name, quantity x price); empty when no
        // procedure is recorded
        public List<CashierVisitServiceData> Items { get; set; } = new();
    }

    // A visit with services outside the plans (lượt lẻ); money is counted for the whole visit. A visit still going on
    // shows only when imaging was ordered in it (paid after the visit).
    public class CashierVisitData
    {
        // The visit is over (its booked services are on it); false while the patient is still being examined
        public bool Finished { get; set; } = true;
        // Id of the appointment
        public long Id { get; set; }
        public int PatientId { get; set; }
        public long AppointmentId { get; set; }
        // Clinic local time, yyyy-MM-ddTHH:mm
        public string StartAt { get; set; } = string.Empty;
        public long? InvoiceId { get; set; }
        // Imaging was ordered in the visit (a visit still going on without it waits for the exam fee)
        public bool HasImaging { get; set; }
        // What the visit costs: final amount of its invoice, or the sum of its services when it has none yet
        public decimal Amount { get; set; }
        public List<CashierVisitServiceData> Services { get; set; } = new();
    }

    public class CashierVisitServiceData
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public decimal Amount { get; set; }
    }

    public class CashierReceiptData
    {
        // ReceiptCode, or P{paymentId} for a payment recorded on its own
        public string Id { get; set; } = string.Empty;
        public int PatientId { get; set; }
        public string Method { get; set; } = string.Empty;
        // CONFIRMED | PENDING | FAILED | VOIDED | REFUNDED
        public string Status { get; set; } = string.Empty;
        public string? Ref { get; set; }
        public string? Note { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public string? ReceivedBy { get; set; }
        public string? ConfirmedBy { get; set; }
        public DateTimeOffset? ConfirmedAt { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public string? ConfirmedByUserId { get; set; }
        public List<CashierReceiptLineData> Lines { get; set; } = new();
        // Why it was rejected or voided, who voided it and when
        public string? Reason { get; set; }
        public string? VoidedBy { get; set; }
        public DateTimeOffset? VoidedAt { get; set; }
        // Reported to the manager (shift already closed)
        public string? Report { get; set; }
        public DateTimeOffset? ReportedAt { get; set; }
    }

    // One row of "Quản lý phiếu thu": the receipt with its patient, what each line pays, and what the user may do now
    public class CashierReceiptListItem : CashierReceiptData
    {
        public string PatientCode { get; set; } = string.Empty;
        public string PatientName { get; set; } = string.Empty;
        public decimal Total { get; set; }
        public List<string> Items { get; set; } = new();
        // The shift of whoever took the money is still open: the receptionist may undo it; otherwise only report it
        public bool ShiftOpen { get; set; }
    }

    public class CashierReceiptQuery
    {
        public DateOnly? Date { get; set; }
        // A receipt status, or REPORTED (confirmed receipts reported to the manager)
        public string? Status { get; set; }
        public string? Search { get; set; }
        // Tất cả các ngày: the receipts of every day (Date is ignored)
        public bool AllDays { get; set; }
        [Range(1, int.MaxValue)]
        public int? Page { get; set; }
        [Range(1, CashierConstants.ReceiptPage.Max)]
        public int? PageSize { get; set; }
    }

    // Quản lý phiếu thu
    public class CashierReceiptListResponse
    {
        // One page: transfers waiting to be confirmed first, then the newest
        public List<CashierReceiptListItem> Items { get; set; } = new();
        // Receipts matching the search and status, on every page
        public int TotalCount { get; set; }
        // One day: what that day took, whatever the search and status filter (null for Tất cả các ngày)
        public CashierReceiptDaySummary? Day { get; set; }
    }

    public class CashierReceiptDaySummary
    {
        public decimal ConfirmedTotal { get; set; }
        public int ConfirmedCount { get; set; }
        public decimal VoidedTotal { get; set; }
        public int VoidedCount { get; set; }
    }

    // One receipt found by Tất cả các ngày, before its account is loaded
    public class CashierReceiptKey
    {
        public int PatientId { get; set; }
        public string ReceiptId { get; set; } = string.Empty;
    }

    // One page of receipt keys and how many match in all
    public class CashierReceiptKeyPage
    {
        public List<CashierReceiptKey> Keys { get; set; } = new();
        public int Total { get; set; }
    }

    // Body of reject / void / report
    public class CashierReceiptReasonRequest
    {
        [Required]
        [MaxLength(500)]
        public string Reason { get; set; } = string.Empty;
    }

    // Body of a confirmation by hand: the bank transaction code read on the statement
    public class CashierConfirmReceiptRequest
    {
        [Required]
        [MaxLength(100)]
        public string TransactionReference { get; set; } = string.Empty;
    }

    public class CashierReceiptLineData
    {
        public long PaymentId { get; set; }
        public string Kind { get; set; } = string.Empty;
        public long? PlanId { get; set; }
        public long? PeriodId { get; set; }
        public long? VisitId { get; set; }
        public decimal Amount { get; set; }
        // The items this line pays (ids of invoice lines or procedures); empty for a line paid by amount only
        public List<long> ItemIds { get; set; } = new();
        // What the patient paid for with this line, one row per item with its own amount (ReceiptBreakdown): the invoice
        // lines of the visit, or the procedures of the session
        public List<CashierReceiptItemData> Items { get; set; } = new();
        // The line pays only part of the items: their amounts are the full prices and Amount is what was taken this time
        public bool Partial { get; set; }
    }

    public class CashierReceiptItemData
    {
        public string Name { get; set; } = string.Empty;
        public decimal Amount { get; set; }
    }

    // GET /api/cashier/patients/{id}/account: everything of one patient, the FE works the numbers out with utils/cashier.js
    public class CashierAccountResponse
    {
        public CashierPatientInfo Patient { get; set; } = new();
        public List<CashierPlanData> Plans { get; set; } = new();
        public List<CashierVisitData> Visits { get; set; } = new();
        public List<CashierReceiptData> Receipts { get; set; } = new();
    }

    // ---------- Worked out (CashierCalculator) ----------

    // One row of Danh sách Thanh toán
    public class CashierPatientSummaryResponse
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Phone { get; set; }
        // Còn nợ (confirmed money only)
        public decimal Owed { get; set; }
        // Most that may still be collected (confirmed + pending money counted)
        public decimal OwedHeld { get; set; }
        public decimal Pending { get; set; }
        public decimal Refundable { get; set; }
        public DateOnly? LastVisit { get; set; }
        // The same visit with its time, clinic local: yyyy-MM-ddTHH:mm (yyyy-MM-dd when its time is not known)
        public string? LastVisitAt { get; set; }
        public List<string> Statuses { get; set; } = new();
        public string Status { get; set; } = string.Empty;
        // What is still running or owed: plan names, then dates of visits with money left
        public List<CashierOpenItem> Open { get; set; } = new();
        // Cần thu ngay: a visit or session finished today with money left. These rows come first on Thanh toán.
        public bool Urgent { get; set; }
        public decimal UrgentAmount { get; set; }
        // Why: CashierConstants.UrgentReason values
        public List<string> UrgentReasons { get; set; } = new();
        // The lines to tick on Thu tiền, as its ?add= value ("visit:12,period:5")
        public string? UrgentAdd { get; set; }
    }

    // One row of Công nợ: the Thanh toán row plus since when the patient owes
    public class CashierDebtItemResponse : CashierPatientSummaryResponse
    {
        public DateOnly? OwedSince { get; set; }
        public int? DebtDays { get; set; }
    }

    public class CashierDebtListResponse : PagedResult<CashierDebtItemResponse>
    {
        // Sum of Owed over every row that matches the search and age filter, not only this page
        public decimal TotalOwed { get; set; }
    }

    public class CashierOpenItem
    {
        // plan | visit
        public string Kind { get; set; } = string.Empty;
        public string? Label { get; set; }
        public DateOnly? Date { get; set; }
    }

    public class CashierPatientOption
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Phone { get; set; }
    }
}
