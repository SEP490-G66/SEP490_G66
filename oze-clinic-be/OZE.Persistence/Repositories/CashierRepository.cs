using System.Globalization;
using Microsoft.EntityFrameworkCore;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;

namespace OZE.Persistence.Repositories
{
    public class CashierRepository : ICashierRepository
    {
        private readonly AppIdentityDbContext _context;

        public CashierRepository(AppIdentityDbContext context)
        {
            _context = context;
        }

        public Task<List<CashierPatientInfo>> GetCandidatePatientsAsync(CancellationToken cancellationToken = default, DateOnly? activeOn = null)
        {
            var patients = _context.Patients.AsNoTracking();
            if (activeOn is { } day)
            {
                // The day's list keeps patients with a visit that day or a plan session dated that day: load only those
                patients = patients.Where(p =>
                    _context.Appointments.Any(a => a.PatientId == p.Id && a.AppointmentDate == day)
                    || _context.TreatmentPlanStages.Any(s => s.TreatmentPlan.PatientId == p.Id
                        && CashierConstants.PlanStatuses.Contains(s.TreatmentPlan.Status)
                        && s.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled
                        && (s.ActualDate ?? s.ScheduledDate) == day));
            }

            return patients
                .Where(p => p.DeletedAt == null && !p.IsProvisional
                    && (_context.TreatmentPlans.Any(t => t.PatientId == p.Id && CashierConstants.PlanStatuses.Contains(t.Status))
                        || _context.Appointments.Any(a => a.PatientId == p.Id && a.Status == AppointmentConstants.CompletedStatus)
                        || _context.Invoices.Any(i => i.PatientId == p.Id && i.TreatmentPlanId == null && i.AppointmentId != null
                            && i.PaymentStatus != InvoiceConstants.Cancelled && i.Items.Any(it => it.ImagingRequestId != null))))
                .OrderBy(p => p.FullName)
                .Select(p => new CashierPatientInfo { Id = p.Id, Code = p.PatientCode, Name = p.FullName, Phone = p.PhoneNumber })
                .ToListAsync(cancellationToken);
        }

        public Task<CashierPatientInfo?> GetPatientAsync(int patientId, CancellationToken cancellationToken = default)
        {
            return _context.Patients
                .AsNoTracking()
                .Where(p => p.Id == patientId && p.DeletedAt == null)
                .Select(p => new CashierPatientInfo { Id = p.Id, Code = p.PatientCode, Name = p.FullName, Phone = p.PhoneNumber, NotifyUserId = p.UserId ?? p.ManagedByUserId })
                .FirstOrDefaultAsync(cancellationToken);
        }

