using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    /// <summary>
    /// Service xử lý thông tin tài chính chỉ đọc cho bệnh nhân.
    /// Tính toán các khoản "Đến hạn" (Due) dựa trên công việc đã thực hiện,
    /// và "Dự kiến" (Planned) cho các giai đoạn điều trị chưa thực hiện nhằm minh bạch công nợ.
    /// </summary>
    public class PatientBillingService : IPatientBillingService
    {
        public const string ModeOnce = "ONCE";
        public const string ModeStep = "STEP";

        public const string StepDone = "DONE";
        public const string StepInProgress = "IN_PROGRESS";
        public const string StepNotStarted = "NOT_STARTED";

        private static readonly string[] ShownPaymentStatuses = { PaymentConstants.Confirmed, PaymentConstants.Refunded };

        private readonly IInvoiceRepository _invoiceRepository;
        private readonly IPatientRepository _patientRepository;
        private readonly ICashierRepository? _cashierRepository;

        public PatientBillingService(IInvoiceRepository invoiceRepository, IPatientRepository patientRepository,
            ICashierRepository? cashierRepository = null)
        {
            _invoiceRepository = invoiceRepository;
            _patientRepository = patientRepository;
            _cashierRepository = cashierRepository;
        }

        // A plan invoice's money as the cashier works it out: owed now, and the planned cost of sessions not done yet
        private sealed record PlanMoney(decimal Due, decimal NotIncurred);

        /// <summary>
        /// Lấy danh sách tài khoản công nợ của bệnh nhân theo mã tài khoản người dùng.
        /// </summary>
        public async Task<List<PatientPaymentAccountResponse>> GetMyAccountsAsync(string userId, CancellationToken cancellationToken = default)
        {
            var (patientId, invoices) = await LoadAsync(userId, cancellationToken);
            var money = await PlanMoneyAsync(patientId, cancellationToken);
            return invoices.Select(invoice => ToAccount(invoice, money.GetValueOrDefault(invoice.Id))).ToList();
        }

        /// <summary>
        /// Lấy danh sách chi tiết các hóa đơn và lịch sử thanh toán của bệnh nhân.
        /// </summary>
        public async Task<List<PatientInvoiceDetailResponse>> GetMyInvoiceDetailsAsync(string userId, CancellationToken cancellationToken = default)
        {
            var (patientId, invoices) = await LoadAsync(userId, cancellationToken);
            var money = await PlanMoneyAsync(patientId, cancellationToken);
            return invoices.Select(invoice => ToDetail(invoice, money.GetValueOrDefault(invoice.Id))).ToList();
        }

        /// <summary>
        /// Tải toàn bộ danh sách hóa đơn khả dụng của bệnh nhân từ cơ sở dữ liệu.
        /// </summary>
        private async Task<(int PatientId, IReadOnlyList<Invoice> Invoices)> LoadAsync(string userId, CancellationToken cancellationToken)
        {
            var patient = await _patientRepository.GetByUserIdAsync(userId);
            ConditionGuard.Ensure<NotFoundException>(patient != null, ErrorConstants.InvoiceMessage.PatientNotFound);
            return (patient!.Id, await _invoiceRepository.GetPatientBillingAsync(patient.Id, cancellationToken));
        }

        // The same session-by-session sums as Thu tiền (CashierCalculator), by plan invoice. Empty when the cashier data
        // is not available: the invoice-level sums below are used then
        private async Task<Dictionary<long, PlanMoney>> PlanMoneyAsync(int patientId, CancellationToken cancellationToken)
        {
            var result = new Dictionary<long, PlanMoney>();
            if (_cashierRepository == null)
            {
                return result;
            }

            var patient = await _cashierRepository.GetPatientAsync(patientId, cancellationToken);
            if (patient == null)
            {
                return result;
            }

            var account = (await _cashierRepository.GetAccountsAsync(new[] { patient }, cancellationToken)).FirstOrDefault();
            if (account == null)
            {
                return result;
            }

            var lines = CashierCalculator.LinesOf(account.Receipts);
            foreach (var plan in account.Plans.Where(p => p.InvoiceId.HasValue))
            {
                var view = CashierCalculator.ComputePlan(plan, lines);
                var notIncurred = view.Periods.Where(p => p.Ahead).Sum(p => p.Period.PlanAmount + p.Period.ExtraAmount);
                var before = result.GetValueOrDefault(plan.InvoiceId!.Value) ?? new PlanMoney(0m, 0m);
                result[plan.InvoiceId.Value] = new PlanMoney(before.Due + view.CurrentDue, before.NotIncurred + notIncurred);
            }
            return result;
        }

        // Owed now on a plan invoice: the cashier's sum when known, else the cost of the done sessions less what was paid
        private static decimal PlanDue(Invoice invoice, PlanMoney? money, decimal remaining)
        {
            if (money != null)
            {
                return Math.Min(money.Due, remaining);
            }

            var doneCost = invoice.TreatmentPlan!.Stages
                .Where(stage => stage.StageStatus == TreatmentPlanConstants.StageStatus.Completed)
                .Sum(StageCost);
            return Math.Clamp(doneCost - invoice.PaidAmount, 0m, remaining);
        }

        // A refunded invoice is closed: the refund settles it, nothing more is collected (as in PaymentService / debts)
        private static bool IsRefunded(Invoice invoice) =>
            invoice.PaymentStatus == InvoiceConstants.Refunded || invoice.PaymentStatus == InvoiceConstants.PartiallyRefunded;

        private static decimal Remaining(Invoice invoice) =>
            IsRefunded(invoice) ? 0m : Math.Max(0m, invoice.FinalAmount - invoice.PaidAmount);

        private static PatientPaymentAccountResponse ToAccount(Invoice invoice, PlanMoney? money)
        {
            var remaining = Remaining(invoice);
            var plan = invoice.TreatmentPlan;
            var account = new PatientPaymentAccountResponse
            {
                Key = $"invoice-{invoice.Id}",
                InvoiceId = invoice.Id,
                InvoiceNumber = invoice.InvoiceNumber,
                Name = plan?.PlanName is { Length: > 0 } planName ? planName : ServiceNames(invoice),
                DoctorName = invoice.Appointment?.Doctor?.FullName ?? plan?.CreatedByDoctor?.FullName,
                StartedOn = invoice.Appointment?.AppointmentDate ?? DateOnly.FromDateTime(ClinicClock.ToClinicTime(invoice.CreatedAt)),
                FinalAmount = invoice.FinalAmount,
                PaidAmount = invoice.PaidAmount,
                Payments = ToPayments(invoice),
                Refunds = ToRefunds(invoice)
            };

            if (plan != null)
            {
                var stages = plan.Stages
                    .Where(stage => stage.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled)
                    .OrderBy(stage => stage.StageNumber)
                    .ToList();
                account.PaymentMode = ModeStep;
                account.DueAmount = PlanDue(invoice, money, remaining);
                account.Steps = stages.Select(stage => new PatientPaymentStepResponse
                {
                    Number = stage.StageNumber,
                    Name = stage.StageName ?? stage.Service?.ServiceName ?? string.Empty,
                    Amount = StageCost(stage),
                    Status = StageStatus(stage),
                    Date = stage.ActualDate ?? stage.ScheduledDate
                }).ToList();
            }
            else
            {
                account.PaymentMode = ModeOnce;
                account.DueAmount = remaining;
                account.Steps = invoice.Items
                    .OrderBy(item => item.SortOrder)
                    .Select((item, index) => new PatientPaymentStepResponse { Number = index + 1, Name = item.ServiceName, Amount = item.Amount })
                    .ToList();
            }

            account.PlannedAmount = remaining - account.DueAmount;
            return account;
        }

        private static PatientInvoiceDetailResponse ToDetail(Invoice invoice, PlanMoney? money)
        {
            var examination = invoice.Appointment?.Examination;
            var remaining = Remaining(invoice);
            var isPlan = invoice.TreatmentPlan != null;
            return new PatientInvoiceDetailResponse
            {
                Id = invoice.Id,
                InvoiceNumber = invoice.InvoiceNumber,
                CreatedAt = invoice.CreatedAt,
                PaymentStatus = invoice.PaymentStatus,
                TotalAmount = invoice.TotalAmount,
                DiscountAmount = invoice.DiscountAmount,
                FinalAmount = invoice.FinalAmount,
                PaidAmount = invoice.PaidAmount,
                RemainingAmount = remaining,
                DueAmount = isPlan ? PlanDue(invoice, money, remaining) : remaining,
                // A refunded invoice is closed: nothing more is planned on it
                NotIncurredAmount = isPlan && !IsRefunded(invoice) ? money?.NotIncurred ?? 0m : 0m,
                AppointmentId = invoice.AppointmentId,
                VisitDate = invoice.Appointment?.AppointmentDate,
                DoctorName = invoice.Appointment?.Doctor?.FullName ?? invoice.TreatmentPlan?.CreatedByDoctor?.FullName,
                ChiefComplaint = examination?.ChiefComplaint,
                Diagnoses = examination?.Diagnoses
                    .OrderByDescending(diagnosis => diagnosis.IsPrimary)
                    .Select(diagnosis => diagnosis.DiagnosisName)
                    .ToList() ?? new List<string>(),
                FollowUpDate = examination?.FollowUpDate,
                FollowUpNotes = examination?.FollowUpNotes,
                TreatmentPlanId = invoice.TreatmentPlanId,
                TreatmentPlanName = invoice.TreatmentPlan?.PlanName,
                Items = invoice.Items
                    .OrderBy(item => item.SortOrder)
                    .Select(item => new PatientInvoiceLineResponse
                    {
                        ServiceName = item.ServiceName,
                        Description = item.Description,
                        UnitPrice = item.UnitPrice,
                        Quantity = item.Quantity,
                        Amount = item.Amount,
                        StageName = item.TreatmentPlanStage?.StageName,
                        TreatmentPlanStageId = item.TreatmentPlanStageId
                    }).ToList(),
                Payments = ToPayments(invoice),
                Refunds = ToRefunds(invoice)
            };
        }


        private static decimal StageCost(TreatmentPlanStage stage) => stage.ActualCost ?? stage.EstimatedCost;

        private static string StageStatus(TreatmentPlanStage stage) => stage.StageStatus switch
        {
            TreatmentPlanConstants.StageStatus.Completed => StepDone,
            TreatmentPlanConstants.StageStatus.InProgress => StepInProgress,
            _ => StepNotStarted
        };

        private static string ServiceNames(Invoice invoice) =>
            string.Join(", ", invoice.Items.OrderBy(item => item.SortOrder).Select(item => item.ServiceName).Distinct());

        private static List<PatientPaymentRecordResponse> ToPayments(Invoice invoice) =>
            invoice.Payments
                .Where(payment => ShownPaymentStatuses.Contains(payment.PaymentStatus))
                .OrderByDescending(payment => payment.PaidAt ?? payment.CreatedAt)
                .Select(payment => new PatientPaymentRecordResponse
                {
                    Id = payment.Id,
                    Amount = payment.Amount,
                    PaymentMethod = payment.PaymentMethod,
                    PaymentStatus = payment.PaymentStatus,
                    PaidAt = payment.PaidAt ?? payment.CreatedAt,
                    ReceiptCode = payment.ReceiptCode
                }).ToList();

        private static List<PatientRefundRequestResponse> ToRefunds(Invoice invoice) =>
            invoice.RefundAdjustmentRequests
                .Where(request => request.RequestType == PaymentConstants.RefundRequestType.Refund)
                .OrderByDescending(request => request.CreatedAt)
                .Select(request => new PatientRefundRequestResponse
                {
                    Id = request.Id,
                    Amount = request.Amount,
                    Reason = request.Reason,
                    Status = request.Status,
                    RejectionReason = request.RejectionReason,
                    CreatedAt = request.CreatedAt,
                    ProcessedAt = request.ProcessedAt
                }).ToList();
    }
}
