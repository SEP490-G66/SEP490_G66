using System.Globalization;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Helpers
{
    /// <summary>
    /// Bộ tính toán quy tắc tài chính thuần túy cho quầy thu ngân (Cashier Calculator).
    /// Đồng bộ với logic frontend utils/cashier.js. Một buổi điều trị đến hạn thu khi đã xong, một lượt khám khi đã khám;
    /// buổi chưa làm vẫn thu trước được nếu bệnh nhân muốn trả trước (không tính là nợ).
    /// </summary>
    public static class CashierCalculator
    {
        public sealed record Line(string Kind, long? PlanId, long? PeriodId, long? VisitId, decimal Amount, string Status);

        // Paid: PERIOD money on the session; Covered: plan money (paid on the plan as a whole) used for it
        public sealed record PeriodView(
            CashierPeriodData Period,
            decimal Paid,
            decimal Covered,
            decimal Due,
            decimal Ceiling,
            bool Collectable,
            string Status,
            // Not done yet: may be paid ahead, never owed
            bool Ahead);

        public sealed record PlanView(
            CashierPlanData Plan,
            IReadOnlyList<PeriodView> Periods,
            decimal PaidTotal,
            decimal Pending,
            decimal CurrentDue,
            decimal CurrentDueHeld,
            decimal Refundable,
            bool HasUnfinished,
            string Action,
            DateOnly? OwedSince);

        public sealed record VisitView(CashierVisitData Visit, DateOnly Date, decimal Remaining, decimal Ceiling, DateOnly? OwedSince);

        public sealed record PatientView(
            IReadOnlyList<PlanView> Plans,
            IReadOnlyList<VisitView> Visits,
            decimal Owed,
            decimal OwedHeld,
            decimal Pending,
            decimal Refundable,
            DateOnly? LastVisit,
            string? LastVisitAt,
            IReadOnlyList<DateOnly> Dates,
            IReadOnlyList<string> Statuses,
            IReadOnlyList<CashierOpenItem> Open,
            DateOnly? OwedSince);

        private static readonly string[] PaidStatuses = { CashierConstants.ReceiptStatus.Confirmed };
        private static readonly string[] HeldStatuses = { CashierConstants.ReceiptStatus.Confirmed, CashierConstants.ReceiptStatus.Pending };

        // What a session costs: once done, its actual cost (the sum of its procedures); before, the plan's estimate
        public static decimal AmountOf(TreatmentPlanStage stage) =>
            stage.StageStatus == TreatmentPlanConstants.StageStatus.Completed && stage.ActualCost.HasValue
                ? stage.ActualCost.Value
                : stage.EstimatedCost;

        // What a session charges, item by item: its share of the plan (the session itself, Id = -stage id), then its
        // procedures. The share is what the procedures do not add up to, so the items always cost what the session costs.
        // Empty when no procedure is recorded: the session is then one item.
        public static List<CashierVisitServiceData> SessionItems(TreatmentPlanStage stage)
        {
            var items = stage.Procedures
                .OrderBy(p => p.SortOrder)
                .ThenBy(p => p.Id)
                .Select(p => new CashierVisitServiceData
                {
                    Id = p.Id,
                    Name = p.Quantity > 1 ? $"{p.Name.Trim()} × {p.Quantity}" : p.Name.Trim(),
                    Amount = MoneyHelper.Round(p.UnitPrice * p.Quantity)
                })
                .ToList();
            var share = MoneyHelper.Round(AmountOf(stage)) - items.Sum(i => i.Amount);
            if (items.Count > 0 && share > 0)
            {
                var name = string.IsNullOrWhiteSpace(stage.StageName) ? $"Đợt {stage.StageNumber}" : stage.StageName.Trim();
                items.Insert(0, new CashierVisitServiceData { Id = -stage.Id, Name = name, Amount = share });
            }
            return items;
        }

        public static List<Line> LinesOf(IEnumerable<CashierReceiptData> receipts) =>
            receipts.SelectMany(r => r.Lines.Select(l => new Line(l.Kind, l.PlanId, l.PeriodId, l.VisitId, l.Amount, r.Status))).ToList();

        private sealed record Totals(decimal Plan, Dictionary<long, decimal> PeriodPaid);

        private sealed record Row(CashierPeriodData Period, decimal Paid, decimal Covered, decimal Left);

        private static Totals TotalsOf(CashierPlanData plan, IEnumerable<Line> lines, string[] statuses)
        {
            var own = lines.Where(l => l.PlanId == plan.Id && statuses.Contains(l.Status)).ToList();
            var periodPaid = new Dictionary<long, decimal>();
            foreach (var line in own.Where(l => l.Kind == CashierConstants.LineKind.Period && l.PeriodId.HasValue))
            {
                periodPaid[line.PeriodId!.Value] = periodPaid.GetValueOrDefault(line.PeriodId.Value) + line.Amount;
            }

            return new Totals(own.Where(l => l.Kind == CashierConstants.LineKind.Plan).Sum(l => l.Amount), periodPaid);
        }

        // Where the money of a plan lands, session by session (by seq): PERIOD lines on the session first, then on a
        // finished session the plan money still left. Left = what the session still costs after both.
        private static (List<Row> Rows, decimal PlanLeft) Allocate(CashierPlanData plan, Totals totals)
        {
            var planLeft = totals.Plan;
            var rows = new List<Row>();
            foreach (var p in plan.Periods.OrderBy(x => x.Seq))
            {
                var total = p.PlanAmount + p.ExtraAmount;
                var paid = Math.Min(totals.PeriodPaid.GetValueOrDefault(p.Id), total);
                var covered = p.Finished ? Math.Min(planLeft, total - paid) : 0m;
                planLeft -= covered;
                rows.Add(new Row(p, paid, covered, total - paid - covered));
            }
            return (rows, planLeft);
        }

        private static decimal PeriodPaidOf(CashierPlanData plan, IEnumerable<Line> lines, long periodId) =>
            lines.Where(l => l.PlanId == plan.Id && l.Kind == CashierConstants.LineKind.Period && l.PeriodId == periodId && PaidStatuses.Contains(l.Status))
                .Sum(l => l.Amount);

        private static string PeriodStatusOf(Row row, decimal ceiling)
        {
            if (!row.Period.Finished)
            {
                return row.Left == 0 && row.Paid > 0 ? CashierConstants.PeriodStatus.Paid : CashierConstants.PeriodStatus.NotYet;
            }
            if (row.Left == 0) return CashierConstants.PeriodStatus.Paid;
            if (ceiling == 0) return CashierConstants.PeriodStatus.Pending;
            if (row.Paid + row.Covered > 0) return CashierConstants.PeriodStatus.Partial;
            return CashierConstants.PeriodStatus.Due;
        }

        public static PlanView ComputePlan(CashierPlanData plan, IReadOnlyList<Line> lines)
        {
            var paidAlloc = Allocate(plan, TotalsOf(plan, lines, PaidStatuses));
            var heldAlloc = Allocate(plan, TotalsOf(plan, lines, HeldStatuses));
            var pendingLines = lines.Where(l => l.PlanId == plan.Id && l.Status == CashierConstants.ReceiptStatus.Pending).ToList();

            // A finished session is due; one not done yet may be paid ahead, its planned price. Plan money not used yet
            // (older receipts) goes to those sessions first, by seq, so nothing is paid twice
            var planAhead = heldAlloc.PlanLeft;
            var periods = new List<PeriodView>();
            for (var i = 0; i < paidAlloc.Rows.Count; i++)
            {
                var row = paidAlloc.Rows[i];
                var heldLeft = Math.Max(0m, heldAlloc.Rows[i].Left);
                if (row.Period.Finished)
                {
                    periods.Add(new PeriodView(row.Period, row.Paid, row.Covered, row.Left, heldLeft, heldLeft > 0, PeriodStatusOf(row, heldLeft), false));
                    continue;
                }
                var fromPlan = Math.Min(planAhead, heldLeft);
                planAhead -= fromPlan;
                var ceiling = heldLeft - fromPlan;
                periods.Add(new PeriodView(row.Period, row.Paid, row.Covered, 0m, ceiling, ceiling > 0, PeriodStatusOf(row, ceiling), true));
            }

            var currentDue = periods.Sum(p => p.Due);
            // Owed counts what is due only, never what may be paid ahead
            var currentDueHeld = periods.Where(p => !p.Ahead).Sum(p => p.Ceiling);
            var allFinished = plan.Periods.All(p => p.Finished);
            // Money left once every session is done and paid: plan money not used, and what was paid ahead over a
            // session that cost less than planned
            var overpaid = plan.Periods.Sum(p => Math.Max(0m, PeriodPaidOf(plan, lines, p.Id) - (p.PlanAmount + p.ExtraAmount)));
            var refundable = allFinished && currentDue == 0 && pendingLines.Count == 0 ? paidAlloc.PlanLeft + overpaid : 0m;
            var action = periods.Any(p => p.Collectable && !p.Ahead) ? CashierConstants.Action.Collect : CashierConstants.Action.View;

            // Since when the confirmed debt of the plan runs: the earliest finished session still owing
            var owedDates = periods
                .Where(p => p.Due > 0 && p.Period.Date.HasValue)
                .Select(p => p.Period.Date!.Value)
                .ToList();
            DateOnly? owedSince = currentDue > 0 && owedDates.Count > 0 ? owedDates.Min() : null;

            return new PlanView(
                plan,
                periods,
                lines.Where(l => l.PlanId == plan.Id && l.Status == CashierConstants.ReceiptStatus.Confirmed).Sum(l => l.Amount),
                pendingLines.Sum(l => l.Amount),
                currentDue,
                currentDueHeld,
                refundable,
                !allFinished,
                action,
                owedSince);
        }

        // A walk-in visit: remaining by paid money, ceiling by held money, for the visit as a whole
        public static VisitView ComputeVisit(CashierVisitData visit, IReadOnlyList<Line> lines)
        {
            var own = lines.Where(l => l.Kind == CashierConstants.LineKind.VisitService && l.VisitId == visit.Id).ToList();
            var paid = own.Where(l => PaidStatuses.Contains(l.Status)).Sum(l => l.Amount);
            var held = own.Where(l => HeldStatuses.Contains(l.Status)).Sum(l => l.Amount);
            var date = DateOnly.TryParse(visit.StartAt.Length >= 10 ? visit.StartAt[..10] : visit.StartAt, out var d) ? d : DateOnly.MinValue;
            var remaining = Math.Max(0m, visit.Amount - paid);
            DateOnly? owedSince = remaining > 0 && date != DateOnly.MinValue ? date : null;
            return new VisitView(visit, date, remaining, Math.Max(0m, visit.Amount - held), owedSince);
        }

        // Thanh toán status, item by item among what may be collected now: Chưa thu while one of them has no confirmed
        // money yet; once each has some, Đã thanh toán (what is still short shows in Công nợ, Thu tiền stays offered);
        // Chờ xác nhận when only a transfer is left to confirm
        public static string StatusOf(IReadOnlyList<PlanView> plans, IReadOnlyList<VisitView> visits, IReadOnlyList<Line> lines, decimal owedHeld, decimal pending)
        {
            if (owedHeld <= 0) return pending > 0 ? CashierConstants.PatientStatus.Pending : CashierConstants.PatientStatus.Settled;

            var untouched = visits.Any(v => v.Ceiling > 0 && v.Remaining >= v.Visit.Amount)
                || plans.Any(p => p.Periods.Any(x => x.Period.Finished && x.Ceiling > 0 && x.Paid + x.Covered <= 0));
            return untouched ? CashierConstants.PatientStatus.Owed : CashierConstants.PatientStatus.Settled;
        }

        // One patient with all plans and walk-ins worked out
        public static PatientView ComputePatient(CashierAccountResponse account, DateOnly today)
        {
            var lines = LinesOf(account.Receipts);
            var plans = account.Plans.Select(p => ComputePlan(p, lines)).ToList();
            var visits = account.Visits.Select(v => ComputeVisit(v, lines)).ToList();

            var owed = plans.Sum(p => p.CurrentDue) + visits.Sum(v => v.Remaining);
            var owedHeld = plans.Sum(p => p.CurrentDueHeld) + visits.Sum(v => v.Ceiling);
            var pending = lines.Where(l => l.Status == CashierConstants.ReceiptStatus.Pending).Sum(l => l.Amount);
            var refundable = plans.Sum(p => p.Refundable);

            // Last visit with its time: a finished session (its appointment's time) or a walk-in visit (its start)
            var visitTimes = plans
                .SelectMany(p => p.Periods.Where(x => x.Period.Finished && x.Period.Date.HasValue).Select(x => (Date: x.Period.Date!.Value, x.Period.Time)))
                .Concat(visits.Select(v => (v.Date, Time: v.Visit.StartAt.Length >= 16 ? v.Visit.StartAt.Substring(11, 5) : (string?)null)))
                .Where(x => x.Date <= today)
                .OrderByDescending(x => x.Date)
                .ThenByDescending(x => x.Time)
                .ToList();
            DateOnly? lastVisit = visitTimes.Count > 0 ? visitTimes[0].Date : null;
            var lastVisitAt = visitTimes.Count > 0
                ? visitTimes[0].Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + (visitTimes[0].Time is { } t ? $"T{t}" : "")
                : null;

            var statuses = new List<string> { StatusOf(plans, visits, lines, owedHeld, pending) };

            // Plans by name, walk-in visits by the services done in them
            static CashierOpenItem VisitItem(VisitView v) => new()
            {
                Kind = "visit",
                Label = string.Join(", ", v.Visit.Services.Select(s => s.Name).Where(n => !string.IsNullOrWhiteSpace(n))),
                Date = v.Date
            };
            var open = plans
                .Where(p => p.CurrentDue > 0 || p.HasUnfinished)
                .Select(p => new CashierOpenItem { Kind = "plan", Label = p.Plan.Name, Date = p.Periods.Select(x => x.Period.Date).Where(d => d.HasValue).Min() })
                .Concat(visits.Where(v => v.Remaining > 0).OrderByDescending(v => v.Date).Select(VisitItem))
                .ToList();
            // Nothing left to pay: still say what the patient had done, the latest plan or else the latest visit
            if (open.Count == 0 && plans.Count > 0)
            {
                var latest = plans.OrderByDescending(p => p.Plan.Id).First();
                open.Add(new CashierOpenItem { Kind = "plan", Label = latest.Plan.Name });
            }
            else if (open.Count == 0 && visits.Count > 0)
            {
                open.Add(VisitItem(visits.OrderByDescending(v => v.Date).First()));
            }

            var dates = plans
                .SelectMany(p => p.Periods.Where(x => x.Period.Date.HasValue).Select(x => x.Period.Date!.Value))
                .Concat(visits.Select(v => v.Date))
                .Distinct()
                .ToList();

            var owedDates = plans.Where(p => p.CurrentDue > 0).Select(p => p.OwedSince)
                .Concat(visits.Where(v => v.Remaining > 0).Select(v => v.OwedSince))
                .Where(d => d.HasValue)
                .Select(d => d!.Value)
                .ToList();
            DateOnly? owedSince = owedDates.Count > 0 ? owedDates.Min() : null;

            return new PatientView(plans, visits, owed, owedHeld, pending, refundable, lastVisit, lastVisitAt, dates, statuses, open, owedSince);
        }

        // Checks of a new receipt on the data as it is now. Returns an error text, or null when the receipt may be saved.
        // Same rules as collectError of the FE; the ceilings use held money. A session not done yet takes its planned price ahead.
        public static string? ReceiptError(CashierAccountResponse account, IReadOnlyList<CreateReceiptLineRequest> requestLines)
        {
            if (requestLines.Count == 0) return ErrorConstants.CashierMessage.NoLines;

            var view = ComputePatient(account, DateOnly.MaxValue);
            var used = new Dictionary<string, decimal>();

            foreach (var line in requestLines)
            {
                if (line.Amount <= 0 || line.Amount != decimal.Truncate(line.Amount)) return ErrorConstants.CashierMessage.AmountInvalid;

                string key;
                decimal ceiling;
                var kind = line.Kind?.Trim().ToUpperInvariant() ?? string.Empty;

                if (kind == CashierConstants.LineKind.Period)
                {
                    var plan = view.Plans.FirstOrDefault(p => p.Plan.Id == line.PlanId);
                    if (plan == null) return ErrorConstants.CashierMessage.WrongPatient;

                    var period = plan.Periods.FirstOrDefault(x => x.Period.Id == line.PeriodId);
                    if (period == null) return ErrorConstants.CashierMessage.WrongPlan;
                    if (!period.Collectable) return ErrorConstants.CashierMessage.NotCollectable;
                    key = $"period:{period.Period.Id}";
                    ceiling = period.Ceiling;
                }
                else if (kind == CashierConstants.LineKind.VisitService)
                {
                    var visit = view.Visits.FirstOrDefault(v => v.Visit.Id == line.VisitId);
                    if (visit == null) return ErrorConstants.CashierMessage.WrongPatient;
                    key = $"visit:{visit.Visit.Id}";
                    ceiling = visit.Ceiling;
                }
                else
                {
                    return ErrorConstants.CashierMessage.KindInvalid;
                }

                var total = used.GetValueOrDefault(key) + line.Amount;
                if (total > ceiling) return ErrorConstants.CashierMessage.OverCeiling;
                used[key] = total;
            }

            return null;
        }

        // The items picked on each line (ItemIds): each one belongs to that visit or session, is picked once, is not on
        // another receipt that is paid or waiting, and the line takes exactly their prices (what is left of them)
        public static string? ItemsError(CashierAccountResponse account, IReadOnlyList<CreateReceiptLineRequest> requestLines)
        {
            var active = account.Receipts
                .Where(r => r.Status == CashierConstants.ReceiptStatus.Confirmed || r.Status == CashierConstants.ReceiptStatus.Pending)
                .SelectMany(r => r.Lines)
                .ToList();
            var picked = new HashSet<string>();

            foreach (var line in requestLines)
            {
                if (line.ItemIds is not { Count: > 0 }) continue;
                var kind = line.Kind?.Trim().ToUpperInvariant() ?? string.Empty;
                List<CashierVisitServiceData> items;
                List<CashierReceiptLineData> paidLines;
                if (kind == CashierConstants.LineKind.VisitService)
                {
                    items = account.Visits.FirstOrDefault(v => v.Id == line.VisitId)?.Services ?? new();
                    paidLines = active.Where(l => l.Kind == CashierConstants.LineKind.VisitService && l.VisitId == line.VisitId).ToList();
                }
                else if (kind == CashierConstants.LineKind.Period)
                {
                    items = account.Plans.FirstOrDefault(p => p.Id == line.PlanId)?.Periods.FirstOrDefault(x => x.Id == line.PeriodId)?.Items ?? new();
                    paidLines = active.Where(l => l.Kind == CashierConstants.LineKind.Period && l.PeriodId == line.PeriodId).ToList();
                }
                else
                {
                    return ErrorConstants.CashierMessage.KindInvalid;
                }

                var paidIds = paidLines.SelectMany(l => l.ItemIds).ToHashSet();
                // Older receipts paid by amount only cover the items in order
                var covered = paidLines.Where(l => l.ItemIds.Count == 0).Sum(l => l.Amount);
                decimal expected = 0;
                foreach (var item in items.Where(i => !paidIds.Contains(i.Id)))
                {
                    var take = Math.Min(item.Amount, covered);
                    covered -= take;
                    if (!line.ItemIds.Contains(item.Id)) continue;
                    if (item.Amount - take <= 0) return ErrorConstants.CashierMessage.ItemAlreadyPaid;
                    expected += item.Amount - take;
                }

                foreach (var id in line.ItemIds)
                {
                    if (!picked.Add($"{kind}:{id}")) return ErrorConstants.CashierMessage.ItemAlreadyPaid;
                    if (paidIds.Contains(id)) return ErrorConstants.CashierMessage.ItemAlreadyPaid;
                    if (items.All(i => i.Id != id)) return ErrorConstants.CashierMessage.ItemNotOnLine;
                }

                if (line.Amount != expected) return ErrorConstants.CashierMessage.ItemAmountMismatch;
            }

            return null;
        }

        public static CashierPatientSummaryResponse ToSummary(CashierPatientInfo patient, PatientView view) => new()
        {
            Id = patient.Id,
            Code = patient.Code,
            Name = patient.Name,
            Phone = patient.Phone,
            Owed = view.Owed,
            OwedHeld = view.OwedHeld,
            Pending = view.Pending,
            Refundable = view.Refundable,
            LastVisit = view.LastVisit,
            LastVisitAt = view.LastVisitAt,
            Statuses = view.Statuses.ToList(),
            Status = view.Statuses[0],
            Open = view.Open.ToList()
        };

        public sealed record UrgentView(decimal Amount, IReadOnlyList<string> Reasons, IReadOnlyList<string> Keys);

        // Cần thu ngay: what the patient at the desk must pay today, a visit or a session finished today
        public static UrgentView? Urgent(PatientView view, DateOnly today)
        {
            var reasons = new List<string>();
            var keys = new List<string>();
            var amount = 0m;
            void Add(string reason, string key, decimal ceiling)
            {
                if (!reasons.Contains(reason)) reasons.Add(reason);
                keys.Add(key);
                amount += ceiling;
            }

            foreach (var v in view.Visits.Where(v => v.Visit.Finished && v.Date == today && v.Ceiling > 0))
                Add(CashierConstants.UrgentReason.Finished, $"visit:{v.Visit.Id}", v.Ceiling);
            foreach (var p in view.Plans.SelectMany(p => p.Periods).Where(p => p.Collectable && p.Period.Finished && p.Period.Date == today))
                Add(CashierConstants.UrgentReason.Finished, $"period:{p.Period.Id}", p.Ceiling);

            return keys.Count == 0 ? null : new UrgentView(amount, reasons, keys);
        }

        public static CashierDebtItemResponse ToDebtItem(CashierPatientInfo patient, PatientView view, DateOnly today) => new()
        {
            Id = patient.Id,
            Code = patient.Code,
            Name = patient.Name,
            Phone = patient.Phone,
            Owed = view.Owed,
            OwedHeld = view.OwedHeld,
            Pending = view.Pending,
            Refundable = view.Refundable,
            LastVisit = view.LastVisit,
            LastVisitAt = view.LastVisitAt,
            Statuses = view.Statuses.ToList(),
            Status = view.Statuses[0],
            Open = view.Open.ToList(),
            OwedSince = view.OwedSince,
            DebtDays = view.OwedSince.HasValue ? Math.Max(0, today.DayNumber - view.OwedSince.Value.DayNumber) : null
        };
    }
}
