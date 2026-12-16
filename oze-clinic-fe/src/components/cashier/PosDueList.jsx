import { money } from "@/components/reception/receptionUtils";
import { cx } from "@/utils/cx";
import { CASHIER_POS_TEXT as T } from "@/utils/messages";
import { ITEM_STATE } from "./posRows";

// What was done in a visit, one line each with its price (exam fee, X-ray, each procedure)
export const ItemLines = ({ items }) =>
    items?.length > 0 && (
        <ul className="mt-1.5 flex flex-col gap-0.5">
            {items.map((item, i) => (
                <li key={item.key ?? `${item.name}-${i}`} className="flex justify-between gap-4 text-body-sm text-body">
                    <span className="min-w-0 break-words">{item.name}</span>
                    <span className="num shrink-0 whitespace-nowrap">{money(item.amount)}</span>
                </li>
            ))}
        </ul>
    );

// One visit on the till: its date, then every item done in it with a tick and its price; items already paid or waiting
// for a transfer are shown greyed with why. The group's tick picks all of its items still to pay.
export const PosVisitGroup = ({ group, isPicked, onPick, disabled = false, compact = false }) => {
    const due = group.items.filter((i) => i.state === ITEM_STATE.DUE);
    const picked = due.filter(isPicked);
    const all = due.length > 0 && picked.length === due.length;
    const pickedTotal = picked.reduce((s, i) => s + i.left, 0);
    const pad = compact ? "px-3" : "px-5";
    return (
        <section className="overflow-hidden rounded-lg border border-border bg-canvas" aria-label={group.name}>
            <div className={cx("flex items-center justify-between gap-3 border-b border-border bg-surface-tint py-3", pad)}>
                <label className="flex min-w-0 cursor-pointer items-center gap-3">
                    <input
                        type="checkbox"
                        className="size-5 shrink-0 accent-primary"
                        checked={all}
                        ref={(el) => el && (el.indeterminate = picked.length > 0 && !all)}
                        disabled={disabled || due.length === 0}
                        aria-label={T.PICK_ALL(group.name)}
                        onChange={(e) => due.forEach((i) => onPick(i, e.target.checked))}
                    />
                    <span className="min-w-0">
                        <span className="block font-heading text-heading-3 text-ink">{group.name}</span>
                        {group.ahead && <span className="block text-caption text-muted">{T.AHEAD_HINT}</span>}
                    </span>
                </label>
                <span className="num shrink-0 text-body-sm text-muted">
                    {T.LEFT} <b className="text-ink">{money(group.due)}</b>
                </span>
            </div>
            <ul className="divide-y divide-border">
                {group.items.map((item) => {
                    const open = item.state === ITEM_STATE.DUE;
                    const on = open && isPicked(item);
                    return (
                        <li key={item.key}>
                            <label className={cx("flex items-center gap-3 py-2.5", pad, open ? "cursor-pointer" : "text-muted", on && "bg-primary-softer")}>
                                <input
                                    type="checkbox"
                                    className="size-5 shrink-0 accent-primary"
                                    checked={on || !open}
                                    disabled={disabled || !open}
                                    onChange={(e) => onPick(item, e.target.checked)}
                                />
                                <span className="min-w-0 flex-1 break-words text-body">{item.name}</span>
                                {!open && <span className={cx("badge shrink-0", item.state === ITEM_STATE.PAID ? "badge-success" : "badge-warning")}>{T.ITEM_STATE[item.state]}</span>}
                                <span className="num shrink-0 whitespace-nowrap text-ink">{money(open ? item.left : item.amount)}</span>
                            </label>
                        </li>
                    );
                })}
            </ul>
            <div className={cx("flex items-baseline justify-between gap-3 border-t border-border py-3", pad)}>
                <span className="font-semibold text-ink">{T.PICKED_TOTAL}</span>
                <span className="num font-heading text-heading-3 font-bold whitespace-nowrap text-ink">{money(pickedTotal)}</span>
            </div>
        </section>
    );
};

// Khoản cần thu (each visit with something still to pay) or Thu trước (sessions not done yet)
const PosDueList = ({ ahead = false, groups, isPicked, onPick }) => (
    <section className="space-y-4" aria-labelledby={ahead ? "pos-ahead-title" : "pos-due-title"}>
        <div className="flex flex-col gap-1 sm:flex-row sm:items-center sm:justify-between sm:gap-3">
            <h2 id={ahead ? "pos-ahead-title" : "pos-due-title"} className="font-heading text-heading-3 text-ink">
                {ahead ? T.AHEAD_TITLE : T.DUE_TITLE} <span className="num text-muted">({groups.length})</span>
            </h2>
            <span className="num text-body-sm text-muted">
                {ahead ? T.AHEAD_TOTAL : T.DUE_TOTAL} <b className="text-ink">{money(groups.reduce((s, g) => s + g.due, 0))}</b>
            </span>
        </div>
        {groups.map((group) => (
            <PosVisitGroup key={group.key} group={group} isPicked={isPicked} onPick={onPick} />
        ))}
    </section>
);

export default PosDueList;
