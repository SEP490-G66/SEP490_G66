namespace OZE.Application.Helpers
{
    // Cost of the sessions of a treatment plan, from the price list only (the doctor does not type a cost).
    // Consecutive sessions of the same service and type are one service line ("Một dịch vụ, gồm nhiều buổi"):
    // line price = type price (or service price) × quantity, split evenly over its sessions in whole đồng,
    // the remainder on the last session.
    public static class PlanCostCalculator
    {
        // FixedCost: a session kept as it is (being treated); it keeps its cost, which is taken out of the line price first
        public sealed record Slot(int? ServiceId, int? VariantId, decimal UnitPrice, int Quantity, decimal? FixedCost = null);

        public static List<decimal> Split(IReadOnlyList<Slot> slots)
        {
            var costs = new decimal[slots.Count];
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
                    var left = Math.Max(0m, price - line.Where(i => slots[i].FixedCost != null).Sum(i => slots[i].FixedCost!.Value));
                    var share = decimal.Floor(left / priced.Count);
                    foreach (var i in priced)
                    {
                        costs[i] = share;
                    }
                    costs[priced[^1]] = left - share * (priced.Count - 1);
                }

                start = end + 1;
            }

            return costs.ToList();
        }
    }
}
