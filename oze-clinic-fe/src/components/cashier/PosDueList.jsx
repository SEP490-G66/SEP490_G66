import { Fragment } from "react";
import { money } from "@/components/reception/receptionUtils";
import { cx } from "@/utils/cx";
import { CASHIER_POS_TEXT as T } from "@/utils/messages";
import MoneyInput from "./MoneyInput";

const SubLine = ({ parts }) =>
    parts.length > 0 && (
        <span className="block text-caption text-muted">
            {parts.map((part, i) => (
                <Fragment key={part}>
                    {i > 0 && " · "}
                    <span className="whitespace-nowrap">{part}</span>
                </Fragment>
            ))}
        </span>
    );

// Khoản cần thu (what is due) or Thu trước (sessions not done yet): each row with its tick and its amount
const PosDueList = ({ ahead = false, rows, isPicked, onPick, amountOf, onAmount, errorOf }) => (
    <section className="overflow-hidden rounded-lg border border-border bg-canvas" aria-labelledby={ahead ? "pos-ahead-title" : "pos-due-title"}>
        <div className="flex flex-col gap-1 border-b border-border px-5 py-4 sm:flex-row sm:items-center sm:justify-between sm:gap-3">
            <h2 id={ahead ? "pos-ahead-title" : "pos-due-title"} className="font-heading text-heading-3 text-ink">
                {ahead ? T.AHEAD_TITLE : T.DUE_TITLE} <span className="num text-muted">({rows.length})</span>
            </h2>
            <span className="num text-body-sm text-muted">
                {ahead ? T.AHEAD_TOTAL : T.DUE_TOTAL} <b className="text-ink">{money(rows.reduce((s, r) => s + r.take, 0))}</b>
            </span>
        </div>
        <ul className="divide-y divide-border">
            {rows.map((row) => {
                const picked = isPicked(row);
                const error = picked ? errorOf(row) : null;
                const errorId = `pos-err-${row.key.replace(":", "-")}`;
                const paid = row.value - row.left;
                const held = row.left - row.take;
                return (
                    <li key={row.key} className={cx("flex flex-col gap-3 px-5 py-4 transition-colors sm:flex-row sm:items-start", picked && "bg-primary-softer")}>
                        <label className="flex min-w-0 flex-1 cursor-pointer items-start gap-3">
                            <input type="checkbox" className="mt-0.5 size-5 shrink-0 accent-primary" checked={picked} onChange={(e) => onPick(row, e.target.checked)} />
                            <span className="min-w-0">
                                <span className="block font-semibold text-ink">{row.name}</span>
                                <SubLine parts={row.sub} />
                                {paid > 0 && <span className="num mt-1 block text-caption text-muted">{T.PAID_OF(money(paid), money(row.value))}</span>}
                                {held > 0 && <span className="num mt-1 block text-caption text-warning">{T.HELD(money(held))}</span>}
                            </span>
                        </label>
                        <div className="flex items-start justify-between gap-4 pl-8 sm:justify-end sm:pl-0">
                            <div className="pt-0.5 text-right">
                                <span className="block text-caption text-muted">{ahead ? T.AHEAD_LEFT : T.LEFT}</span>
                                <span className="num block font-semibold whitespace-nowrap text-ink">{money(row.take)}</span>
                            </div>
                            <div className="w-40">
                                <div className="relative">
                                    <MoneyInput
                                        value={amountOf(row)}
                                        onChange={(amount) => onAmount(row, amount)}
                                        disabled={!picked}
                                        invalid={!!error}
                                        describedBy={error ? errorId : undefined}
                                        label={T.TAKE_LABEL(row.name)}
                                        className="pr-7"
                                    />
                                    <span className="pointer-events-none absolute top-1/2 right-3 -translate-y-1/2 text-muted" aria-hidden="true">
                                        ₫
                                    </span>
                                </div>
                                {error && (
                                    <p id={errorId} className="mt-1 text-caption text-danger">
                                        {error}
                                    </p>
                                )}
                            </div>
                        </div>
                    </li>
                );
            })}
        </ul>
    </section>
);

export default PosDueList;
