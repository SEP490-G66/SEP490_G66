using OZE.Common.Constants;
using OZE.Common.Models;

namespace OZE.Application.Helpers
{
    // What each line of a receipt pays for, item by item, for the receipt detail ("Khám tổng quát & tư vấn — 150.000 ₫",
    // "Chụp X-quang quanh chóp — 200.000 ₫" instead of one line per visit).
    //   VISIT_SERVICE: the invoice lines of the visit (CashierVisitData.Services)
    //   PERIOD: the procedures the doctor did in the session, or the session itself when none are recorded
    //   PLAN (older receipts taken on a plan as a whole): the plan
    // Money is not split between the items of an invoice anywhere in the system, so a line that pays less than its items
    // cost (part of the invoice) keeps the items at their full price and is marked Partial: the page shows what was taken
    // this time (the line amount) under them.
    public static class ReceiptBreakdown
    {
        public static void Fill(CashierAccountResponse account)
        {
            foreach (var line in account.Receipts.SelectMany(r => r.Lines))
            {
                var items = ItemsOf(account, line);
                line.Items = items;
                var cost = MoneyHelper.Round(items.Sum(i => i.Amount));
                line.Partial = items.Count > 0 && MoneyHelper.Round(line.Amount) < cost;
            }
        }

        public static List<CashierReceiptItemData> ItemsOf(CashierAccountResponse account, CashierReceiptLineData line)
        {
            var plan = line.PlanId == null ? null : account.Plans.FirstOrDefault(p => p.Id == line.PlanId);
            switch (line.Kind)
            {
                case CashierConstants.LineKind.Plan:
                    return new List<CashierReceiptItemData>
                    {
                        new() { Name = plan?.Name ?? string.Empty, Amount = line.Amount }
                    };
                case CashierConstants.LineKind.Period:
                {
                    var period = plan?.Periods.FirstOrDefault(p => p.Id == line.PeriodId);
                    if (period == null)
                    {
                        return new List<CashierReceiptItemData>();
                    }

                    var amount = period.PlanAmount + period.ExtraAmount;
                    // The procedures are the session's price once it is done; while they do not add up to it (estimate,
                    // older sessions) the session is shown as one item
                    if (period.Items.Count > 0 && MoneyHelper.Round(period.Items.Sum(i => i.Amount)) == MoneyHelper.Round(amount))
                    {
                        return period.Items.Select(i => new CashierReceiptItemData { Name = i.Name, Amount = i.Amount }).ToList();
                    }

                    var name = string.IsNullOrWhiteSpace(period.Name) ? $"Đợt {period.Seq}" : period.Name.Trim();
                    return new List<CashierReceiptItemData> { new() { Name = name, Amount = amount } };
                }
                default:
                {
                    var visit = account.Visits.FirstOrDefault(v => v.Id == line.VisitId);
                    return visit == null
                        ? new List<CashierReceiptItemData>()
                        : visit.Services.Select(s => new CashierReceiptItemData { Name = s.Name, Amount = s.Amount }).ToList();
                }
            }
        }
    }
}
