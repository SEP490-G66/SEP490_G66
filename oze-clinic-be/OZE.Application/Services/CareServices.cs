using Microsoft.Extensions.Logging;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    // F-CRM: the receptionist records each call about a follow-up visit; "Declined" closes the follow-up (no more reminders)
    public class FollowUpCareService : IFollowUpCareService
    {
        private readonly ICareRepository _careRepository;
        private readonly IAuditLogService _auditLogService;

        public FollowUpCareService(ICareRepository careRepository, IAuditLogService auditLogService)
        {
            _careRepository = careRepository;
            _auditLogService = auditLogService;
        }

        public async Task<FollowUpContactResponse> RecordContactAsync(
            long examinationId,
            string userId,
            RecordFollowUpContactRequest request,
            CancellationToken cancellationToken = default)
        {
            var exam = await _careRepository.GetExaminationForContactAsync(examinationId, cancellationToken);
            ConditionGuard.Ensure<NotFoundException>(exam != null, ErrorConstants.CareMessage.ExaminationNotFound);
            ConditionGuard.Ensure(exam!.FollowUpDate != null || exam.FollowUpAppointmentId != null, ErrorConstants.CareMessage.NoFollowUp);

            var outcome = CareConstants.Outcomes.FirstOrDefault(x => string.Equals(x, request.Outcome?.Trim(), StringComparison.OrdinalIgnoreCase));
            ConditionGuard.Ensure(outcome != null, ErrorConstants.CareMessage.OutcomeInvalid);

            var today = DateOnly.FromDateTime(ClinicClock.Today);
            if (outcome == CareConstants.OutcomeCallBack)
            {
                ConditionGuard.Ensure(request.CallBackDate.HasValue && request.CallBackDate.Value >= today, ErrorConstants.CareMessage.CallBackDateRequired);
            }

            var contact = new FollowUpContact
            {
                ExaminationId = exam.Id,
                Outcome = outcome!,
                Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
                CallBackDate = outcome == CareConstants.OutcomeCallBack ? request.CallBackDate : null,
                CreatedByUserId = userId,
                CreatedAt = ClinicClock.UtcNow
            };
            exam.FollowUpContacts.Add(contact);
            // Declined stops the reminders; any other outcome keeps (or reopens) the follow-up
            exam.FollowUpClosed = outcome == CareConstants.OutcomeDeclined;
            exam.UpdatedAt = contact.CreatedAt;
            await _careRepository.SaveChangesAsync(cancellationToken);

            await _auditLogService.LogAsync(AuditConstants.FollowUpContactRecorded, AuditConstants.ExaminationEntity, exam.Id.ToString(),
                newValues: new { contact.Outcome, contact.Note, contact.CallBackDate });

            var names = await _careRepository.GetStaffNamesAsync(new[] { userId }, cancellationToken);
            return ToResponse(contact, names);
        }

        public async Task<List<FollowUpContactResponse>> GetContactsAsync(long examinationId, CancellationToken cancellationToken = default)
        {
            var contacts = await _careRepository.GetContactsAsync(examinationId, cancellationToken);
            var names = await _careRepository.GetStaffNamesAsync(contacts.Select(x => x.CreatedByUserId), cancellationToken);
            return contacts.Select(x => ToResponse(x, names)).ToList();
        }

        private static FollowUpContactResponse ToResponse(FollowUpContact x, IReadOnlyDictionary<string, string> names) => new()
        {
            Id = x.Id,
            Outcome = x.Outcome,
            Note = x.Note,
            CallBackDate = x.CallBackDate,
            CreatedByName = names.GetValueOrDefault(x.CreatedByUserId),
            CreatedAt = x.CreatedAt
        };
    }

    // Patient debts: what each open invoice still owes, view only
    public class DebtService : IDebtService
    {
        private readonly ICareRepository _careRepository;

        public DebtService(ICareRepository careRepository)
        {
            _careRepository = careRepository;
        }

        public async Task<DebtListResponse> GetDebtsAsync(DebtQuery query, CancellationToken cancellationToken = default)
        {
            var invoices = await _careRepository.GetOpenInvoicesAsync(query.SearchKeyword, cancellationToken);
            var today = DateOnly.FromDateTime(ClinicClock.Today);

            // The oldest debt first
            var all = invoices.Select(x => ToDebt(x, today)).OrderBy(x => x.CreatedAt).ToList();

            return new DebtListResponse
            {
                Items = all.Skip((query.PageNumber - 1) * query.PageSize).Take(query.PageSize).ToList(),
                TotalCount = all.Count,
                PageNumber = query.PageNumber,
                PageSize = query.PageSize,
                TotalRemaining = all.Sum(x => x.RemainingAmount)
            };
        }

        // Every payment recorded, newest first: who took or confirmed it, with totals over all matching payments
        public async Task<PaymentHistoryResponse> GetPaymentHistoryAsync(PaymentHistoryQuery query, CancellationToken cancellationToken = default)
        {
            var (items, total, cash, transfer, pending) = await _careRepository.GetPaymentHistoryAsync(query, cancellationToken);
            var names = await _careRepository.GetStaffNamesAsync(items.Select(x => x.ConfirmedByUserId), cancellationToken);
            foreach (var item in items)
            {
                item.ConfirmedByName = item.ConfirmedByUserId == null ? null : names.GetValueOrDefault(item.ConfirmedByUserId);
            }

            return new PaymentHistoryResponse
            {
                Items = items,
                TotalCount = total,
                PageNumber = query.PageNumber,
                PageSize = query.PageSize,
                ConfirmedCash = cash,
                ConfirmedTransfer = transfer,
                PendingAmount = pending
            };
        }

        private static DebtItemResponse ToDebt(Invoice x, DateOnly today) => new()
        {
            InvoiceId = x.Id,
            InvoiceNumber = x.InvoiceNumber,
            PatientId = x.PatientId,
            PatientCode = x.Patient?.PatientCode ?? string.Empty,
            PatientName = x.Patient?.FullName ?? string.Empty,
            PatientPhoneNumber = x.Patient?.PhoneNumber,
            CreatedAt = x.CreatedAt,
            AgeDays = Math.Max(0, today.DayNumber - DateOnly.FromDateTime(ClinicClock.ToClinicTime(x.CreatedAt)).DayNumber),
            FinalAmount = x.FinalAmount,
            PaidAmount = x.PaidAmount,
            RemainingAmount = Math.Max(0, x.FinalAmount - x.PaidAmount),
            PaymentStatus = x.PaymentStatus
        };
    }

    // End-of-day reconciliation for the manager: every drawer of the day, money by method, transfers still waiting,
    // refunds paid. Confirming closes the day with a fixed snapshot.
    public class ReconciliationService : IReconciliationService
    {
        private readonly ICareRepository _careRepository;
        private readonly IAuditLogService _auditLogService;

        public ReconciliationService(ICareRepository careRepository, IAuditLogService auditLogService)
        {
            _careRepository = careRepository;
            _auditLogService = auditLogService;
        }

        public async Task<DailyReconciliationResponse> GetDailyAsync(DateOnly? date, CancellationToken cancellationToken = default)
        {
            var day = date ?? DateOnly.FromDateTime(ClinicClock.Today);
            var (from, to) = DayWindow(day);

            var sessions = await _careRepository.GetSessionsOpenedBetweenAsync(from, to, cancellationToken);
            var payments = await _careRepository.GetConfirmedPaymentsBetweenAsync(from, to, cancellationToken);
            var pending = await _careRepository.GetPendingTransfersBeforeAsync(to, cancellationToken);
            var refunds = await _careRepository.GetRefundsProcessedBetweenAsync(from, to, cancellationToken);
            var saved = await _careRepository.GetReconciliationAsync(day, cancellationToken);
            var names = await _careRepository.GetStaffNamesAsync(
                sessions.SelectMany(x => new[] { x.OpenedByUserId, x.HandoverToUserId }).Append(saved?.ConfirmedByUserId),
                cancellationToken);

            var closed = sessions.Where(x => x.Status == CashSessionConstants.Closed).ToList();
            var cashCollected = MoneyHelper.Round(payments.Where(x => x.PaymentMethod == PaymentConstants.Cash).Sum(x => x.Amount));
            var cashInSessions = MoneyHelper.Round(closed.Sum(x => x.CashCollected ?? 0));

            return new DailyReconciliationResponse
            {
                ClinicDate = day,
                IsConfirmed = saved != null,
                ConfirmedAt = saved?.ConfirmedAt,
                ConfirmedByName = saved == null ? null : names.GetValueOrDefault(saved.ConfirmedByUserId),
                Notes = saved?.Notes,
                Sessions = sessions.Select(x => new ReconciliationSessionItem
                {
                    Id = x.Id,
                    OpenedByName = names.GetValueOrDefault(x.OpenedByUserId, string.Empty),
                    OpenedAt = x.OpenedAt,
                    ClosedAt = x.ClosedAt,
                    Status = x.Status,
                    OpeningCash = x.OpeningCash,
                    CashCollected = x.CashCollected,
                    ExpenseTotal = x.ExpenseTotal,
                    ExpectedCash = x.ExpectedCash,
                    CountedCash = x.CountedCash,
                    Difference = x.Difference,
                    HandoverToName = x.HandoverToUserId == null ? null : names.GetValueOrDefault(x.HandoverToUserId)
                }).ToList(),
                OpenSessionCount = sessions.Count - closed.Count,
                CashCollected = cashCollected,
                // An open drawer has no frozen total yet, so "outside the drawers" is only known once all are closed
                CashOutsideSessions = closed.Count == sessions.Count ? Math.Max(0, cashCollected - cashInSessions) : 0,
                CashExpected = MoneyHelper.Round(closed.Sum(x => x.ExpectedCash ?? 0)),
                CashCounted = MoneyHelper.Round(closed.Sum(x => x.CountedCash ?? 0)),
                CashDifference = MoneyHelper.Round(closed.Sum(x => x.Difference ?? 0)),
                TransferConfirmed = MoneyHelper.Round(payments.Where(x => x.PaymentMethod != PaymentConstants.Cash).Sum(x => x.Amount)),
                PendingTransfers = pending,
                PendingTransferAmount = MoneyHelper.Round(pending.Sum(x => x.Amount)),
                Refunds = refunds,
                RefundTotal = MoneyHelper.Round(refunds.Sum(x => x.Amount))
            };
        }

        public async Task<DailyReconciliationResponse> ConfirmAsync(DateOnly date, string userId, ConfirmReconciliationRequest request, CancellationToken cancellationToken = default)
        {
            ConditionGuard.Ensure(date <= DateOnly.FromDateTime(ClinicClock.Today), ErrorConstants.CareMessage.ReconciliationFutureDate);
            var current = await GetDailyAsync(date, cancellationToken);
            ConditionGuard.ThrowIf(current.IsConfirmed, ErrorConstants.CareMessage.ReconciliationDone);
            ConditionGuard.ThrowIf(current.OpenSessionCount > 0, ErrorConstants.CareMessage.ReconciliationOpenSessions);

            var notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
            var needsNote = current.CashDifference != 0 || current.CashOutsideSessions > 0 || current.PendingTransfers.Count > 0;
            ConditionGuard.ThrowIf(needsNote && notes == null, ErrorConstants.CareMessage.ReconciliationNoteRequired);

            var reconciliation = new DailyReconciliation
            {
                ClinicDate = date,
                SessionCount = current.Sessions.Count,
                CashCollected = current.CashCollected,
                CashExpected = current.CashExpected,
                CashCounted = current.CashCounted,
                CashDifference = current.CashDifference,
                TransferConfirmed = current.TransferConfirmed,
                PendingTransferCount = current.PendingTransfers.Count,
                PendingTransferAmount = current.PendingTransferAmount,
                RefundTotal = current.RefundTotal,
                Notes = notes,
                ConfirmedByUserId = userId,
                ConfirmedAt = ClinicClock.UtcNow
            };
            await _careRepository.AddReconciliationAsync(reconciliation, cancellationToken);
            await _careRepository.SaveChangesAsync(cancellationToken);

            await _auditLogService.LogAsync(AuditConstants.DailyReconciled, AuditConstants.ReconciliationEntity, date.ToString("yyyy-MM-dd"),
                newValues: new { reconciliation.CashCollected, reconciliation.CashDifference, reconciliation.PendingTransferCount, reconciliation.RefundTotal });

            return await GetDailyAsync(date, cancellationToken);
        }

        private static (DateTimeOffset From, DateTimeOffset To) DayWindow(DateOnly date)
        {
            var start = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(ClinicTimeConstants.UtcOffsetHours));
            return (start, start.AddDays(1));
        }
    }
}