        public async Task<List<CashierAccountResponse>> GetAccountsAsync(
            IReadOnlyCollection<CashierPatientInfo> patients,
            CancellationToken cancellationToken = default)
        {
            var ids = patients.Select(p => p.Id).Distinct().ToList();
            if (ids.Count == 0)
            {
                return new List<CashierAccountResponse>();
            }

            var plans = await _context.TreatmentPlans
                .AsNoTracking()
                .Include(t => t.Stages)
                    .ThenInclude(s => s.Procedures)
                .Include(t => t.Stages)
                    .ThenInclude(s => s.Appointment)
                .Where(t => ids.Contains(t.PatientId) && CashierConstants.PlanStatuses.Contains(t.Status))
                .AsSplitQuery()
                .ToListAsync(cancellationToken);
            var planIds = plans.Select(t => t.Id).ToList();

            // A visit is paid once, at the desk after everything (examination, imaging, minor surgery): a visit of today still
            // going on (checked in, or IN_SERVICE e.g. waiting for minor surgery) is not ready to pay yet
            var today = DateOnly.FromDateTime(ClinicClock.Today);
            var appointments = await _context.Appointments
                .AsNoTracking()
                .Include(a => a.ServiceItems)
                    .ThenInclude(s => s.Service)
                .Include(a => a.ServiceItems)
                    .ThenInclude(s => s.Variant)
                // Finished visits, and visits that ended otherwise with the exam fee or imaging on their invoice (money to give back)
                .Where(a => ids.Contains(a.PatientId)
                    && (a.Status == AppointmentConstants.CompletedStatus
                        || (!(a.AppointmentDate == today
                                && (a.Status == AppointmentConstants.CheckedInStatus || a.Status == AppointmentConstants.InServiceStatus))
                            && _context.Invoices.Any(i => i.AppointmentId == a.Id && i.TreatmentPlanId == null
                                && i.PaymentStatus != InvoiceConstants.Cancelled
                                && (i.Notes == CashierConstants.ExamFeeInvoiceNote || i.Items.Any(it => it.ImagingRequestId != null))))))
                .ToListAsync(cancellationToken);
            var appointmentIds = appointments.Select(a => a.Id).ToList();

            // By patient (a few hundred ids at most), then kept to these plans and visits here. A filter on the plan and
            // visit id lists (thousands) under an OR made SQL Server read the whole list again for every invoice
            var planIdSet = planIds.ToHashSet();
            var appointmentIdSet = appointmentIds.ToHashSet();
            var invoices = (await _context.Invoices
                    .AsNoTracking()
                    .Include(i => i.Items)
                    .Include(i => i.Payments)
                    .Where(i => ids.Contains(i.PatientId) && i.PaymentStatus != InvoiceConstants.Cancelled
                        && (i.TreatmentPlanId != null || i.AppointmentId != null))
                    .AsSplitQuery()
                    .ToListAsync(cancellationToken))
                .Where(i => i.TreatmentPlanId.HasValue
                    ? planIdSet.Contains(i.TreatmentPlanId.Value)
                    : appointmentIdSet.Contains(i.AppointmentId!.Value))
                .OrderBy(i => i.Id)
                .ToList();

            var sessionServices = await GetSessionServicesByAppointmentAsync(appointmentIds, cancellationToken);
            var examCode = await GetConfigValueAsync(ConfigKeyConstants.GeneralExamServiceCode, cancellationToken);

            var userIds = invoices
                .SelectMany(i => i.Payments)
                .SelectMany(p => new[] { p.CreatedByUserId, p.ConfirmedByUserId, p.VoidedByUserId })
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!)
                .Distinct()
                .ToList();
            var names = userIds.Count == 0
                ? new Dictionary<string, string>()
                : await _context.StaffProfiles
                    .AsNoTracking()
                    .Where(s => userIds.Contains(s.UserId))
                    .ToDictionaryAsync(s => s.UserId, s => s.FullName, cancellationToken);

            return patients.Select(patient =>
            {
                var ownPlans = plans.Where(t => t.PatientId == patient.Id).OrderBy(t => t.Id).ToList();
                var ownPlanIds = ownPlans.Select(t => t.Id).ToHashSet();
                var planInvoices = invoices.Where(i => i.TreatmentPlanId.HasValue && ownPlanIds.Contains(i.TreatmentPlanId.Value)).ToList();

                var visits = appointments
                    .Where(a => a.PatientId == patient.Id)
                    .Select(a => ToVisit(a, invoices.FirstOrDefault(i => i.TreatmentPlanId == null && i.AppointmentId == a.Id), sessionServices, examCode))
                    .Where(v => v != null)
                    .Select(v => v!)
                    .OrderBy(v => v.StartAt)
                    .ToList();
                var visitIds = visits.Select(v => v.Id).ToHashSet();
                var visitInvoices = invoices.Where(i => i.TreatmentPlanId == null && i.AppointmentId.HasValue && visitIds.Contains(i.AppointmentId.Value)).ToList();

                var account = new CashierAccountResponse
                {
                    Patient = patient,
                    Plans = ownPlans.Select(t => ToPlan(t, planInvoices.FirstOrDefault(i => i.TreatmentPlanId == t.Id))).ToList(),
                    Visits = visits,
                    Receipts = ToReceipts(patient.Id, planInvoices.Concat(visitInvoices), names)
                };
                // Each receipt line lists the items it pays for (receipt detail)
                ReceiptBreakdown.Fill(account);
                return account;
            }).ToList();
        }

