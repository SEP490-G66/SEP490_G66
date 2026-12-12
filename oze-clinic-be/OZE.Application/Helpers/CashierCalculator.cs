using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Helpers
{
    /// <summary>
    /// Bộ tính toán quy tắc tài chính thuần túy cho quầy thu ngân (Cashier Calculator).
    /// Đồng bộ với logic frontend utils/cashier.js. Bệnh nhân luôn thanh toán sau khi làm: một buổi điều trị
    /// chỉ thu tiền khi đã xong, một lượt khám thu khi đã khám.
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
            // Not due yet (not done, nor the next session paid stage by stage): may only be paid ahead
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
            IReadOnlyList<DateOnly> Dates,
            IReadOnlyList<string> Statuses,
            IReadOnlyList<CashierOpenItem> Open,
            DateOnly? OwedSince);

        private static readonly string[] PaidStatuses = { CashierConstants.ReceiptStatus.Confirmed };
        private static readonly string[] HeldStatuses = { CashierConstants.ReceiptStatus.Confirmed, CashierConstants.ReceiptStatus.Pending };

        // Phát sinh of a session: only what a finished session cost over its estimate; a cheaper session keeps the planned price
        public static decimal ExtraOf(TreatmentPlanStage stage) =>
            stage.StageStatus == TreatmentPlanConstants.StageStatus.Completed && stage.ActualCost.HasValue
                ? Math.Max(0m, stage.ActualCost.Value - stage.EstimatedCost)
                : 0m;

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
<<<<<<< HEAD
=======
            // The next session to do: the only one not done yet that may be paid, and only when its service is paid stage by
            // stage (the others are paid after they are done)
            var nextId = plan.Periods.Where(p => !p.Finished).OrderBy(p => p.Seq).Select(p => (long?)p.Id).FirstOrDefault();
            // A session not done yet may be paid ahead too (the patient pays the whole plan at once), its plan part only.
            // Deposit not used yet goes to those sessions first, by seq, so the plan is never paid twice
            var depositAhead = isDeposit ? Math.Max(0m, held.Deposit - heldAlloc.DepositUsed) : 0m;
            var dueNow = new List<PeriodView>();
>>>>>>> main

            // Only a finished session takes money
            var periods = new List<PeriodView>();
            for (var i = 0; i < paidAlloc.Rows.Count; i++)
            {
                var row = paidAlloc.Rows[i];
<<<<<<< HEAD
                var due = row.Period.Finished ? row.Left : 0m;
                var ceiling = row.Period.Finished ? Math.Max(0m, heldAlloc.Rows[i].Left) : 0m;
                periods.Add(new PeriodView(row.Period, row.Paid, row.Covered, due, ceiling, ceiling > 0, PeriodStatusOf(row, ceiling)));
=======
                var heldRow = heldAlloc.Rows[i];
                var due = row.PlanDue + row.ExtraDue;
                var value = isFull ? row.ExtraDue : due;
                // Still to pay once held money counts (the status reads it: zero means a transfer is waiting)
                var heldLeft = Math.Max(0m, isFull ? heldRow.ExtraDue : heldRow.PlanDue + heldRow.ExtraDue);
                var isNext = row.Period.Id == nextId && row.Period.PrepayRequired;
                var ceiling = heldLeft;
                if (!row.Period.Finished)
                {
                    // The next session paid stage by stage keeps its whole plan part: CanDoSession counts session money only
                    var covered = isNext ? 0m : Math.Min(depositAhead, heldRow.PlanDue);
                    depositAhead -= covered;
                    // On a FULL plan the plan part goes through "Thu toàn bộ"
                    ceiling = isFull ? 0m : Math.Max(0m, heldRow.PlanDue - covered);
                }
                var moneyIn = row.Cover > 0 || row.PaidPlan + row.PaidExtra > 0 || row.DepositPlan + row.DepositExtra > 0;
                var collectable = ceiling > 0;
                periods.Add(new PeriodView(
                    row.Period,
                    row.Cover,
                    row.PaidPlan + row.PaidExtra,
                    row.DepositPlan + row.DepositExtra,
                    row.PlanDue,
                    row.ExtraDue,
                    due,
                    ceiling,
                    collectable,
                    PeriodStatusOf(row.Period.Finished, isNext, due, isFull, row.ExtraDue, value, heldLeft, moneyIn),
                    !row.Period.Finished && !isNext));
                if (collectable && !periods[^1].Ahead) dueNow.Add(periods[^1]);
>>>>>>> main
            }

            var currentDue = periods.Sum(p => p.Due);
            var currentDueHeld = periods.Sum(p => p.Ceiling);
            var allFinished = plan.Periods.All(p => p.Finished);
