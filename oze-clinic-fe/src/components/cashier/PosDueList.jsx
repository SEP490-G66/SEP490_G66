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

// "Buổi điều trị 04/01/2027 · Cấy trụ Implant" → caption "Buổi điều trị 04/01/2027", title "Cấy trụ Implant"
const splitName = (name) => {
    const at = name.indexOf(" · ");
    return at < 0 ? { caption: "", title: name } : { caption: name.slice(0, at), title: name.slice(at + 3) };
};

// One visit on the till: its date, then every item done in it with a tick and its price; items already paid or waiting
// for a transfer are shown greyed with why. The group's tick picks all of its items still to pay. A session that is one
// item of the same name shows just its header.
export const PosVisitGroup = ({ group, isPicked, onPick, disabled = false, compact = false, flat = false }) => {
    const due = group.items.filter((i) => i.state === ITEM_STATE.DUE);
    const picked = due.filter(isPicked);
    const all = due.length > 0 && picked.length === due.length;
    const pickedTotal = picked.reduce((s, i) => s + i.left, 0);
    const pad = compact ? "px-3" : flat ? "px-3" : "px-5";
    const { caption, title } = splitName(group.name);
    const single = group.items.length === 1 && group.items[0].name === title;
    return (
        <section
            className={cx(
                "overflow-hidden transition-colors",
                flat
                    ? "rounded-lg"
                    : cx("rounded-xl border bg-canvas", all ? "border-primary" : group.ahead ? "border-dashed border-border" : "border-border"),
            )}
            aria-label={group.name}
        >
            <label className={cx("flex cursor-pointer items-center gap-4", flat ? "py-3" : "py-4", pad, all && "bg-primary-softer")}>
                <input
                    type="checkbox"
                    className="size-5 shrink-0 accent-primary"
                    checked={all}
                    ref={(el) => el && (el.indeterminate = picked.length > 0 && !all)}
                    disabled={disabled || due.length === 0}
                    aria-label={T.PICK_ALL(group.name)}
                    onChange={(e) => due.forEach((i) => onPick(i, e.target.checked))}
                />
                <span className="min-w-0 flex-1">
                    <span className="flex flex-wrap items-center gap-x-2 gap-y-1">
                        {caption && <span className="num text-caption text-muted">{caption}</span>}
                        <span className={cx("badge", T.DONE_STATE[group.ahead ? "NOT_DONE" : "DONE"][1])}>
                            {T.DONE_STATE[group.ahead ? "NOT_DONE" : "DONE"][0]}
                        </span>
                    </span>
                    <span className="block font-semibold break-words text-ink">{title}</span>
                </span>
                <span className="flex shrink-0 flex-col items-end">
                    <span className="text-caption text-muted">{T.LEFT}</span>
                    <span className="num font-heading text-heading-3 font-bold whitespace-nowrap text-ink">{money(group.due)}</span>
                </span>
            </label>
            {!single && (
                <ul className="divide-y divide-border border-t border-border">
                    {group.items.map((item) => {
                        const open = item.state === ITEM_STATE.DUE;
                        const on = open && isPicked(item);
                        return (
                            <li key={item.key}>
                                <label className={cx("flex items-center gap-3 py-2.5", pad, open ? "cursor-pointer" : "text-muted", on && "bg-primary-softer/60")}>
                                    <input
                                        type="checkbox"
                                        className="size-4 shrink-0 accent-primary"
                                        checked={on || !open}
                                        disabled={disabled || !open}
                                        onChange={(e) => onPick(item, e.target.checked)}
                                    />
                                    <span className="min-w-0 flex-1 break-words text-body-sm text-body">{item.name}</span>
                                    {!open && <span className={cx("badge shrink-0", item.state === ITEM_STATE.PAID ? "badge-success" : "badge-warning")}>{T.ITEM_STATE[item.state]}</span>}
                                    <span className="num shrink-0 text-body-sm whitespace-nowrap text-ink">{money(open ? item.left : item.amount)}</span>
                                </label>
                            </li>
                        );
                    })}
                </ul>
            )}
            {single && group.items[0].state !== ITEM_STATE.DUE && (
                <div className={cx("border-t border-border py-2.5", pad)}>
                    <span className={cx("badge", group.items[0].state === ITEM_STATE.PAID ? "badge-success" : "badge-warning")}>{T.ITEM_STATE[group.items[0].state]}</span>
                </div>
            )}
            {compact && (
                <div className={cx("flex items-baseline justify-between gap-3 border-t border-border py-3", pad)}>
                    <span className="font-semibold text-ink">{T.PICKED_TOTAL}</span>
                    <span className="num font-heading text-heading-3 font-bold whitespace-nowrap text-ink">{money(pickedTotal)}</span>
                </div>
            )}
        </section>
    );
};

// Khoản cần thu (each visit or session done with something still to pay) or Thu trước (sessions not done yet, the
// hint said once for the section): one framed section, a row per visit or session, like Phiếu thu của bệnh nhân
const PosDueList = ({ ahead = false, groups, isPicked, onPick }) => (
    <section className="rounded-lg border border-border bg-canvas p-5" aria-labelledby={ahead ? "pos-ahead-title" : "pos-due-title"}>
        <div className="mb-2">
            <h2 id={ahead ? "pos-ahead-title" : "pos-due-title"} className="font-heading text-heading-3 text-ink">
                {ahead ? T.AHEAD_TITLE : T.DUE_TITLE} <span className="num text-muted">({groups.length})</span>
            </h2>
            {ahead && <p className="mt-0.5 text-caption text-muted">{T.AHEAD_HINT}</p>}
        </div>
        <ul className="-mx-3 divide-y divide-border">
            {groups.map((group) => (
                <li key={group.key} className="py-1">
                    <PosVisitGroup group={group} isPicked={isPicked} onPick={onPick} flat />
                </li>
            ))}
        </ul>
    </section>
);

export default PosDueList;
