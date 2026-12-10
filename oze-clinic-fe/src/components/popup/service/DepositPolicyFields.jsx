import FormField from "@/components/ui/FormField";
import { cx } from "@/utils/cx";
import { DEPOSIT_POLICY, POLICY_OPTIONS, hasPercent, toPercent } from "@/utils/depositPolicy";

const PURPOSE_MAX = 500;

const priceFormatter = new Intl.NumberFormat("vi-VN");

// "Kiểu thu tiền" block of the service and service type forms. price: the reference price in đồng (or null).
const DepositPolicyFields = ({ idPrefix, form, errors, price, onChange }) => {
    const hasNote = form.depositPolicy !== DEPOSIT_POLICY.NONE;
    const hasDeposit = hasPercent(form.depositPolicy);
    const percent = Number(form.depositPercent);
    const amount = hasDeposit && price != null && percent > 0 ? Math.round((price * percent) / 100) : null;

    return (
        <fieldset className="flex flex-col gap-3 border-t border-border pt-4">
            <legend className="font-heading text-title text-ink">Kiểu thu tiền</legend>
            <div className="flex flex-col gap-2">
                {POLICY_OPTIONS.map((option) => (
                    <label key={option.value} className="flex cursor-pointer flex-wrap items-baseline gap-x-2 gap-y-0.5">
                        <input
                            type="radio"
                            name={`${idPrefix}-depositPolicy`}
                            className="accent-primary self-center"
                            checked={form.depositPolicy === option.value}
                            onChange={() => onChange("depositPolicy", option.value)}
                        />
                        <span className={cx("text-body-sm text-ink", form.depositPolicy === option.value && "font-semibold")}>{option.label}</span>
                        <span className="text-caption text-muted">{option.hint}</span>
                    </label>
                ))}
            </div>
            {hasDeposit && (
                <>
                    <FormField id={`${idPrefix}-depositPercent`} label="Tỷ lệ cọc (%)" required error={errors.depositPercent}>
                        <input
                            id={`${idPrefix}-depositPercent`}
                            name="depositPercent"
                            className="input num"
                            inputMode="decimal"
                            aria-invalid={Boolean(errors.depositPercent)}
                            aria-describedby={errors.depositPercent ? `${idPrefix}-depositPercent-error` : undefined}
                            value={form.depositPercent}
                            onChange={(event) => onChange("depositPercent", toPercent(event.target.value))}
                        />
                    </FormField>
                    {amount !== null && (
                        <p className="text-caption text-muted">
                            Tiền cọc: <span className="num font-semibold text-ink">{priceFormatter.format(amount)} ₫</span>
                        </p>
                    )}
                </>
            )}
            {hasNote && (
                <>
                    <FormField id={`${idPrefix}-depositPurpose`} label="Thu khi nào">
                        <textarea
                            id={`${idPrefix}-depositPurpose`}
                            name="depositPurpose"
                            className="input"
                            rows={2}
                            maxLength={PURPOSE_MAX}
                            value={form.depositPurpose}
                            onChange={(event) => onChange("depositPurpose", event.target.value)}
                        />
                    </FormField>
                </>
            )}
        </fieldset>
    );
};

export default DepositPolicyFields;
