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
        public sealed record Slot(int? ServiceId, int? VariantId, decimal UnitPrice, int Quantity, decimal? FixedCost = null, decimal? RequestedCost = null);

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
                if (set > first.UnitPrice * first.Quantity) return true;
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
                    var price = first.UnitPrice * first.Quantity;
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
                }
            }

            return costs.ToList();
        }
    }
}
