namespace OZE.Application.Helpers
{
    // Cost of the sessions of a treatment plan. Consecutive sessions of the same service and type are one service line
    // ("Một dịch vụ, gồm nhiều buổi"): line price = type price (or service price) × quantity, from the price list.
    // A session with a cost the doctor typed keeps it; what is left of the line price is split evenly over the other
    // sessions in whole đồng, the remainder on the last one.
    public static class PlanCostCalculator
    {
        // FixedCost: a session kept as it is (being treated); it keeps its cost, which is taken out of the line price first
        // RequestedCost: the doctor's share for the session (null = an even share of what is left)
        // LinePrice: the line's price when it is not the price list's (a new version of an agreed plan keeps the money
        // agreed for the sessions still to do); null = UnitPrice x Quantity
        // KeptShare: RequestedCost is the session's share in the previous version, not a cost the doctor typed
        public sealed record Slot(int? ServiceId, int? VariantId, decimal UnitPrice, int Quantity, decimal? FixedCost = null, decimal? RequestedCost = null,
            decimal? LinePrice = null, bool KeptShare = false);

        private static decimal PriceOf(Slot first) => first.LinePrice ?? first.UnitPrice * first.Quantity;

        // The lines (first and last slot index) of consecutive sessions of the same service and type
        private static IEnumerable<(int Start, int End)> Lines(IReadOnlyList<Slot> slots)
        {
            var start = 0;
            while (start < slots.Count)
            {
                var end = start;
                while (end + 1 < slots.Count
                    && slots[end + 1].ServiceId == slots[start].ServiceId
                    && slots[end + 1].VariantId == slots[start].VariantId)
                {
                    end++;
                }
                yield return (start, end);
                start = end + 1;
            }
        }

        // True when, in some line, the kept costs and the costs the doctor typed add up to more than the line price
        public static bool OverPrice(IReadOnlyList<Slot> slots)
        {
            foreach (var (start, end) in Lines(slots))
            {
                var line = Enumerable.Range(start, end - start + 1).ToList();
                var priced = line.Where(i => slots[i].FixedCost == null).ToList();
                if (priced.Count == 0) continue;
                var first = slots[priced[0]];
                var set = line.Sum(i => slots[i].FixedCost ?? slots[i].RequestedCost ?? 0m);
                if (set > PriceOf(first)) return true;
            }
            return false;
        }

        // True when, in some line, every session has its cost (kept or typed by the doctor) and they add up to less than the
        // line price: the sessions of a service must cost the whole service, however many there are
        public static bool UnderPrice(IReadOnlyList<Slot> slots)
        {
            foreach (var (start, end) in Lines(slots))
            {
                var line = Enumerable.Range(start, end - start + 1).ToList();
                var priced = line.Where(i => slots[i].FixedCost == null).ToList();
                if (priced.Count == 0 || priced.Any(i => slots[i].RequestedCost == null) || priced.All(i => slots[i].KeptShare)) continue;
                var set = line.Sum(i => slots[i].FixedCost ?? slots[i].RequestedCost ?? 0m);
                if (set < PriceOf(slots[priced[0]])) return true;
            }
            return false;
        }

        public static List<decimal> Split(IReadOnlyList<Slot> slots)
        {
            var costs = new decimal[slots.Count];
            foreach (var (start, end) in Lines(slots))
            {
                var line = Enumerable.Range(start, end - start + 1).ToList();
                var priced = line.Where(i => slots[i].FixedCost == null).ToList();
                foreach (var i in line.Where(i => slots[i].FixedCost != null))
                {
                    costs[i] = slots[i].FixedCost!.Value;
                }

                if (priced.Count > 0)
                {
                    var first = slots[priced[0]];
                    var price = PriceOf(first);
                    foreach (var i in priced.Where(i => slots[i].RequestedCost != null))
                    {
                        costs[i] = slots[i].RequestedCost!.Value;
                    }

                    var even = priced.Where(i => slots[i].RequestedCost == null).ToList();
                    if (even.Count > 0)
                    {
                        var left = Math.Max(0m, price - line.Where(i => !even.Contains(i)).Sum(i => costs[i]));
                        var share = decimal.Floor(left / even.Count);
                        foreach (var i in even)
                        {
                            costs[i] = share;
                        }
                        costs[even[^1]] = left - share * (even.Count - 1);
                    }
                    else if (priced.All(i => slots[i].KeptShare))
                    {
                        // Every session keeps its share of the previous version and none was added: money of a session
                        // left out goes on the last one, so the line still costs what was agreed
                        var left = price - line.Sum(i => costs[i]);
                        if (left > 0)
                        {
                            costs[priced[^1]] += left;
                        }
                    }
                }
            }

            return costs.ToList();
        }
    }
}
