import { Banknote, QrCode } from "lucide-react";
import { money } from "@/components/reception/receptionUtils";
import { METHOD } from "@/utils/cashier";
import { cx } from "@/utils/cx";
import { CASHIER_POS_TEXT as T } from "@/utils/messages";
import { amountError } from "./posRows";

const METHODS = [
    { value: METHOD.CASH, icon: Banknote },
    { value: METHOD.BANK_TRANSFER, icon: QrCode },
];

// The pay button names the amount and the method
const PayButton = ({ checkout, className }) => (
    <button type="button" className={cx("btn btn-primary btn-lg w-full", className)} disabled={checkout.blocked} onClick={checkout.onPay}>
        {T.PAY(checkout.valid ? money(checkout.total) : "—", T.METHOD_SHORT[checkout.method])}
    </button>
);

// Thu lần này: the panel beside the list on wide screens
export const PosCheckoutPanel = ({ checkout }) => (
    <aside className="hidden rounded-lg border border-border bg-canvas p-5 xl:sticky xl:top-4 xl:block" aria-labelledby="pos-checkout-title">
        <h2 id="pos-checkout-title" className="font-heading text-heading-3 text-ink">
            {T.CHECKOUT}
        </h2>
        {checkout.lines.length > 0 && (
            <dl className="mt-4 space-y-2 text-body-sm">
                {checkout.lines.map((l) => (
                    <div key={l.key} className="flex justify-between gap-4">
                        <dt className="min-w-0 truncate text-muted">{l.short}</dt>
                        <dd className="num m-0 text-ink">{amountError(l, l.amount) ? "—" : money(l.amount)}</dd>
                    </div>
                ))}
            </dl>
        )}
        <div className={cx("border-border", checkout.lines.length > 0 && "mt-4 border-t pt-4")}>
            <span className="block text-caption text-muted">{T.TOTAL}</span>
            <span className="stat-value block">{checkout.valid ? money(checkout.total) : "—"}</span>
        </div>
        <fieldset className="mt-5">
            <legend className="label label-required mb-2">{T.METHOD}</legend>
            <div className="grid gap-2">
                {METHODS.map(({ value, icon: Icon }) => (
                    <label
                        key={value}
                        className="flex min-h-11 cursor-pointer items-center gap-2.5 rounded-md border border-border-strong bg-canvas px-3 py-2.5 text-ink hover:border-primary has-[:checked]:border-primary has-[:checked]:bg-primary-softer has-[:checked]:shadow-[inset_0_0_0_1px_var(--color-primary)]"
                    >
                        <input type="radio" name="pos-method" className="size-4 accent-primary" checked={checkout.method === value} onChange={() => checkout.onMethod(value)} />
                        <Icon className="size-4 text-muted" aria-hidden="true" />
                        <span className="font-medium">{T.METHODS[value]}</span>
                    </label>
                ))}
            </div>
        </fieldset>
        <div className="mt-5">
            <PayButton checkout={checkout} />
        </div>
    </aside>
);

// The same panel as a bar stuck to the bottom of narrower screens
export const PosCheckoutBar = ({ checkout }) => (
    <div className="sticky bottom-0 z-20 -mx-6 border-t border-border bg-canvas px-6 pt-3 pb-4 shadow-lg xl:hidden">
        <div className="mb-3 flex flex-wrap items-center justify-between gap-3">
            <span>
                <span className="block text-caption text-muted">{T.TOTAL}</span>
                <span className="num font-heading text-heading-2 text-ink">{checkout.valid ? money(checkout.total) : "—"}</span>
            </span>
            <span className="inline-flex gap-1 rounded-lg bg-surface-muted p-1" role="radiogroup" aria-label={T.METHOD}>
                {METHODS.map(({ value, icon: Icon }) => (
                    <label
                        key={value}
                        className="inline-flex h-9 cursor-pointer items-center gap-1.5 rounded-md px-3 font-medium text-muted has-[:checked]:bg-canvas has-[:checked]:text-ink has-[:checked]:shadow-sm"
                    >
                        <input type="radio" name="pos-method-bar" className="sr-only" checked={checkout.method === value} onChange={() => checkout.onMethod(value)} />
                        <Icon className="size-4" aria-hidden="true" />
                        {T.METHOD_SHORT[value]}
                    </label>
                ))}
            </span>
        </div>
        <PayButton checkout={checkout} />
    </div>
);