        public async Task<Dictionary<long, HashSet<int>>> GetSessionServicesByAppointmentAsync(
            IReadOnlyCollection<long> appointmentIds,
            CancellationToken cancellationToken = default)
        {
            if (appointmentIds.Count == 0)
            {
                return new Dictionary<long, HashSet<int>>();
            }

            var rows = await _context.TreatmentPlanStages
                .AsNoTracking()
                .Where(s => s.AppointmentId != null
                    && appointmentIds.Contains(s.AppointmentId.Value)
                    && s.ServiceId != null
                    && s.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled)
                .Select(s => new { AppointmentId = s.AppointmentId!.Value, ServiceId = s.ServiceId!.Value })
                .ToListAsync(cancellationToken);

            return rows
                .GroupBy(x => x.AppointmentId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.ServiceId).ToHashSet());
        }

        // Plan price = estimated cost of the sessions not cancelled; a finished session adds what it cost over the estimate
        private static CashierPlanData ToPlan(TreatmentPlan plan, Invoice? invoice)
        {
            var stages = plan.Stages
                .Where(s => s.StageStatus != TreatmentPlanConstants.StageStatus.Cancelled)
                .OrderBy(s => s.StageNumber)
                .ToList();
            return new CashierPlanData
            {
                Id = plan.Id,
                PatientId = plan.PatientId,
                Name = string.IsNullOrWhiteSpace(plan.PlanName) ? $"Kế hoạch điều trị #{plan.Id}" : plan.PlanName.Trim(),
                Status = plan.Status,
                PlanPrice = stages.Count > 0 ? stages.Sum(CashierCalculator.AmountOf) : plan.EstimatedTotalCost,
                InvoiceId = invoice?.Id,
                Periods = stages.Select(s => new CashierPeriodData
                {
                    Id = s.Id,
                    Seq = s.StageNumber,
                    Name = s.StageName,
                    AppointmentId = s.AppointmentId,
                    Date = s.ActualDate ?? s.ScheduledDate,
                    Time = TimeOf(s.Appointment),
                    PlanAmount = CashierCalculator.AmountOf(s),
                    ExtraAmount = 0m,
                    Finished = s.StageStatus == TreatmentPlanConstants.StageStatus.Completed,
                    Items = s.Procedures
                        .OrderBy(p => p.SortOrder)
                        .ThenBy(p => p.Id)
                        .Select(p => new CashierVisitServiceData
                        {
                            Id = p.Id,
                            Name = p.Quantity > 1 ? $"{p.Name.Trim()} × {p.Quantity}" : p.Name.Trim(),
                            Amount = MoneyHelper.Round(p.UnitPrice * p.Quantity)
                        })
                        .ToList()
                }).ToList()
            };
        }

        // A walk-in visit: the lines of its invoice, or its booked services that are not a plan session done in it
        // Booked start of an appointment, or when the patient checked in, as clinic local HH:mm
        private static string? TimeOf(Appointment? appointment)
        {
            var time = appointment?.TimeSlotStart
                ?? (appointment?.CheckInAt is { } checkIn ? TimeOnly.FromDateTime(ClinicClock.ToClinicTime(checkIn)) : null);
            return time?.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        private static CashierVisitData? ToVisit(Appointment appointment, Invoice? invoice, Dictionary<long, HashSet<int>> sessionServices, string? examCode)
        {
            List<CashierVisitServiceData> services;
            decimal amount;
            var finished = appointment.Status == AppointmentConstants.CompletedStatus;
            if (invoice != null)
            {
                services = invoice.Items
                    .OrderBy(i => i.SortOrder)
                    .Select(i => new CashierVisitServiceData { Id = i.Id, Name = i.ServiceName, Amount = i.Amount })
                    .ToList();
                amount = invoice.FinalAmount;

                // An invoice opened for imaging during the visit gets the booked services once the visit is over
                if (finished)
                {
                    var missing = VisitCharges.MissingBookedLines(appointment, invoice, sessionServices.GetValueOrDefault(appointment.Id), examCode);
                    // Not on the invoice yet: -id of the booked service (its invoice line is made when the money is taken)
                    services.AddRange(missing.Select(s => new CashierVisitServiceData { Id = -s.Id, Name = InvoiceLineName.Of(s), Amount = s.PriceAtBooking }));
                    amount += missing.Sum(s => s.PriceAtBooking);
                }
            }
            else
            {
                services = VisitCharges.ChargedBookedLines(appointment, sessionServices.GetValueOrDefault(appointment.Id), examCode)
                    .OrderBy(s => s.Id)
                    .Select(s => new CashierVisitServiceData { Id = -s.Id, Name = InvoiceLineName.Of(s), Amount = s.PriceAtBooking })
                    .ToList();
                amount = services.Sum(s => s.Amount);
            }

            if (services.Count == 0 && amount == 0)
            {
                return null;
            }

            var time = appointment.TimeSlotStart
                ?? (appointment.CheckInAt.HasValue ? TimeOnly.FromDateTime(ClinicClock.ToClinicTime(appointment.CheckInAt.Value)) : TimeOnly.MinValue);

            return new CashierVisitData
            {
                Id = appointment.Id,
                PatientId = appointment.PatientId,
                AppointmentId = appointment.Id,
                StartAt = appointment.AppointmentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    + "T" + time.ToString("HH:mm", CultureInfo.InvariantCulture),
                InvoiceId = invoice?.Id,
                HasImaging = invoice?.Items.Any(i => i.ImagingRequestId != null) == true,
                Amount = amount,
                Finished = finished,
                Services = services
            };
        }

        private static List<CashierReceiptData> ToReceipts(int patientId, IEnumerable<Invoice> invoices, Dictionary<string, string> names)
        {
            string? NameOf(string? userId) => userId != null && names.TryGetValue(userId, out var name) ? name : null;

            return invoices
                .SelectMany(i => i.Payments.Select(p => (Invoice: i, Payment: p)))
                .GroupBy(x => ReceiptIdOf(x.Payment))
                .Select(g =>
                {
                    var rows = g.OrderBy(x => x.Payment.Id).ToList();
                    var first = rows[0].Payment;
                    return new CashierReceiptData
                    {
                        Id = g.Key,
                        PatientId = patientId,
                        Method = first.PaymentMethod,
                        Status = ReceiptStatusOf(first.PaymentStatus),
                        Ref = rows.Select(x => x.Payment.TransactionReference).FirstOrDefault(x => x != null),
                        Note = rows.Select(x => x.Payment.Notes).FirstOrDefault(x => x != null),
                        CreatedAt = first.CreatedAt,
                        ReceivedBy = NameOf(first.CreatedByUserId ?? first.ConfirmedByUserId),
                        ConfirmedBy = NameOf(first.ConfirmedByUserId),
                        ConfirmedAt = first.PaymentStatus == PaymentConstants.Confirmed ? first.PaidAt : null,
                        ConfirmedByUserId = first.ConfirmedByUserId,
                        Lines = rows.Select(x => ToLine(x.Invoice, x.Payment)).ToList(),
                        Reason = first.StatusReason,
                        VoidedBy = NameOf(first.VoidedByUserId),
                        VoidedAt = first.VoidedAt,
                        Report = first.ReportNote,
                        ReportedAt = first.ReportedAt
                    };
                })
                .OrderByDescending(r => r.CreatedAt)
                .ToList();
        }

        public static string ReceiptIdOf(Payment payment) =>
            payment.ReceiptCode ?? $"{CashierConstants.SinglePaymentPrefix}{payment.Id}";

        public static string ReceiptStatusOf(string paymentStatus) => paymentStatus switch
        {
            PaymentConstants.Confirmed => CashierConstants.ReceiptStatus.Confirmed,
            PaymentConstants.Pending => CashierConstants.ReceiptStatus.Pending,
            PaymentConstants.Voided => CashierConstants.ReceiptStatus.Voided,
            PaymentConstants.Refunded => CashierConstants.ReceiptStatus.Refunded,
            _ => CashierConstants.ReceiptStatus.Failed
        };

        // The kind is not stored: a session by its stage, otherwise by what the invoice is for
        private static CashierReceiptLineData ToLine(Invoice invoice, Payment payment)
        {
            string kind;
            if (payment.TreatmentPlanStageId.HasValue)
            {
                kind = CashierConstants.LineKind.Period;
            }
            else if (invoice.TreatmentPlanId.HasValue)
            {
                kind = CashierConstants.LineKind.Plan;
            }
            else
            {
                kind = CashierConstants.LineKind.VisitService;
            }

            return new CashierReceiptLineData
            {
                PaymentId = payment.Id,
                Kind = kind,
                PlanId = invoice.TreatmentPlanId,
                PeriodId = payment.TreatmentPlanStageId,
                VisitId = invoice.TreatmentPlanId.HasValue ? null : invoice.AppointmentId,
                Amount = payment.Amount,
                ItemIds = PaidItemsJson.Read(payment.PaidItems)
            };
        }

        public Task<TreatmentPlan?> GetTrackedPlanAsync(long planId, CancellationToken cancellationToken = default)
        {
            return _context.TreatmentPlans
                .Include(t => t.Stages)
                .FirstOrDefaultAsync(t => t.Id == planId, cancellationToken);
        }

        public Task<Invoice?> GetTrackedPlanInvoiceAsync(long planId, CancellationToken cancellationToken = default)
        {
            return InvoicesWithMoney()
                .Where(i => i.TreatmentPlanId == planId && i.PaymentStatus != InvoiceConstants.Cancelled)
                .OrderByDescending(i => i.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        public Task<Invoice?> GetTrackedVisitInvoiceAsync(long appointmentId, CancellationToken cancellationToken = default)
        {
            return InvoicesWithMoney()
                .Where(i => i.AppointmentId == appointmentId && i.TreatmentPlanId == null && i.PaymentStatus != InvoiceConstants.Cancelled)
                .OrderByDescending(i => i.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        private IQueryable<Invoice> InvoicesWithMoney() =>
            _context.Invoices
                .Include(i => i.Items)
                    .ThenInclude(it => it.TreatmentPlanStage)
                .Include(i => i.Payments)
                .Include(i => i.RefundAdjustmentRequests)
                .AsSplitQuery();

        public Task<Appointment?> GetVisitAsync(int patientId, long appointmentId, CancellationToken cancellationToken = default)
        {
            return _context.Appointments
                .AsNoTracking()
                .Include(a => a.ServiceItems)
                    .ThenInclude(s => s.Service)
                .Include(a => a.ServiceItems)
                    .ThenInclude(s => s.Variant)
                .FirstOrDefaultAsync(a => a.Id == appointmentId
                    && a.PatientId == patientId
                    && a.Status == AppointmentConstants.CompletedStatus, cancellationToken);
        }

        public async Task<List<Payment>> GetTrackedReceiptPaymentsAsync(int patientId, string receiptId, CancellationToken cancellationToken = default)
        {
            var query = _context.Payments
                .Include(p => p.Invoice)
                    .ThenInclude(i => i.Payments)
                .Include(p => p.Invoice)
                    .ThenInclude(i => i.RefundAdjustmentRequests)
                .AsSplitQuery()
                .Where(p => p.Invoice.PatientId == patientId);

            // P{id}: a payment recorded on its own, without a receipt code
            if (receiptId.StartsWith(CashierConstants.SinglePaymentPrefix, StringComparison.Ordinal)
                && !receiptId.StartsWith(CashierConstants.ReceiptCodePrefix, StringComparison.Ordinal)
                && long.TryParse(receiptId.AsSpan(CashierConstants.SinglePaymentPrefix.Length), out var paymentId))
            {
                return await query.Where(p => p.Id == paymentId && p.ReceiptCode == null).ToListAsync(cancellationToken);
            }

            return await query.Where(p => p.ReceiptCode == receiptId).OrderBy(p => p.Id).ToListAsync(cancellationToken);
        }

        public Task<List<int>> GetPatientIdsWithPaymentsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default)
        {
            return _context.Payments
                .AsNoTracking()
                .Where(p => p.CreatedAt >= from && p.CreatedAt < to)
                .Select(p => p.Invoice.PatientId)
                .Distinct()
                .ToListAsync(cancellationToken);
        }

        public async Task<CashierReceiptKeyPage> GetRecentReceiptKeysAsync(IReadOnlyCollection<int>? patientIds, string? codeSearch,
            IReadOnlyCollection<string>? paymentStatuses, bool reportedOnly, int skip, int take, CancellationToken cancellationToken = default)
        {
            var payments = _context.Payments.AsNoTracking();
            if (patientIds != null || codeSearch != null)
            {
                var ids = patientIds ?? Array.Empty<int>();
                payments = payments.Where(p => ids.Contains(p.Invoice.PatientId) || (codeSearch != null && p.ReceiptCode != null && p.ReceiptCode.Contains(codeSearch)));
            }
            if (paymentStatuses != null)
            {
                payments = payments.Where(p => paymentStatuses.Contains(p.PaymentStatus));
            }
            if (reportedOnly)
            {
                payments = payments.Where(p => p.ReportNote != null);
            }

            // Lines of one receipt share its code; a payment without a code is a receipt on its own
            var receipts = payments
                .GroupBy(p => new { p.Invoice.PatientId, p.ReceiptCode, Single = p.ReceiptCode == null ? p.Id : 0 })
                .Select(g => new
                {
                    g.Key.PatientId,
                    g.Key.ReceiptCode,
                    Id = g.Min(p => p.Id),
                    CreatedAt = g.Max(p => p.CreatedAt),
                    Waiting = g.Max(p => p.PaymentStatus == PaymentConstants.Pending ? 1 : 0)
                });
            var total = await receipts.CountAsync(cancellationToken);
            var rows = await receipts
                .OrderByDescending(r => r.Waiting)
                .ThenByDescending(r => r.CreatedAt)
                .ThenByDescending(r => r.Id)
                .Skip(skip)
                .Take(take)
                .ToListAsync(cancellationToken);
            return new CashierReceiptKeyPage
            {
                Keys = rows
                    .Select(r => new CashierReceiptKey { PatientId = r.PatientId, ReceiptId = r.ReceiptCode ?? $"{CashierConstants.SinglePaymentPrefix}{r.Id}" })
                    .ToList(),
                Total = total
            };
        }

        public Task<Dictionary<string, DateTimeOffset>> GetOpenSessionStartsAsync(CancellationToken cancellationToken = default)
        {
            return _context.CashSessions
                .AsNoTracking()
                .Where(s => s.Status == CashSessionConstants.Open)
                .ToDictionaryAsync(s => s.OpenedByUserId, s => s.OpenedAt, cancellationToken);
        }

        public Task<bool> TransactionReferenceExistsAsync(string reference, CancellationToken cancellationToken = default)
        {
            return _context.Payments.AnyAsync(p => p.TransactionReference == reference, cancellationToken);
        }

        public Task<List<Payment>> GetTrackedReceiptPaymentsByCodeAsync(string receiptCode, CancellationToken cancellationToken = default)
        {
            return _context.Payments
                .Include(p => p.Invoice)
                    .ThenInclude(i => i.Payments)
                .Include(p => p.Invoice)
                    .ThenInclude(i => i.RefundAdjustmentRequests)
                .AsSplitQuery()
                .Where(p => p.ReceiptCode == receiptCode)
                .OrderBy(p => p.Id)
                .ToListAsync(cancellationToken);
        }

        public Task<bool> BankTransactionExistsAsync(string provider, long providerTransactionId, CancellationToken cancellationToken = default)
        {
            return _context.BankTransactions.AnyAsync(t => t.Provider == provider && t.ProviderTransactionId == providerTransactionId, cancellationToken);
        }

        public async Task AddBankTransactionAsync(BankTransaction transaction, CancellationToken cancellationToken = default)
        {
            await _context.BankTransactions.AddAsync(transaction, cancellationToken);
        }

        public Task<long?> FindBookedSessionAppointmentIdAsync(long stageId, CancellationToken cancellationToken = default)
        {
            return _context.Appointments
                .AsNoTracking()
                .Where(a => a.TreatmentPlanStageId == stageId
                    && (a.Status == AppointmentConstants.InServiceStatus
                        || a.Status == AppointmentConstants.CheckedInStatus
                        || a.Status == AppointmentConstants.CompletedStatus))
                .OrderBy(a => a.Status == AppointmentConstants.InServiceStatus ? 0 : a.Status == AppointmentConstants.CheckedInStatus ? 1 : 2)
                .Select(a => (long?)a.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        public Task<long?> FindSessionAppointmentIdAsync(int patientId, int doctorId, DateOnly date, CancellationToken cancellationToken = default)
        {
            // In service first, then any visit of the day with that doctor that is still open or just finished
            return _context.Appointments
                .AsNoTracking()
                .Where(a => a.PatientId == patientId
                    && a.AppointmentDate == date
                    && a.DoctorId == doctorId
                    && (a.Status == AppointmentConstants.InServiceStatus
                        || a.Status == AppointmentConstants.CheckedInStatus
                        || a.Status == AppointmentConstants.CompletedStatus))
                .OrderBy(a => a.Status == AppointmentConstants.InServiceStatus ? 0 : a.Status == AppointmentConstants.CheckedInStatus ? 1 : 2)
                .ThenByDescending(a => a.CheckInAt)
                .Select(a => (long?)a.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        public Task<string?> GetConfigValueAsync(string key, CancellationToken cancellationToken = default) =>
            _context.SystemConfigurations.ValueOfAsync(key, cancellationToken);

        public Task<bool> ReceiptCodeExistsAsync(string code, CancellationToken cancellationToken = default)
        {
            return _context.Payments.AnyAsync(p => p.ReceiptCode == code, cancellationToken);
        }

        public Task<bool> InvoiceNumberExistsAsync(string number, CancellationToken cancellationToken = default)
        {
            return _context.Invoices.AnyAsync(i => i.InvoiceNumber == number, cancellationToken);
        }

        public async Task AddInvoiceAsync(Invoice invoice, CancellationToken cancellationToken = default)
        {
            await _context.Invoices.AddAsync(invoice, cancellationToken);
        }

        public async Task AddPaymentAsync(Payment payment, CancellationToken cancellationToken = default)
        {
            await _context.Payments.AddAsync(payment, cancellationToken);
        }

        // Held until the transaction ends: editing a waiting receipt and the SePay matcher wait for each other, then read
        // what the other saved
        public async Task LockReceiptAsync(string receiptCode, CancellationToken cancellationToken = default)
        {
            var resource = $"{CashierConstants.ReceiptLockPrefix}{receiptCode}";
            await _context.Database.ExecuteSqlInterpolatedAsync($@"
                DECLARE @result int;
                EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = {CashierConstants.ReceiptLockTimeoutMilliseconds};
                IF @result < 0 THROW 50002, 'Could not get the receipt lock.', 1;", cancellationToken);
        }

        // Held until the transaction ends: two receipts for one patient (two desks, two tabs) run one after the other; the
        // later one reads the invoice and payments the first saved, so it neither opens a second invoice nor goes over
        public async Task LockPatientAccountAsync(int patientId, CancellationToken cancellationToken = default)
        {
            var resource = $"{CashierConstants.PatientLockPrefix}{patientId}";
            await _context.Database.ExecuteSqlInterpolatedAsync($@"
                DECLARE @result int;
                EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = {CashierConstants.ReceiptLockTimeoutMilliseconds};
                IF @result < 0 THROW 50002, 'Could not get the patient account lock.', 1;", cancellationToken);
        }

        public void RemovePayment(Payment payment)
        {
            _context.Payments.Remove(payment);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default)
        {
            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
                try
                {
                    var result = await action();
                    await transaction.CommitAsync(cancellationToken);
                    return result;
                }
                catch
                {
                    await transaction.RollbackAsync(cancellationToken);
                    throw;
                }
            });
        }

        public Task<ImagingRequest?> GetTrackedImagingRequestAsync(long imagingRequestId, CancellationToken cancellationToken = default)
        {
            return _context.ImagingRequests
                .Include(r => r.Examination)
                    .ThenInclude(e => e.Appointment)
                .Include(r => r.Examination)
                    .ThenInclude(e => e.Patient)
                .Include(r => r.Service)
                .FirstOrDefaultAsync(r => r.Id == imagingRequestId, cancellationToken);
        }

        public Task<InvoiceItem?> GetTrackedImagingChargeAsync(long imagingRequestId, CancellationToken cancellationToken = default)
        {
            return _context.InvoiceItems
                .Include(it => it.Invoice)
                    .ThenInclude(i => i.Items)
                .Include(it => it.Invoice)
                    .ThenInclude(i => i.Payments)
                .Include(it => it.Invoice)
                    .ThenInclude(i => i.RefundAdjustmentRequests)
                .AsSplitQuery()
                .FirstOrDefaultAsync(it => it.ImagingRequestId == imagingRequestId
                    && it.Invoice.PaymentStatus != InvoiceConstants.Cancelled, cancellationToken);
        }



        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _context.SaveChangesAsync(cancellationToken);
        }
    }
}
