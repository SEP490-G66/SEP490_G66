using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    // Cashier pages (plan bản 4 of the FE). Each receipt line is one Payment on the invoice of its plan or visit;
    // lines of one receipt share Payment.ReceiptCode. Money rules: CashierCalculator (same as utils/cashier.js).
    public class CashierService : ICashierService
    {
        private readonly ICashierRepository _cashierRepository;
        private readonly ICashSessionRepository _cashSessionRepository;
        private readonly IAuditLogService _auditLogService;
        private readonly INotificationService? _notifications;

        public CashierService(
            ICashierRepository cashierRepository,
            ICashSessionRepository cashSessionRepository,
            IAuditLogService auditLogService,
            INotificationService? notifications = null)
        {
            _cashierRepository = cashierRepository;
            _cashSessionRepository = cashSessionRepository;
            _auditLogService = auditLogService;
            _notifications = notifications;
        }

        // ---------- Reads ----------

        public async Task<PagedResult<CashierPatientSummaryResponse>> GetPatientsAsync(
            CashierPatientQuery query,
            CancellationToken cancellationToken = default)
        {
            var search = Clean(query.SearchKeyword);
            var status = Clean(query.Status)?.ToUpperInvariant();
            ConditionGuard.ThrowIf(status != null && !CashierConstants.PatientStatus.All.Contains(status), ErrorConstants.CashierMessage.KindInvalid);

            // A day picked: work out only the patients seen that day, not every account of the clinic
            var patients = (await _cashierRepository.GetCandidatePatientsAsync(cancellationToken, query.Date))
                .Where(p => MatchesSearch(p, search))
                .ToList();
            var accounts = await _cashierRepository.GetAccountsAsync(patients, cancellationToken);
            var today = DateOnly.FromDateTime(ClinicClock.Today);

            // Patients with a session or visit on the day picked (the FE always sends one, today by default), a typed
            // search within that day; earlier money is looked up in Hóa đơn and what was not paid goes to Công nợ.
            // Cần thu ngay rows come first
            var rows = accounts
                .Select(a =>
                {
                    var view = CashierCalculator.ComputePatient(a, today);
                    return (Account: a, View: view, Urgent: CashierCalculator.Urgent(view, today));
                })
                .Where(x => !query.Date.HasValue || x.View.Dates.Contains(query.Date.Value))
                .Where(x => status == null || x.View.Statuses.Contains(status))
                .Select(x =>
                {
                    var summary = CashierCalculator.ToSummary(x.Account.Patient, x.View);
                    if (x.Urgent != null)
                    {
                        summary.Urgent = true;
                        summary.UrgentAmount = x.Urgent.Amount;
                        summary.UrgentReasons = x.Urgent.Reasons.ToList();
                        summary.UrgentAdd = string.Join(",", x.Urgent.Keys);
                    }
                    return summary;
                })
                .OrderBy(r => r.Urgent ? 0 : 1)
                .ToList();

            var items = rows
                .Skip((query.PageNumber - 1) * query.PageSize)
                .Take(query.PageSize)
                .ToList();
            return new PagedResult<CashierPatientSummaryResponse>(items, rows.Count, query.PageNumber, query.PageSize);
        }

        // Công nợ: patients still owing confirmed money (the Còn phải thu of Thanh toán), oldest debt first
        public async Task<CashierDebtListResponse> GetDebtsAsync(
            CashierDebtQuery query,
            CancellationToken cancellationToken = default)
        {
            var search = Clean(query.SearchKeyword);
            var age = Clean(query.Age)?.ToLowerInvariant();
            ConditionGuard.ThrowIf(age != null && !CashierConstants.DebtAge.All.Contains(age), ErrorConstants.CashierMessage.DebtAgeInvalid);
            ConditionGuard.ThrowIf(
                query.FromDate.HasValue && query.ToDate.HasValue && query.FromDate > query.ToDate,
                ErrorConstants.CashierMessage.DebtDateRangeInvalid);
            var dated = query.FromDate.HasValue || query.ToDate.HasValue;

            var patients = (await _cashierRepository.GetCandidatePatientsAsync(cancellationToken))
                .Where(p => MatchesSearch(p, search))
                .ToList();
            var accounts = await _cashierRepository.GetAccountsAsync(patients, cancellationToken);
            var today = DateOnly.FromDateTime(ClinicClock.Today);

            var rows = accounts
                .Select(a => CashierCalculator.ToDebtItem(a.Patient, CashierCalculator.ComputePatient(a, today), today))
                .Where(r => r.Owed > 0)
                .Where(r => age == null || (r.DebtDays.HasValue && InAge(r.DebtDays.Value, age)))
                .Where(r => !dated || (r.OwedSince.HasValue
                    && (!query.FromDate.HasValue || r.OwedSince >= query.FromDate)
                    && (!query.ToDate.HasValue || r.OwedSince <= query.ToDate)))
                .OrderBy(r => r.OwedSince.HasValue ? 0 : 1)
                .ThenBy(r => r.OwedSince)
                .ThenBy(r => r.Name)
                .ToList();

            return new CashierDebtListResponse
            {
                Items = rows.Skip((query.PageNumber - 1) * query.PageSize).Take(query.PageSize).ToList(),
                TotalCount = rows.Count,
                PageNumber = query.PageNumber,
                PageSize = query.PageSize,
                TotalOwed = rows.Sum(r => r.Owed)
            };
        }

        private static bool InAge(int days, string age) => age switch
        {
            CashierConstants.DebtAge.Under7 => days < 7,
            CashierConstants.DebtAge.From7To30 => days >= 7 && days <= 30,
            _ => days > 30
        };

        public async Task<CashierAccountResponse> GetAccountAsync(int patientId, CancellationToken cancellationToken = default)
        {
            var patient = await _cashierRepository.GetPatientAsync(patientId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(patient != null, ErrorConstants.CashierMessage.PatientNotFound);
            return await LoadAccountAsync(patient!, cancellationToken);
        }

        // "Nhắc thanh toán" on Công nợ: an in-app notice with what is still owed, to the patient's account (or the account
        // holder of a family member). A patient without an account gets nothing, and the desk is told so to call them.
        public async Task<CashierDebtReminderResponse> RemindDebtAsync(int patientId, string userId, CancellationToken cancellationToken = default)
        {
            var patient = await _cashierRepository.GetPatientAsync(patientId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(patient != null, ErrorConstants.CashierMessage.PatientNotFound);
            var account = await LoadAccountAsync(patient!, cancellationToken);
            var owed = CashierCalculator.ComputePatient(account, DateOnly.FromDateTime(ClinicClock.Today)).Owed;
            ConditionGuard.Ensure(owed > 0, ErrorConstants.CashierMessage.NothingOwed);

            var sent = !string.IsNullOrEmpty(patient!.NotifyUserId) && _notifications != null;
            if (sent)
            {
                var amount = string.Format(CultureInfo.GetCultureInfo("vi-VN"), "{0:N0} ₫", owed);
                await _notifications!.NotifyUsersAsync(new[] { patient.NotifyUserId },
                    new NotificationContent(NotificationConstants.Text.DebtReminderTitle,
                        string.Format(NotificationConstants.Text.DebtReminderMessage, amount)), cancellationToken);
            }

            await _auditLogService.LogAsync(AuditConstants.DebtReminded, AuditConstants.PatientDebtEntity, patientId.ToString(),
                newValues: new { PatientId = patientId, Owed = owed, Sent = sent, TriggeredBy = userId });
            return new CashierDebtReminderResponse { Owed = owed, Sent = sent };
        }

        public async Task<List<CashierPatientOption>> GetPatientOptionsAsync(string? search, CancellationToken cancellationToken = default)
        {
            var text = Clean(search);
            return (await _cashierRepository.GetCandidatePatientsAsync(cancellationToken))
                .Where(p => MatchesSearch(p, text))
                .Take(text == null ? int.MaxValue : CashierConstants.OptionListSize)
                .Select(p => new CashierPatientOption { Id = p.Id, Code = p.Code, Name = p.Name, Phone = p.Phone })
                .ToList();
        }

        // ---------- Writes ----------

        public async Task<CashierReceiptData> CreateReceiptAsync(
            CreateReceiptRequest request,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var paidInFull = new List<PaidInvoice>();
            var receipt = await SaveReceiptAsync(request, userId, paidInFull, cancellationToken);
            await NotifyPaidInFullAsync(paidInFull, cancellationToken);
            return receipt;
        }

        private Task<CashierReceiptData> SaveReceiptAsync(
            CreateReceiptRequest request,
            string userId,
            List<PaidInvoice> paidInFull,
            CancellationToken cancellationToken)
        {
            return _cashierRepository.ExecuteInTransactionAsync(async () =>
            {
                await EnsureOpenSessionAsync(userId, cancellationToken);
                _bookedItems.Clear();

                var patient = await _cashierRepository.GetPatientAsync(request.PatientId, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(patient != null, ErrorConstants.CashierMessage.PatientNotFound);
                // Another receipt for this patient being saved: wait for it, then check against what it took
                await _cashierRepository.LockPatientAccountAsync(patient!.Id, cancellationToken);
                var method = PaymentMethodHelper.Normalize(request.PaymentMethod);
                var lines = request.Lines ?? new List<CreateReceiptLineRequest>();

                // Same checks as the FE, on the data as it is now (pending transfers count against the ceiling)
                var account = await LoadAccountAsync(patient!, cancellationToken);
                var error = CashierCalculator.ReceiptError(account, lines) ?? CashierCalculator.ItemsError(account, lines);
                ConditionGuard.ThrowIf(error != null, error ?? string.Empty);

                var now = ClinicClock.UtcNow;
                var isCash = method == PaymentConstants.Cash;
                var code = await NewReceiptCodeAsync(cancellationToken);
                var reference = isCash ? null : NullIfEmpty(request.TransactionReference?.Trim());
                var notes = NullIfEmpty(request.Notes?.Trim());
                var invoices = new Dictionary<string, Invoice>();

                for (var index = 0; index < lines.Count; index++)
                {
                    var line = lines[index];
                    var kind = line.Kind.Trim().ToUpperInvariant();
                    var invoice = kind == CashierConstants.LineKind.VisitService
                        ? await GetVisitInvoiceAsync(invoices, patient!.Id, line.VisitId!.Value, userId, now, cancellationToken)
                        : await GetPlanInvoiceAsync(invoices, line.PlanId!.Value, userId, now, cancellationToken);

                    invoice.Payments.Add(new Payment
                    {
                        Invoice = invoice,
                        Amount = line.Amount,
                        PaymentMethod = method,
                        PaymentStatus = isCash ? PaymentConstants.Confirmed : PaymentConstants.Pending,
                        TreatmentPlanStageId = kind == CashierConstants.LineKind.Period ? line.PeriodId : null,
                        PaidItems = PaidItemsJson.Write(line.ItemIds),
                        ReceiptCode = code,
                        // The transaction reference is unique, so it goes on the first line of the receipt only
                        TransactionReference = index == 0 ? reference : null,
                        Notes = index == 0 ? notes : null,
                        CreatedByUserId = NullIfEmpty(userId),
                        CreatedAt = now,
                        PaidAt = isCash ? now : null,
                        ConfirmedByUserId = isCash ? NullIfEmpty(userId) : null
                    });
                }

                foreach (var invoice in invoices.Values)
                {
                    ConditionGuard.ThrowIf(InvoiceMoneyHelper.GetNetPaidAmount(invoice) > invoice.FinalAmount, ErrorConstants.CashierMessage.OverCeiling);
                    // Touching the invoice makes its RowVersion catch two receipts saved at the same time
                    InvoiceMoneyHelper.Recalculate(invoice);
                    invoice.UpdatedAt = now;
                }

                await _cashierRepository.SaveChangesAsync(cancellationToken);
                await ResolveBookedItemsAsync(invoices.Values.SelectMany(i => i.Payments).Where(p => p.ReceiptCode == code), cancellationToken);
                // Replaced, not added to: the execution strategy may run this block again
                paidInFull.Clear();
                paidInFull.AddRange(PaidInFull(invoices.Values.SelectMany(i => i.Payments).Where(p => p.ReceiptCode == code)));
                await SafeAuditAsync(AuditConstants.ReceiptRecorded, AuditConstants.ReceiptEntity, code,
                    new { patientId = patient!.Id, method, total = lines.Sum(l => l.Amount), lines = lines.Count, userId });

                return await LoadReceiptAsync(patient, code, cancellationToken);
            }, cancellationToken);
        }

        // Sửa phiếu: a transfer receipt still waiting for the money gets new items, amounts and method, and keeps its code (the
        // QR content). Same checks as a new receipt, its own old amounts no longer held. Switching to cash confirms it at once
        // for the receptionist editing it. The receipt lock makes the SePay matcher wait for the edit (and the reverse), so
        // a transfer that arrives afterwards is matched against the new total.
        public async Task<CashierReceiptData> UpdateReceiptAsync(
            int patientId,
            string receiptId,
            UpdateReceiptRequest request,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var paidInFull = new List<PaidInvoice>();
            var receipt = await _cashierRepository.ExecuteInTransactionAsync(async () =>
            {
                await EnsureOpenSessionAsync(userId, cancellationToken);
                _bookedItems.Clear();

                var patient = await _cashierRepository.GetPatientAsync(patientId, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(patient != null, ErrorConstants.CashierMessage.PatientNotFound);
                var id = receiptId?.Trim() ?? string.Empty;
                // The patient first, then the receipt (the SePay matcher takes the receipt only): no two waits in a circle
                await _cashierRepository.LockPatientAccountAsync(patient!.Id, cancellationToken);
                await _cashierRepository.LockReceiptAsync(id, cancellationToken);

                var payments = await _cashierRepository.GetTrackedReceiptPaymentsAsync(patientId, id, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(payments.Count > 0, ErrorConstants.CashierMessage.ReceiptNotFound);
                ConditionGuard.Ensure(
                    payments.All(p => p.ReceiptCode == id && p.PaymentStatus == PaymentConstants.Pending && p.PaymentMethod != PaymentConstants.Cash),
                    ErrorConstants.CashierMessage.ReceiptNotEditable);
                payments = payments.OrderBy(p => p.Id).ToList();

                var method = PaymentMethodHelper.Normalize(request.PaymentMethod);
                var lines = request.Lines ?? new List<CreateReceiptLineRequest>();

                // The receipt's own amounts are not held any more: only the other receipts count against the ceiling
                var account = await LoadAccountAsync(patient!, cancellationToken);
                account.Receipts.RemoveAll(r => r.Id == id);
                var error = CashierCalculator.ReceiptError(account, lines) ?? CashierCalculator.ItemsError(account, lines);
                ConditionGuard.ThrowIf(error != null, error ?? string.Empty);

                var oldValues = new
                {
                    method = payments[0].PaymentMethod,
                    total = payments.Sum(p => p.Amount),
                    lines = payments.Select(p => new { invoiceId = p.InvoiceId, periodId = p.TreatmentPlanStageId, amount = p.Amount }).ToList()
                };

                var now = ClinicClock.UtcNow;
                var isCash = method == PaymentConstants.Cash;
                var first = payments[0];
                var reference = isCash ? null : payments.Select(p => p.TransactionReference).FirstOrDefault(r => r != null);
                var notes = payments.Select(p => p.Notes).FirstOrDefault(n => n != null);
                // Cash goes into the drawer of the one editing; a transfer stays with the one who made the receipt
                var takenBy = isCash ? NullIfEmpty(userId) : first.CreatedByUserId;
                var touched = new HashSet<Invoice>(payments.Select(p => p.Invoice));
                var invoices = new Dictionary<string, Invoice>();

                // The rows of the receipt are reused in order; extra new lines are added, lines left over are removed
                for (var index = 0; index < lines.Count; index++)
                {
                    var line = lines[index];
                    var kind = line.Kind.Trim().ToUpperInvariant();
                    var invoice = kind == CashierConstants.LineKind.VisitService
                        ? await GetVisitInvoiceAsync(invoices, patient!.Id, line.VisitId!.Value, userId, now, cancellationToken)
                        : await GetPlanInvoiceAsync(invoices, line.PlanId!.Value, userId, now, cancellationToken);

                    Payment payment;
                    if (index < payments.Count)
                    {
                        payment = payments[index];
                        if (!ReferenceEquals(payment.Invoice, invoice))
                        {
                            payment.Invoice.Payments.Remove(payment);
                            payment.Invoice = invoice;
                            invoice.Payments.Add(payment);
                        }
                    }
                    else
                    {
                        payment = new Payment { Invoice = invoice, ReceiptCode = id, CreatedAt = first.CreatedAt };
                        invoice.Payments.Add(payment);
                    }

                    payment.Amount = line.Amount;
                    payment.PaymentMethod = method;
                    payment.PaymentStatus = isCash ? PaymentConstants.Confirmed : PaymentConstants.Pending;
                    payment.TreatmentPlanStageId = kind == CashierConstants.LineKind.Period ? line.PeriodId : null;
                    payment.PaidItems = PaidItemsJson.Write(line.ItemIds);
                    payment.TransactionReference = index == 0 ? reference : null;
                    payment.Notes = index == 0 ? notes : null;
                    payment.CreatedByUserId = takenBy;
                    payment.PaidAt = isCash ? now : null;
                    payment.ConfirmedByUserId = isCash ? NullIfEmpty(userId) : null;
                    touched.Add(invoice);
                }

                foreach (var extra in payments.Skip(lines.Count))
                {
                    extra.Invoice.Payments.Remove(extra);
                    _cashierRepository.RemovePayment(extra);
                }

                foreach (var invoice in touched)
                {
                    ConditionGuard.ThrowIf(InvoiceMoneyHelper.GetNetPaidAmount(invoice) > invoice.FinalAmount, ErrorConstants.CashierMessage.OverCeiling);
                    // Touching every invoice the receipt was or is on makes its RowVersion catch anything saved meanwhile
                    InvoiceMoneyHelper.Recalculate(invoice);
                    invoice.UpdatedAt = now;
                }

                await _cashierRepository.SaveChangesAsync(cancellationToken);
                await ResolveBookedItemsAsync(touched.SelectMany(i => i.Payments).Where(p => p.ReceiptCode == id), cancellationToken);
                paidInFull.Clear();
                if (isCash)
                {
                    paidInFull.AddRange(PaidInFull(touched.SelectMany(i => i.Payments).Where(p => p.ReceiptCode == id)));
                }
                await SafeAuditAsync(AuditConstants.ReceiptEdited, AuditConstants.ReceiptEntity, id, oldValues,
                    new
                    {
                        patientId,
                        method,
                        total = lines.Sum(l => l.Amount),
                        lines = lines.Select(l => new { kind = l.Kind, planId = l.PlanId, periodId = l.PeriodId, visitId = l.VisitId, amount = l.Amount }).ToList(),
                        status = isCash ? PaymentConstants.Confirmed : PaymentConstants.Pending,
                        userId
                    });

                return await LoadReceiptAsync(patient!, id, cancellationToken);
            }, cancellationToken);
            await NotifyPaidInFullAsync(paidInFull, cancellationToken);
            return receipt;
        }

        // Confirming by hand is the fallback when the bank gateway did not report the transfer: the receptionist reads the
        // transaction code on the bank statement, and a code already on a receipt cannot be used again (BR-TT-07a)
        public async Task<CashierReceiptData> ConfirmReceiptAsync(int patientId, string receiptId, string userId, string? transactionReference, CancellationToken cancellationToken = default)
        {
            var reference = transactionReference?.Trim() ?? string.Empty;
            ConditionGuard.Ensure(reference.Length > 0, ErrorConstants.CashierMessage.ReferenceRequired);
            ConditionGuard.ThrowIf(await _cashierRepository.TransactionReferenceExistsAsync(reference, cancellationToken), ErrorConstants.CashierMessage.ReferenceUsed);
            var paidInFull = new List<PaidInvoice>();
            var receipt = await DecideReceiptAsync(patientId, receiptId, userId, confirm: true, reference, cancellationToken, paidInFull);
            await NotifyPaidInFullAsync(paidInFull, cancellationToken);
            return receipt;
        }

        // BR-TT-08: a rejected transfer keeps why
        public Task<CashierReceiptData> RejectReceiptAsync(int patientId, string receiptId, string userId, string? reason, CancellationToken cancellationToken = default)
        {
            var why = reason?.Trim() ?? string.Empty;
            ConditionGuard.Ensure(why.Length > 0, ErrorConstants.CashierMessage.ReasonRequired);
            return DecideReceiptAsync(patientId, receiptId, userId, confirm: false, why, cancellationToken);
        }

        // A pending transfer / QR receipt: the money arrived (CONFIRMED, counted in the confirmer's cash session) or not (FAILED).
        // note = the bank transaction code when confirmed, the reason when rejected.
        private Task<CashierReceiptData> DecideReceiptAsync(int patientId, string receiptId, string userId, bool confirm, string note, CancellationToken cancellationToken,
            List<PaidInvoice>? paidInFull = null)
        {
            return _cashierRepository.ExecuteInTransactionAsync(async () =>
            {
                await EnsureOpenSessionAsync(userId, cancellationToken);

                var patient = await _cashierRepository.GetPatientAsync(patientId, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(patient != null, ErrorConstants.CashierMessage.PatientNotFound);

                var id = receiptId?.Trim() ?? string.Empty;
                // Same lock as Sửa phiếu and the SePay matcher
                await _cashierRepository.LockReceiptAsync(id, cancellationToken);
                var payments = await _cashierRepository.GetTrackedReceiptPaymentsAsync(patientId, id, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(payments.Count > 0, ErrorConstants.CashierMessage.ReceiptNotFound);
                ConditionGuard.Ensure(payments.All(p => p.PaymentStatus == PaymentConstants.Pending), ErrorConstants.CashierMessage.ReceiptNotPending);

                var now = ClinicClock.UtcNow;
                foreach (var payment in payments)
                {
                    if (confirm)
                    {
                        payment.PaymentStatus = PaymentConstants.Confirmed;
                        payment.PaidAt = now;
                        payment.ConfirmedByUserId = NullIfEmpty(userId);
                    }
                    else
                    {
                        payment.PaymentStatus = PaymentConstants.Failed;
                        payment.StatusReason = note;
                    }
                }
                // The transaction reference is unique, so it goes on the first line only (it replaces what was typed when the receipt was made)
                if (confirm)
                {
                    payments[0].TransactionReference = note;
                }

                foreach (var invoice in payments.Select(p => p.Invoice).Distinct())
                {
                    if (confirm)
                    {
                        ConditionGuard.ThrowIf(InvoiceMoneyHelper.GetNetPaidAmount(invoice) > invoice.FinalAmount, ErrorConstants.CashierMessage.OverCeiling);
                    }
                    InvoiceMoneyHelper.Recalculate(invoice);
                    invoice.UpdatedAt = now;
                }

                await _cashierRepository.SaveChangesAsync(cancellationToken);
                if (confirm)
                {
                    paidInFull?.Clear();
                    paidInFull?.AddRange(PaidInFull(payments));
                }
                await SafeAuditAsync(confirm ? AuditConstants.ReceiptConfirmed : AuditConstants.ReceiptRejected, AuditConstants.ReceiptEntity, id,
                    new { patientId, total = payments.Sum(p => p.Amount), userId });

                return await LoadReceiptAsync(patient!, id, cancellationToken);
            }, cancellationToken);
        }

        // ---------- Quản lý phiếu thu ----------

        // One page of the receipts made on one clinic day (default today) or on every day (Tất cả các ngày): transfers
        // waiting to be confirmed first, then the newest, with what each line pays and whether the shift that took the money
        // is still open. The search finds a patient (name, code, phone) or a receipt code.
        public async Task<CashierReceiptListResponse> GetReceiptsAsync(CashierReceiptQuery query, CancellationToken cancellationToken = default)
        {
            var status = Clean(query.Status)?.ToUpperInvariant();
            ConditionGuard.ThrowIf(status != null && status != CashierConstants.ReceiptStatus.Reported && !CashierConstants.ReceiptStatus.All.Contains(status),
                ErrorConstants.CashierMessage.StatusInvalid);
            var search = Clean(query.Search);
            var size = Math.Clamp(query.PageSize ?? CashierConstants.ReceiptPage.Default, 1, CashierConstants.ReceiptPage.Max);
            var skip = (Math.Max(1, query.Page ?? 1) - 1) * size;

            return query.AllDays
                ? await GetRecentReceiptsAsync(status, search, skip, size, cancellationToken)
                : await GetDayReceiptsAsync(query.Date ?? ClinicClock.TodayDate, status, search, skip, size, cancellationToken);
        }

        private async Task<CashierReceiptListResponse> GetDayReceiptsAsync(DateOnly day, string? status, string? search, int skip, int take,
            CancellationToken cancellationToken)
        {
            var from = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), ClinicClock.TimeZone), TimeSpan.Zero);
            var to = from.AddDays(1);

            // Every patient paid that day is kept: a receipt code typed in the search matches none of them by name, and
            // the day summary counts them all
            var patientIds = await _cashierRepository.GetPatientIdsWithPaymentsAsync(from, to, cancellationToken);
            var patients = await GetPatientsByIdAsync(patientIds, cancellationToken);
            var found = patients.Where(p => MatchesSearch(p, search)).Select(p => p.Id).ToHashSet();

            var receipts = await ToListItemsAsync(patients, r => r.CreatedAt >= from && r.CreatedAt < to, cancellationToken);
            var confirmed = receipts.Where(r => r.Status == CashierConstants.ReceiptStatus.Confirmed).ToList();
            var voided = receipts.Where(r => r.Status == CashierConstants.ReceiptStatus.Voided).ToList();
            var matching = receipts
                .Where(r => HasStatus(r, status))
                .Where(r => search == null || found.Contains(r.PatientId) || r.Id.Contains(search, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(r => r.Status == CashierConstants.ReceiptStatus.Pending)
                .ThenByDescending(r => r.CreatedAt)
                .ToList();

            return new CashierReceiptListResponse
            {
                Items = matching.Skip(skip).Take(take).ToList(),
                TotalCount = matching.Count,
                Day = new CashierReceiptDaySummary
                {
                    ConfirmedTotal = confirmed.Sum(r => r.Total),
                    ConfirmedCount = confirmed.Count,
                    VoidedTotal = voided.Sum(r => r.Total),
                    VoidedCount = voided.Count
                }
            };
        }

        // Tất cả các ngày: the database picks one page of the receipts that match and counts them all, then only those
        // patients' accounts are worked out
        private async Task<CashierReceiptListResponse> GetRecentReceiptsAsync(string? status, string? search, int skip, int take, CancellationToken cancellationToken)
        {
            List<int>? searchedPatients = null;
            if (search != null)
            {
                searchedPatients = (await _cashierRepository.GetCandidatePatientsAsync(cancellationToken))
                    .Where(p => MatchesSearch(p, search))
                    .Select(p => p.Id)
                    .ToList();
            }
            var paymentStatuses = status switch
            {
                null => null,
                CashierConstants.ReceiptStatus.Confirmed or CashierConstants.ReceiptStatus.Reported => new[] { PaymentConstants.Confirmed },
                CashierConstants.ReceiptStatus.Pending => new[] { PaymentConstants.Pending },
                CashierConstants.ReceiptStatus.Voided => new[] { PaymentConstants.Voided },
                CashierConstants.ReceiptStatus.Refunded => new[] { PaymentConstants.Refunded },
                _ => new[] { PaymentConstants.Failed }
            };

            var found = await _cashierRepository.GetRecentReceiptKeysAsync(searchedPatients, search, paymentStatuses,
                status == CashierConstants.ReceiptStatus.Reported, skip, take, cancellationToken);
            // Keep the order the database chose
            var order = found.Keys.Select((k, i) => (Key: (k.PatientId, k.ReceiptId), i)).ToDictionary(x => x.Key, x => x.i);
            var patients = await GetPatientsByIdAsync(found.Keys.Select(k => k.PatientId).Distinct(), cancellationToken);
            var receipts = await ToListItemsAsync(patients, _ => true, cancellationToken);

            return new CashierReceiptListResponse
            {
                Items = receipts
                    .Where(r => order.ContainsKey((r.PatientId, r.Id)) && HasStatus(r, status))
                    .OrderBy(r => order[(r.PatientId, r.Id)])
                    .ToList(),
                TotalCount = found.Total
            };
        }

        private async Task<List<CashierPatientInfo>> GetPatientsByIdAsync(IEnumerable<int> patientIds, CancellationToken cancellationToken)
        {
            var patients = new List<CashierPatientInfo>();
            foreach (var id in patientIds)
            {
                var patient = await _cashierRepository.GetPatientAsync(id, cancellationToken);
                if (patient != null)
                {
                    patients.Add(patient);
                }
            }
            return patients;
        }

        // The receipts of these patients that pass the filter, as list rows, newest first
        private async Task<List<CashierReceiptListItem>> ToListItemsAsync(List<CashierPatientInfo> patients, Func<CashierReceiptData, bool> keep, CancellationToken cancellationToken)
        {
            var accounts = await _cashierRepository.GetAccountsAsync(patients, cancellationToken);
            var sessions = await _cashierRepository.GetOpenSessionStartsAsync(cancellationToken);

            return accounts
                .SelectMany(account => account.Receipts
                    .Where(keep)
                    .Select(r => ToListItem(account, r, sessions)))
                .OrderByDescending(r => r.CreatedAt)
                .ToList();
        }

        // REPORTED: confirmed receipts reported to the manager
        private static bool HasStatus(CashierReceiptListItem receipt, string? status) =>
            status == null
            || (status == CashierConstants.ReceiptStatus.Reported
                ? receipt.Report != null && receipt.Status == CashierConstants.ReceiptStatus.Confirmed
                : receipt.Status == status);

        // BR-TT-09: Hoàn tác phiếu thu. A receipt taken by mistake (wrong patient, wrong amount) is undone by the receptionist
        // who took it, while that cash shift is still open; the receptionist then issues it again. It only corrects what was
        // recorded: no money is paid back, the payment option stays as it is. Payments keep the VOIDED status.
        public Task<CashierReceiptData> UndoReceiptAsync(int patientId, string receiptId, string userId, string? reason, CancellationToken cancellationToken = default)
        {
            var why = reason?.Trim() ?? string.Empty;
            ConditionGuard.Ensure(why.Length > 0, ErrorConstants.CashierMessage.ReasonRequired);

            return _cashierRepository.ExecuteInTransactionAsync(async () =>
            {
                await EnsureOpenSessionAsync(userId, cancellationToken);

                var patient = await _cashierRepository.GetPatientAsync(patientId, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(patient != null, ErrorConstants.CashierMessage.PatientNotFound);
                var id = receiptId?.Trim() ?? string.Empty;
                var payments = await _cashierRepository.GetTrackedReceiptPaymentsAsync(patientId, id, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(payments.Count > 0, ErrorConstants.CashierMessage.ReceiptNotFound);
                ConditionGuard.Ensure(payments.All(p => p.PaymentStatus == PaymentConstants.Confirmed), ErrorConstants.CashierMessage.ReceiptNotVoidable);

                // The receipt belongs to the shift still open; and only the one who took it undoes it (the money is in their drawer)
                var sessions = await _cashierRepository.GetOpenSessionStartsAsync(cancellationToken);
                ConditionGuard.Ensure(ShiftOpen(payments[0].ConfirmedByUserId, payments[0].PaidAt, sessions), ErrorConstants.CashierMessage.ShiftClosed);
                ConditionGuard.Ensure(payments[0].ConfirmedByUserId == userId, ErrorConstants.CashierMessage.NotYourReceipt);

                var now = ClinicClock.UtcNow;
                foreach (var payment in payments)
                {
                    payment.PaymentStatus = PaymentConstants.Voided;
                    payment.StatusReason = why;
                    payment.VoidedByUserId = NullIfEmpty(userId);
                    payment.VoidedAt = now;
                }
                foreach (var invoice in payments.Select(p => p.Invoice).Distinct())
                {
                    InvoiceMoneyHelper.Recalculate(invoice);
                    invoice.UpdatedAt = now;
                }

                await _cashierRepository.SaveChangesAsync(cancellationToken);
                await SafeAuditAsync(AuditConstants.ReceiptVoided, AuditConstants.ReceiptEntity, id,
                    new { patientId, total = payments.Sum(p => p.Amount), reason = why, userId });
                if (_notifications != null)
                {
                    try
                    {
                        // No receipt code, patient or doctor in the text: the manager reads the details in Đối soát cuối ngày
                        await _notifications.NotifyRolesAsync(new[] { RoleConstants.ClinicManagerRole },
                            new NotificationContent(NotificationConstants.Text.ReceiptUndoneTitle,
                                string.Format(NotificationConstants.Text.ReceiptUndoneMessage, why),
                                NotificationConstants.Reference.Payment, id), userId, cancellationToken);
                    }
                    catch (Exception)
                    {
                        // A notification must never undo the undo
                    }
                }

                return await LoadReceiptAsync(patient!, id, cancellationToken);
            }, cancellationToken);
        }

        // BR-TT-13: once the shift is closed the receptionist cannot void it; they report it and the managers are notified
        public Task<CashierReceiptData> ReportReceiptAsync(int patientId, string receiptId, string userId, string? note, CancellationToken cancellationToken = default)
        {
            var text = note?.Trim() ?? string.Empty;
            ConditionGuard.Ensure(text.Length > 0, ErrorConstants.CashierMessage.ReasonRequired);

            return _cashierRepository.ExecuteInTransactionAsync(async () =>
            {
                var patient = await _cashierRepository.GetPatientAsync(patientId, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(patient != null, ErrorConstants.CashierMessage.PatientNotFound);
                var id = receiptId?.Trim() ?? string.Empty;
                var payments = await _cashierRepository.GetTrackedReceiptPaymentsAsync(patientId, id, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(payments.Count > 0, ErrorConstants.CashierMessage.ReceiptNotFound);
                ConditionGuard.Ensure(payments.All(p => p.PaymentStatus == PaymentConstants.Confirmed), ErrorConstants.CashierMessage.ReceiptNotVoidable);
                ConditionGuard.ThrowIf(payments[0].ReportNote != null, ErrorConstants.CashierMessage.AlreadyReported);
                var sessions = await _cashierRepository.GetOpenSessionStartsAsync(cancellationToken);
                ConditionGuard.ThrowIf(ShiftOpen(payments[0].ConfirmedByUserId, payments[0].PaidAt, sessions), ErrorConstants.CashierMessage.ShiftStillOpen);

                var now = ClinicClock.UtcNow;
                payments[0].ReportNote = text;
                payments[0].ReportedByUserId = NullIfEmpty(userId);
                payments[0].ReportedAt = now;
                await _cashierRepository.SaveChangesAsync(cancellationToken);

                var total = payments.Sum(p => p.Amount);
                await SafeAuditAsync(AuditConstants.ReceiptReported, AuditConstants.ReceiptEntity, id, new { patientId, total, note = text, userId });
                if (_notifications != null)
                {
                    try
                    {
                        await _notifications.NotifyRolesAsync(new[] { RoleConstants.ClinicManagerRole },
                            new NotificationContent(NotificationConstants.Text.ReceiptReportedTitle,
                                string.Format(NotificationConstants.Text.ReceiptReportedMessage, NotificationFormat.Money(total), text),
                                NotificationConstants.Reference.Payment, id), userId, cancellationToken);
                    }
                    catch (Exception)
                    {
                        // A notification must never undo the report
                    }
                }

                return await LoadReceiptAsync(patient!, id, cancellationToken);
            }, cancellationToken);
        }

        // The shift that took the money is still open: the one who confirmed it has an open session started before it was paid
        private static bool ShiftOpen(string? confirmedBy, DateTimeOffset? paidAt, IReadOnlyDictionary<string, DateTimeOffset> sessions) =>
            confirmedBy != null && paidAt.HasValue && sessions.TryGetValue(confirmedBy, out var openedAt) && paidAt.Value >= openedAt;

        // Items shown in the receipt list before the rest is counted ("A, B +3")
        private const int ListedItemNames = 2;

        // "Khám tổng quát & tư vấn, Lấy cao răng +1": what a visit line paid for, null when it has no item
        public static string? ItemNames(IEnumerable<string> names)
        {
            var list = names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).ToList();
            if (list.Count == 0)
            {
                return null;
            }

            var shown = string.Join(", ", list.Take(ListedItemNames));
            return list.Count > ListedItemNames ? $"{shown} +{list.Count - ListedItemNames}" : shown;
        }

        // What each line of a receipt pays, in words
        private static CashierReceiptListItem ToListItem(CashierAccountResponse account, CashierReceiptData receipt, IReadOnlyDictionary<string, DateTimeOffset> sessions)
        {
            string Label(CashierReceiptLineData line)
            {
                var plan = account.Plans.FirstOrDefault(p => p.Id == line.PlanId);
                return line.Kind switch
                {
                    CashierConstants.LineKind.Plan => $"Thu theo kế hoạch · {plan?.Name}",
                    CashierConstants.LineKind.Period => plan?.Periods.FirstOrDefault(x => x.Id == line.PeriodId) is { } period
                        ? $"Đợt {period.Seq} · {period.Name ?? plan.Name}"
                        : $"Đợt · {plan?.Name}",
                    _ => ItemNames(line.Items.Count > 0
                            ? line.Items.Select(i => i.Name)
                            : account.Visits.FirstOrDefault(v => v.Id == line.VisitId)?.Services.Select(s => s.Name) ?? Enumerable.Empty<string>())
                        ?? "Lượt khám lẻ"
                };
            }

            return new CashierReceiptListItem
            {
                Id = receipt.Id,
                PatientId = receipt.PatientId,
                PatientCode = account.Patient.Code,
                PatientName = account.Patient.Name,
                Method = receipt.Method,
                Status = receipt.Status,
                Ref = receipt.Ref,
                Note = receipt.Note,
                CreatedAt = receipt.CreatedAt,
                ReceivedBy = receipt.ReceivedBy,
                ConfirmedBy = receipt.ConfirmedBy,
                ConfirmedAt = receipt.ConfirmedAt,
                Lines = receipt.Lines,
                Reason = receipt.Reason,
                VoidedBy = receipt.VoidedBy,
                VoidedAt = receipt.VoidedAt,
                Report = receipt.Report,
                ReportedAt = receipt.ReportedAt,
                Total = receipt.Lines.Sum(l => l.Amount),
                Items = receipt.Lines.Select(Label).ToList(),
                ShiftOpen = receipt.Status == CashierConstants.ReceiptStatus.Confirmed && ShiftOpen(receipt.ConfirmedByUserId, receipt.ConfirmedAt, sessions)
            };
        }

        // A bank transfer reported by the gateway (SePay webhook): kept once per gateway id. When its content names a
        // waiting transfer receipt and the amount is exactly the receipt total, the receipt is confirmed as if the
        // receptionist who made it had confirmed it (so it counts in their cash session); otherwise it stays waiting.
        public async Task<TransferMatchResult?> ApplyBankTransactionAsync(BankTransaction transaction, CancellationToken cancellationToken = default)
        {
            var paidInFull = new List<PaidInvoice>();
            var result = await MatchBankTransactionAsync(transaction, paidInFull, cancellationToken);
            await NotifyPaidInFullAsync(paidInFull, cancellationToken);
            return result;
        }

        private Task<TransferMatchResult?> MatchBankTransactionAsync(BankTransaction transaction, List<PaidInvoice> paidInFull, CancellationToken cancellationToken)
        {
            return _cashierRepository.ExecuteInTransactionAsync<TransferMatchResult?>(async () =>
            {
                if (await _cashierRepository.BankTransactionExistsAsync(transaction.Provider, transaction.ProviderTransactionId, cancellationToken))
                {
                    return null;
                }

                var result = await MatchTransferAsync(transaction, paidInFull, cancellationToken);
                transaction.Status = result.Status;
                transaction.ReceiptCode = result.ReceiptCode;
                await _cashierRepository.AddBankTransactionAsync(transaction, cancellationToken);
                await _cashierRepository.SaveChangesAsync(cancellationToken);

                if (result.Status == SePayConstants.Status.Matched)
                {
                    await SafeAuditAsync(AuditConstants.ReceiptConfirmed, AuditConstants.ReceiptEntity, result.ReceiptCode!,
                        new { patientId = result.PatientId, total = result.ReceiptAmount, provider = transaction.Provider, transaction.ProviderTransactionId });
                }

                return result;
            }, cancellationToken);
        }

        private async Task<TransferMatchResult> MatchTransferAsync(BankTransaction transaction, List<PaidInvoice> paidInFull, CancellationToken cancellationToken)
        {
            if (transaction.TransferType != SePayConstants.TransferIn)
            {
                return new TransferMatchResult { Status = SePayConstants.Status.Ignored };
            }

            var code = transaction.ReceiptCode;
            if (code != null)
            {
                // Waits for a Sửa phiếu of this receipt still saving, then reads the lines as they are now (the new total)
                await _cashierRepository.LockReceiptAsync(code, cancellationToken);
            }
            var payments = code == null ? new List<Payment>() : await _cashierRepository.GetTrackedReceiptPaymentsByCodeAsync(code, cancellationToken);
            if (payments.Count == 0)
            {
                return new TransferMatchResult { Status = SePayConstants.Status.Unmatched };
            }

            var total = MoneyHelper.Round(payments.Sum(p => p.Amount));
            var result = new TransferMatchResult
            {
                ReceiptCode = code,
                PatientId = payments[0].Invoice.PatientId,
                ReceivedByUserId = payments[0].CreatedByUserId,
                ReceiptAmount = total
            };

            var waiting = payments.All(p => p.PaymentStatus == PaymentConstants.Pending
                && p.PaymentMethod != PaymentConstants.Cash);
            if (!waiting)
            {
                result.Status = SePayConstants.Status.ReceiptNotPending;
                return result;
            }

            // Checked before anything changes: a receipt that would take more than is owed stays for the receptionist
            var overCeiling = payments.GroupBy(p => p.Invoice).Any(g =>
                InvoiceMoneyHelper.GetNetPaidAmount(g.Key) + g.Sum(p => p.Amount) > g.Key.FinalAmount);
            if (MoneyHelper.Round(transaction.Amount) != total || overCeiling)
            {
                result.Status = SePayConstants.Status.AmountMismatch;
                return result;
            }

            var now = ClinicClock.UtcNow;
            foreach (var payment in payments)
            {
                payment.PaymentStatus = PaymentConstants.Confirmed;
                payment.PaidAt = now;
                // The bank's reference stays on the BankTransaction row (TransactionReference is unique and may be typed by hand)
                payment.ConfirmedByUserId = payment.CreatedByUserId;
            }

            foreach (var invoice in payments.Select(p => p.Invoice).Distinct())
            {
                InvoiceMoneyHelper.Recalculate(invoice);
                invoice.UpdatedAt = now;
            }

            // Read now, sent once the transaction is saved (replaced: the execution strategy may run this again)
            paidInFull.Clear();
            paidInFull.AddRange(PaidInFull(payments));
            result.Status = SePayConstants.Status.Matched;
            return result;
        }

        public async Task OnSessionChangedAsync(long planId, long stageId, int? doctorId, CancellationToken cancellationToken = default)
        {
            try
            {
                var plan = await _cashierRepository.GetTrackedPlanAsync(planId, cancellationToken);
                var stage = plan?.Stages.FirstOrDefault(s => s.Id == stageId);
                if (plan == null || stage == null)
                {
                    return;
                }

                // The visit the session was done in, so its services are not collected again as a walk-in
                // The visit booked for the session comes first; only a session without one is matched by patient, doctor and day
                if (stage.StageStatus == TreatmentPlanConstants.StageStatus.Completed && stage.AppointmentId == null)
                {
                    stage.AppointmentId = await _cashierRepository.FindBookedSessionAppointmentIdAsync(stage.Id, cancellationToken);
                    if (stage.AppointmentId == null && doctorId.HasValue)
                    {
                        var date = stage.ActualDate ?? DateOnly.FromDateTime(ClinicClock.Today);
                        stage.AppointmentId = await _cashierRepository.FindSessionAppointmentIdAsync(plan.PatientId, doctorId.Value, date, cancellationToken);
                    }
                }

                // The plan invoice exists from the first session paid
                var invoice = await _cashierRepository.GetTrackedPlanInvoiceAsync(plan.Id, cancellationToken);
                if (invoice != null)
                {
                    SyncPlanInvoice(invoice, plan, ClinicClock.UtcNow);
                }

                await _cashierRepository.SaveChangesAsync(cancellationToken);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // The doctor's work is already saved; the cashier pages fall back to matching nothing for this session
            }
        }

        public async Task OnPlanChangedAsync(long planId, CancellationToken cancellationToken = default)
        {
            try
            {
                var plan = await _cashierRepository.GetTrackedPlanAsync(planId, cancellationToken);
                if (plan == null)
                {
                    return;
                }

                var invoice = await _cashierRepository.GetTrackedPlanInvoiceAsync(plan.Id, cancellationToken);
                if (invoice != null)
                {
                    SyncPlanInvoice(invoice, plan, ClinicClock.UtcNow);
                    await _cashierRepository.SaveChangesAsync(cancellationToken);
                }
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // The new version is already saved; the invoice follows it on the next session change
            }
        }

        // ---------- Invoices ----------

        private async Task<Invoice> GetPlanInvoiceAsync(
            Dictionary<string, Invoice> cache, long planId, string userId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var key = $"plan:{planId}";
            if (cache.TryGetValue(key, out var cached))
            {
                return cached;
            }

            var invoice = await _cashierRepository.GetTrackedPlanInvoiceAsync(planId, cancellationToken);
            if (invoice == null)
            {
                var plan = await _cashierRepository.GetTrackedPlanAsync(planId, cancellationToken);
                ConditionGuard.Ensure<NotFoundException>(plan != null, ErrorConstants.CashierMessage.PlanNotFound);
                invoice = await CreatePlanInvoiceAsync(plan!, userId, now, cancellationToken);
                SyncPlanInvoice(invoice, plan!, now);
            }

            cache[key] = invoice;
            return invoice;
        }

        // Booked services made into invoice lines while taking the money (appointment service item id -> invoice line)
        private readonly Dictionary<long, InvoiceItem> _bookedItems = new();

        // A line paid a booked service not on the invoice yet (-id): once the invoice line is saved, it keeps its id
        private async Task ResolveBookedItemsAsync(IEnumerable<Payment> payments, CancellationToken cancellationToken)
        {
            var changed = false;
            // On a session's payment a negative id is the session itself (CashierCalculator.SessionItems), not a booked service
            foreach (var payment in payments.Where(p => p.TreatmentPlanStageId == null))
            {
                var ids = PaidItemsJson.Read(payment.PaidItems);
                if (!ids.Any(id => id < 0)) continue;
                payment.PaidItems = PaidItemsJson.Write(ids.Select(id => id < 0 && _bookedItems.TryGetValue(-id, out var item) ? item.Id : id));
                changed = true;
            }
            if (changed) await _cashierRepository.SaveChangesAsync(cancellationToken);
        }

        private async Task<Invoice> GetVisitInvoiceAsync(
            Dictionary<string, Invoice> cache, int patientId, long appointmentId, string userId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var key = $"visit:{appointmentId}";
            if (cache.TryGetValue(key, out var cached))
            {
                return cached;
            }

            var invoice = await _cashierRepository.GetTrackedVisitInvoiceAsync(appointmentId, cancellationToken);
            if (invoice == null)
            {
                invoice = await CreateVisitInvoiceAsync(patientId, appointmentId, userId, now, cancellationToken);
            }
            else
            {
                await AddBookedLinesAsync(invoice, patientId, appointmentId, now, cancellationToken);
            }
            cache[key] = invoice;
            return invoice;
        }

        private async Task<Invoice> CreatePlanInvoiceAsync(TreatmentPlan plan, string userId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var invoice = new Invoice
            {
                InvoiceNumber = await NewInvoiceNumberAsync(cancellationToken),
                PatientId = plan.PatientId,
                TreatmentPlanId = plan.Id,
                PaymentStatus = InvoiceConstants.Unpaid,
                Notes = "Hóa đơn kế hoạch điều trị, lập khi chọn phương án thanh toán",
                CreatedAt = now,
                CreatedByUserId = NullIfEmpty(userId)
            };
            await _cashierRepository.AddInvoiceAsync(invoice, cancellationToken);
            return invoice;
        }

        // First collection of a walk-in visit with no invoice yet: one line per booked service that is not a plan session done in it
        private async Task<Invoice> CreateVisitInvoiceAsync(int patientId, long appointmentId, string userId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var appointment = await _cashierRepository.GetVisitAsync(patientId, appointmentId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(appointment != null, ErrorConstants.CashierMessage.WrongPatient);
            var sessions = await _cashierRepository.GetSessionServicesByAppointmentAsync(new[] { appointmentId }, cancellationToken);
            var examCode = await _cashierRepository.GetConfigValueAsync(ConfigKeyConstants.GeneralExamServiceCode, cancellationToken);

            var items = VisitCharges.ChargedBookedLines(appointment!, sessions.GetValueOrDefault(appointmentId), examCode)
                .OrderBy(s => s.Id)
                .Select((s, index) => _bookedItems[s.Id] = new InvoiceItem
                {
                    ServiceId = s.ServiceId,
                    ServiceName = InvoiceLineName.Of(s),
                    Description = InvoiceLineName.DescriptionOf(s),
                    UnitPrice = s.PriceAtBooking,
                    Quantity = 1,
                    Amount = s.PriceAtBooking,
                    SortOrder = index
                })
                .ToList();
            ConditionGuard.Ensure(items.Count > 0, ErrorConstants.CashierMessage.VisitHasNoServices);

            var total = MoneyHelper.Round(items.Sum(i => i.Amount));
            var invoice = new Invoice
            {
                InvoiceNumber = await NewInvoiceNumberAsync(cancellationToken),
                PatientId = patientId,
                AppointmentId = appointmentId,
                TotalAmount = total,
                FinalAmount = total,
                PaymentStatus = InvoiceConstants.Unpaid,
                CreatedAt = now,
                CreatedByUserId = NullIfEmpty(userId),
                Items = items
            };
            await _cashierRepository.AddInvoiceAsync(invoice, cancellationToken);
            return invoice;
        }

        // An invoice opened for imaging during the visit: once the visit is over its booked services join it
        private async Task AddBookedLinesAsync(Invoice invoice, int patientId, long appointmentId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (!VisitCharges.OpenedDuringVisit(invoice))
            {
                return;
            }

            var appointment = await _cashierRepository.GetVisitAsync(patientId, appointmentId, cancellationToken);
            if (appointment == null || appointment.Status != AppointmentConstants.CompletedStatus)
            {
                return;
            }

            var sessions = await _cashierRepository.GetSessionServicesByAppointmentAsync(new[] { appointmentId }, cancellationToken);
            var examCode = await _cashierRepository.GetConfigValueAsync(ConfigKeyConstants.GeneralExamServiceCode, cancellationToken);
            var missing = VisitCharges.MissingBookedLines(appointment, invoice, sessions.GetValueOrDefault(appointmentId), examCode);
            if (missing.Count == 0)
            {
                return;
            }

            var order = invoice.Items.Count == 0 ? 0 : invoice.Items.Max(i => i.SortOrder) + 1;
            foreach (var s in missing)
            {
                invoice.Items.Add(_bookedItems[s.Id] = new InvoiceItem
                {
                    ServiceId = s.ServiceId,
                    ServiceName = InvoiceLineName.Of(s),
                    Description = InvoiceLineName.DescriptionOf(s),
                    UnitPrice = s.PriceAtBooking,
                    Quantity = 1,
                    Amount = s.PriceAtBooking,
                    SortOrder = order++
                });
            }
            SetVisitTotals(invoice, now);
        }

        private static void SetVisitTotals(Invoice invoice, DateTimeOffset now)
        {
            invoice.TotalAmount = MoneyHelper.Round(invoice.Items.Sum(i => i.Amount));
            invoice.DiscountAmount = Math.Min(invoice.DiscountAmount, invoice.TotalAmount);
            invoice.FinalAmount = invoice.TotalAmount - invoice.DiscountAmount;
            InvoiceMoneyHelper.Recalculate(invoice);
            invoice.UpdatedAt = now;
        }

        // ---------- Thu trước: tiền chụp và buổi điều trị ----------

        public async Task AddImagingChargeAsync(long imagingRequestId, string userId, CancellationToken cancellationToken = default)
        {
            var request = await _cashierRepository.GetTrackedImagingRequestAsync(imagingRequestId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(request != null, ErrorConstants.ImagingRequestMessage.RequestNotFound);
            var examination = request!.Examination;
            var now = ClinicClock.UtcNow;

            var invoice = await _cashierRepository.GetTrackedVisitInvoiceAsync(examination.AppointmentId, cancellationToken);
            if (invoice == null)
            {
                invoice = new Invoice
                {
                    InvoiceNumber = await NewInvoiceNumberAsync(cancellationToken),
                    PatientId = examination.PatientId,
                    AppointmentId = examination.AppointmentId,
                    PaymentStatus = InvoiceConstants.Unpaid,
                    Notes = "Hóa đơn lượt khám, mở khi bác sĩ chỉ định chụp",
                    CreatedAt = now,
                    CreatedByUserId = NullIfEmpty(userId)
                };
                await _cashierRepository.AddInvoiceAsync(invoice, cancellationToken);
            }

            invoice.Items.Add(new InvoiceItem
            {
                ServiceId = request.ServiceId,
                ServiceName = request.ImagingType,
                Description = request.TargetArea,
                UnitPrice = request.Service?.ReferencePrice ?? 0m,
                Quantity = 1,
                Amount = request.Service?.ReferencePrice ?? 0m,
                ImagingRequestId = request.Id,
                SortOrder = invoice.Items.Count == 0 ? 0 : invoice.Items.Max(i => i.SortOrder) + 1
            });
            SetVisitTotals(invoice, now);
            await _cashierRepository.SaveChangesAsync(cancellationToken);
        }

        // The minor surgery done after the examination: one line per procedure on the same visit invoice. A visit without an
        // invoice yet (no exam fee, no imaging) gets one; its booked services join it as for any visit that is over.
        public async Task AddMinorSurgeryChargesAsync(long appointmentId, int patientId, IReadOnlyList<MinorSurgeryProcedure> procedures, string userId,
            CancellationToken cancellationToken = default)
        {
            if (procedures.Count == 0)
            {
                return;
            }

            var now = ClinicClock.UtcNow;
            var invoice = await _cashierRepository.GetTrackedVisitInvoiceAsync(appointmentId, cancellationToken);
            if (invoice == null)
            {
                invoice = new Invoice
                {
                    InvoiceNumber = await NewInvoiceNumberAsync(cancellationToken),
                    PatientId = patientId,
                    AppointmentId = appointmentId,
                    PaymentStatus = InvoiceConstants.Unpaid,
                    Notes = CashierConstants.MinorSurgeryInvoiceNote,
                    CreatedAt = now,
                    CreatedByUserId = NullIfEmpty(userId)
                };
                await _cashierRepository.AddInvoiceAsync(invoice, cancellationToken);
            }

            var order = invoice.Items.Count == 0 ? 0 : invoice.Items.Max(i => i.SortOrder) + 1;
            foreach (var procedure in procedures.OrderBy(p => p.SortOrder))
            {
                invoice.Items.Add(new InvoiceItem
                {
                    ServiceName = procedure.Name.Length <= 200 ? procedure.Name : procedure.Name[..200],
                    Description = procedure.Description,
                    UnitPrice = procedure.UnitPrice,
                    Quantity = 1,
                    Amount = procedure.UnitPrice,
                    MinorSurgeryProcedureId = procedure.Id,
                    SortOrder = order++
                });
            }
            SetVisitTotals(invoice, now);
            await _cashierRepository.SaveChangesAsync(cancellationToken);
        }

        public async Task RemoveImagingChargeAsync(long imagingRequestId, CancellationToken cancellationToken = default)
        {
            var item = await _cashierRepository.GetTrackedImagingChargeAsync(imagingRequestId, cancellationToken);
            if (item == null)
            {
                return;
            }

            // Money taken (or waiting to be confirmed) must still fit the invoice without this line; otherwise the line stays
            // and the receptionist refunds it
            var invoice = item.Invoice;
            var held = MoneyHelper.Round(invoice.Payments
                .Where(p => p.PaymentStatus == PaymentConstants.Confirmed || p.PaymentStatus == PaymentConstants.Pending)
                .Sum(p => p.Amount) - InvoiceMoneyHelper.GetRefundedSum(invoice));
            if (held > invoice.FinalAmount - item.Amount)
            {
                return;
            }

            invoice.Items.Remove(item);
            SetVisitTotals(invoice, ClinicClock.UtcNow);
            await _cashierRepository.SaveChangesAsync(cancellationToken);
        }

        // An invoice the confirmed money of one receipt settled in full, with what the receipt paid on it
        private sealed record PaidInvoice(int PatientId, long InvoiceId, string InvoiceNumber, decimal Amount);

        private static List<PaidInvoice> PaidInFull(IEnumerable<Payment> payments) =>
            payments
                .Where(p => p.PaymentStatus == PaymentConstants.Confirmed)
                .GroupBy(p => p.Invoice)
                .Where(g => g.Key.PaymentStatus == InvoiceConstants.Paid)
                .Select(g => new PaidInvoice(g.Key.PatientId, g.Key.Id, g.Key.InvoiceNumber, g.Sum(p => p.Amount)))
                .ToList();

        // "Đã nhận thanh toán": the patient sees the invoice is paid (cash, a transfer confirmed by hand or by SePay).
        // Sent after the money is saved; a lost notification never undoes the payment.
        private async Task NotifyPaidInFullAsync(List<PaidInvoice> invoices, CancellationToken cancellationToken)
        {
            if (_notifications == null)
            {
                return;
            }

            foreach (var invoice in invoices)
            {
                try
                {
                    await _notifications.NotifyPatientAsync(invoice.PatientId,
                        new NotificationContent(NotificationConstants.Text.PaymentConfirmedTitle,
                            string.Format(NotificationConstants.Text.InvoicePaidMessage, NotificationFormat.Money(invoice.Amount)),
                            NotificationConstants.Reference.Invoice, invoice.InvoiceId.ToString()), cancellationToken);
                }
                catch (Exception) when (!cancellationToken.IsCancellationRequested)
                {
                    // The money is already recorded
                }
            }
        }

        // One line per session not cancelled: estimate + phát sinh. Invoices made by hand with other lines are left as they are.
        private static void SyncPlanInvoice(Invoice invoice, TreatmentPlan plan, DateTimeOffset now)
        {
            if (invoice.Items.Any(i => i.TreatmentPlanStageId == null))
            {
                return;
            }

            var stages = plan.Stages
                .Where(s => s.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled)
                .OrderBy(s => s.StageNumber)
                .ToList();
            var keep = stages.Select(s => s.Id).ToHashSet();
            // Sessions done in an earlier version of the plan stay on the invoice the new version took over
            var carried = invoice.Items
                .Where(i => i.TreatmentPlanStage != null && i.TreatmentPlanStage.TreatmentPlanId != plan.Id
                    && i.TreatmentPlanStage.StageStatus == TreatmentPlanConstants.StageStatus.Completed)
                .OrderBy(i => i.SortOrder)
                .ToList();
            foreach (var stale in invoice.Items.Where(i => !keep.Contains(i.TreatmentPlanStageId!.Value) && !carried.Contains(i)).ToList())
            {
                invoice.Items.Remove(stale);
            }

            foreach (var (item, index) in carried.Select((it, i) => (it, i)))
            {
                item.SortOrder = index;
            }

            foreach (var (stage, index) in stages.Select((s, i) => (s, i + carried.Count)))
            {
                var amount = MoneyHelper.Round(CashierCalculator.AmountOf(stage));
                var item = invoice.Items.FirstOrDefault(i => i.TreatmentPlanStageId == stage.Id);
                if (item == null)
                {
                    item = new InvoiceItem { TreatmentPlanStageId = stage.Id, Quantity = 1 };
                    invoice.Items.Add(item);
                }
                item.ServiceId = stage.ServiceId;
                item.ServiceName = string.IsNullOrWhiteSpace(stage.StageName) ? $"Đợt {stage.StageNumber}" : stage.StageName.Trim();
                item.Description = $"Đợt {stage.StageNumber}";
                item.UnitPrice = amount;
                item.Amount = amount;
                item.SortOrder = index;
            }

            invoice.TotalAmount = MoneyHelper.Round(invoice.Items.Sum(i => i.Amount));
            invoice.DiscountAmount = Math.Min(invoice.DiscountAmount, invoice.TotalAmount);
            invoice.FinalAmount = invoice.TotalAmount - invoice.DiscountAmount;
            InvoiceMoneyHelper.Recalculate(invoice);
            invoice.UpdatedAt = now;
        }

        // ---------- Helpers ----------

        private async Task<CashierAccountResponse> LoadAccountAsync(CashierPatientInfo patient, CancellationToken cancellationToken)
        {
            var accounts = await _cashierRepository.GetAccountsAsync(new[] { patient }, cancellationToken);
            return accounts[0];
        }

        private async Task<CashierReceiptData> LoadReceiptAsync(CashierPatientInfo patient, string receiptId, CancellationToken cancellationToken)
        {
            var account = await LoadAccountAsync(patient, cancellationToken);
            var receipt = account.Receipts.FirstOrDefault(r => r.Id == receiptId);
            ConditionGuard.Ensure<NotFoundException>(receipt != null, ErrorConstants.CashierMessage.ReceiptNotFound);
            return receipt!;
        }

        // Money is taken only inside an open cash session, so every receipt lands in someone's hand-over
        private async Task EnsureOpenSessionAsync(string userId, CancellationToken cancellationToken)
        {
            var session = string.IsNullOrWhiteSpace(userId)
                ? null
                : await _cashSessionRepository.GetOpenByUserAsync(userId, cancellationToken);
            ConditionGuard.Ensure(session != null, ErrorConstants.CashSessionMessage.NoOpenSession);
        }

        private async Task<string> NewReceiptCodeAsync(CancellationToken cancellationToken)
        {
            for (var attempt = 0; attempt < 10; attempt++)
            {
                var code = $"{CashierConstants.ReceiptCodePrefix}-{ClinicClock.Now:yyMMdd}-{RandomNumberGenerator.GetInt32(0, 1_000_000):D6}";
                if (!await _cashierRepository.ReceiptCodeExistsAsync(code, cancellationToken))
                {
                    return code;
                }
            }
            throw new BadRequestException(ErrorConstants.CashierMessage.ReceiptCodeFailed);
        }

        private async Task<string> NewInvoiceNumberAsync(CancellationToken cancellationToken)
        {
            for (var attempt = 0; attempt < 10; attempt++)
            {
                var number = $"{InvoiceConstants.NumberPrefix}-{ClinicClock.Now:yyMMdd}-{RandomNumberGenerator.GetInt32(0, 1_000_000):D6}";
                if (!await _cashierRepository.InvoiceNumberExistsAsync(number, cancellationToken))
                {
                    return number;
                }
            }
            throw new BadRequestException("Could not generate a unique invoice number. Please try again.");
        }

        private static string? Clean(string? text)
        {
            var trimmed = text?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                return null;
            }
            return trimmed.Length > CashierConstants.SearchMaxLength ? trimmed[..CashierConstants.SearchMaxLength] : trimmed;
        }

        private static string? NullIfEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

        // Vietnamese without marks, lower case: "Nguyễn Minh Anh" -> "nguyen minh anh"
        private static string PlainText(string? text)
        {
            var decomposed = (text ?? string.Empty).Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(decomposed.Length);
            foreach (var c in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                {
                    builder.Append(c == 'đ' ? 'd' : c == 'Đ' ? 'D' : c);
                }
            }
            return builder.ToString().ToLowerInvariant().Trim();
        }

        // By name / code (without marks) or by phone digits (+84 and 0 both work), like matchesSearch of the FE
        private static bool MatchesSearch(CashierPatientInfo patient, string? search)
        {
            var q = PlainText(search);
            if (q.Length == 0)
            {
                return true;
            }

            var digits = new string(q.Where(char.IsDigit).ToArray());
            var compact = new string(q.Where(c => !char.IsWhiteSpace(c) && c != '.' && c != '+' && c != '-').ToArray());
            if (digits.Length > 0 && digits.Length == compact.Length)
            {
                var phone = new string((patient.Phone ?? string.Empty).Where(char.IsDigit).ToArray());
                if (PhoneLocal(phone).Contains(PhoneLocal(digits), StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return PlainText(patient.Name).Contains(q, StringComparison.Ordinal)
                || PlainText(patient.Code).Contains(q, StringComparison.Ordinal);
        }

        private static string PhoneLocal(string digits) => digits.StartsWith("84", StringComparison.Ordinal) ? "0" + digits[2..] : digits;

        private Task SafeAuditAsync(string action, string entity, string entityId, object newValues) =>
            SafeAuditAsync(action, entity, entityId, null, newValues);

        private async Task SafeAuditAsync(string action, string entity, string entityId, object? oldValues, object newValues)
        {
            try
            {
                await _auditLogService.LogAsync(action, entity, entityId, oldValues, newValues);
            }
            catch
            {
                // Audit must never fail the business operation.
            }
        }
    }
}