<<<<<<< HEAD
            // Plan money left once every session is done and paid: given back
            var refundable = allFinished && currentDue == 0 && pendingLines.Count == 0 ? paidAlloc.PlanLeft : 0m;
            var action = periods.Any(p => p.Collectable) ? CashierConstants.Action.Collect : CashierConstants.Action.View;
=======
            var refundableDeposit = isDeposit && allFinished && sumDue == 0 && pendingLines.Count == 0 ? depositLeft : 0m;
            // Paying ahead is offered at the till, the plan asks for money only for what is due now
            var hasCollectable = dueNow.Count > 0;
>>>>>>> main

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

            bool PaidAny(long planId, string kind) => lines.Any(l =>
                l.PlanId == planId && l.Kind == kind && l.Status == CashierConstants.ReceiptStatus.Confirmed && l.Amount > 0);
            var untouched = visits.Any(v => v.Ceiling > 0 && v.Remaining >= v.Visit.Amount)
                || plans.Any(p =>
                    (p.DepositToPay > 0 && !PaidAny(p.Plan.Id, CashierConstants.LineKind.Deposit))
                    || (p.FullCeiling > 0 && !PaidAny(p.Plan.Id, CashierConstants.LineKind.Full))
                    || p.Periods.Any(x => x.Period.Finished && x.Ceiling > 0 && x.Paid + x.Deposit <= 0));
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

            var visitDates = plans
                .SelectMany(p => p.Periods.Where(x => x.Period.Finished && x.Period.Date.HasValue).Select(x => x.Period.Date!.Value))
                .Concat(visits.Select(v => v.Date))
                .Where(d => d <= today)
                .ToList();
            DateOnly? lastVisit = visitDates.Count > 0 ? visitDates.Max() : null;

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

            return new PatientView(plans, visits, owed, owedHeld, pending, refundable, lastVisit, dates, statuses, open, owedSince);
        }

        // Checks of a new receipt on the data as it is now. Returns an error text, or null when the receipt may be saved.
        // Same rules as collectError of the FE; the ceilings use held money. Only a finished session or a visit takes money.
        public static string? ReceiptError(CashierAccountResponse account, IReadOnlyList<CreateReceiptLineRequest> requestLines)
        {
            if (requestLines.Count == 0) return ErrorConstants.CashierMessage.NoLines;

            var view = ComputePatient(account, DateOnly.MaxValue);
            var used = new Dictionary<string, decimal>();
            var planUsed = new Dictionary<long, decimal>();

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
                if (line.PlanId.HasValue && kind != CashierConstants.LineKind.VisitService)
                {
                    planUsed[line.PlanId.Value] = planUsed.GetValueOrDefault(line.PlanId.Value) + line.Amount;
                }
            }

            // A deposit and sessions paid ahead on one receipt: together never more than what is left of the plan
            foreach (var (planId, amount) in planUsed)
            {
                var plan = view.Plans.First(p => p.Plan.Id == planId);
                if (plan.Plan.Option == CashierConstants.Option.Deposit && amount > plan.Periods.Sum(x => x.Ceiling))
                    return ErrorConstants.CashierMessage.OverCeiling;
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

<<<<<<< HEAD
=======
            // Exam fee and imaging are paid after the visit: only what holds a session waiting at the desk is urgent before
            foreach (var plan in view.Plans.Where(p => p.DepositToPay > 0 && !p.Periods.Any(x => x.Period.Finished)
                && p.Periods.Any(x => waitingStageIds.Contains(x.Period.Id))))
                Add(CashierConstants.UrgentReason.Deposit, $"dep:{plan.Plan.Id}", plan.DepositToPay);
            foreach (var p in view.Plans.SelectMany(p => p.Periods).Where(p => p.Collectable && !p.Ahead && !p.Period.Finished && waitingStageIds.Contains(p.Period.Id)))
                Add(CashierConstants.UrgentReason.Session, $"period:{p.Period.Id}", p.Ceiling);
>>>>>>> main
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
            Statuses = view.Statuses.ToList(),
            Status = view.Statuses[0],
            Open = view.Open.ToList(),
            OwedSince = view.OwedSince,
            DebtDays = view.OwedSince.HasValue ? Math.Max(0, today.DayNumber - view.OwedSince.Value.DayNumber) : null
        };
    }
}
