using OZE.Common.Constants;
using OZE.Domain.Entities;

namespace OZE.Application.Helpers
{
    // Deposit of a treatment plan from the deposit policy of its services and variants.
    // A stage keeps only its service; the variant the doctor chose is the first line of its description ("Loại: <name>").
    public static class DepositPolicyCalculator
    {
        public const string TypeLinePrefix = "Loại: ";

        public sealed record PlanDeposit(string Policy, decimal Amount, string? Purpose);

        private sealed record StageDeposit(string Policy, decimal? Percent, string? Purpose);

        // services: by id, with their variants loaded
        public static PlanDeposit Of(IEnumerable<TreatmentPlanStage> stages, IReadOnlyDictionary<int, Service> services)
        {
            var parts = stages
                .Select(s => (Stage: s, Deposit: StageOf(s, services)))
                .Where(x => x.Deposit.Policy != DepositPolicyConstants.None && x.Deposit.Percent is > 0)
                .ToList();

            var policy = parts.Any(x => x.Deposit.Policy == DepositPolicyConstants.Required)
                ? DepositPolicyConstants.Required
                : parts.Count > 0 ? DepositPolicyConstants.Allowed : DepositPolicyConstants.None;

            var amount = parts.Sum(x => Math.Round(x.Stage.EstimatedCost * x.Deposit.Percent!.Value / 100m, 0, MidpointRounding.AwayFromZero));

            var purposes = parts
                .Select(x => x.Deposit.Purpose)
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p!.Trim())
                .Distinct()
                .ToList();

            return new PlanDeposit(policy, amount, purposes.Count > 0 ? string.Join("; ", purposes) : null);
        }

        // The policy of the service (or chosen variant) of one session
        public static string PolicyOf(TreatmentPlanStage stage, IReadOnlyDictionary<int, Service> services) =>
            StageOf(stage, services).Policy;

        private static StageDeposit StageOf(TreatmentPlanStage stage, IReadOnlyDictionary<int, Service> services)
        {
            if (stage.ServiceId is not int serviceId || !services.TryGetValue(serviceId, out var service))
            {
                return new StageDeposit(DepositPolicyConstants.None, null, null);
            }

            var variantName = VariantNameOf(stage.Description);
            var variant = variantName == null
                ? null
                : service.Variants.FirstOrDefault(v => string.Equals(v.VariantName.Trim(), variantName, StringComparison.OrdinalIgnoreCase));

            return variant != null
                ? new StageDeposit(variant.DepositPolicy, variant.DepositPercent, variant.DepositPurpose)
                : new StageDeposit(service.DepositPolicy, service.DepositPercent, service.DepositPurpose);
        }

        private static string? VariantNameOf(string? description)
        {
            var first = (description ?? string.Empty).Split('\n')[0].Trim();
            return first.StartsWith(TypeLinePrefix, StringComparison.Ordinal) ? first[TypeLinePrefix.Length..].Trim() : null;
        }
    }
}
