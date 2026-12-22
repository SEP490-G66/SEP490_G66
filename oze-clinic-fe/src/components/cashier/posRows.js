import { LINE, RECEIPT_STATUS } from "@/utils/cashier";
import { formatDate } from "@/utils/format";
import { CASHIER_POS_TEXT as T } from "@/utils/messages";

// State of one item on the till: still to pay, paid, or on a transfer that is waiting
export const ITEM_STATE = { DUE: "DUE", PAID: "PAID", PENDING: "PENDING" };

const ACTIVE = [RECEIPT_STATUS.CONFIRMED, RECEIPT_STATUS.PENDING];
const sameTarget = (a, b) => a.kind === b.kind && (a.kind === LINE.VISIT_SERVICE ? a.visitId === b.visitId : a.periodId === b.periodId);

// The items of one part (a visit's invoice lines, or a session's procedures) and what is left of each. Receipts that
// name their items mark those; older receipts paid by amount only cover the items in order (confirmed money first).
// take: the most the part may take now; items beyond it count as covered (money taken on the plan as a whole).
const itemsOfPart = (part, raw, receipts) => {
    const lines = receipts.filter((r) => ACTIVE.includes(r.status)).flatMap((r) => r.lines.filter((l) => sameTarget(l, part.line)).map((l) => ({ ...l, status: r.status })));
    const marked = new Map();
    lines.forEach((l) => (l.itemIds ?? []).forEach((id) => marked.set(id, marked.get(id) === RECEIPT_STATUS.CONFIRMED ? marked.get(id) : l.status)));
    const byAmount = (status) => lines.filter((l) => !l.itemIds?.length && l.status === status).reduce((s, l) => s + l.amount, 0);
    let confirmed = byAmount(RECEIPT_STATUS.CONFIRMED);
    let pending = byAmount(RECEIPT_STATUS.PENDING);
    let room = Math.max(0, part.take);
    return raw.map((item) => {
        const key = `${part.key}#${item.id ?? "all"}`;
        const mark = item.id != null ? marked.get(item.id) : null;
        if (mark) return { key, id: item.id, name: item.name, amount: item.amount, left: 0, state: mark === RECEIPT_STATUS.CONFIRMED ? ITEM_STATE.PAID : ITEM_STATE.PENDING, part };
        const paid = Math.min(item.amount, confirmed);
        confirmed -= paid;
        const held = Math.min(item.amount - paid, pending);
        pending -= held;
        const left = Math.min(item.amount - paid - held, room);
        room -= left;
        const state = left > 0 ? ITEM_STATE.DUE : held > 0 ? ITEM_STATE.PENDING : ITEM_STATE.PAID;
        return { key, id: item.id ?? null, name: item.name, amount: item.amount, left, state, part };
    });
};

// What the patient had done, one group per visit ("Lượt khám dd/mm/yyyy"): the exam fee, the X-ray and every procedure
// of the sessions done in it, each with its price. A session done outside a visit is a group of its own. A session not
// done yet is a group with ahead = true, its planned price: paid now only when the patient wants to pay it all at once.
// Newest first, the sessions not done yet by their booked day.
export const groupsOf = (view) => {
    const receipts = view.receipts ?? [];
    const groups = new Map();
    const groupOf = (key, name, date, ahead = false) => {
        if (!groups.has(key)) groups.set(key, { key, name, date, ahead, items: [] });
        return groups.get(key);
    };
    view.visits.forEach((v) => {
        const part = { key: `visit:${v.id}`, line: { kind: LINE.VISIT_SERVICE, visitId: v.id }, take: v.ceiling };
        const group = groupOf(`visit:${v.appointmentId ?? v.id}`, T.VISIT_GROUP(formatDate(v.date)), v.date);
        group.items.push(...itemsOfPart(part, v.services, receipts));
    });
    view.plans.forEach((plan) => {
        plan.periods
            .filter((p) => !p.finished && p.collectable && p.ceiling > 0)
            .forEach((p) => {
                const part = { key: `period:${p.id}`, line: { kind: LINE.PERIOD, planId: plan.id, periodId: p.id }, take: p.ceiling };
                const date = p.date ? formatDate(p.date) : "";
                const group = groupOf(part.key, T.AHEAD_GROUP(p.name || plan.name, date), p.date, true);
                group.items.push(...itemsOfPart(part, [{ id: null, name: p.name || plan.name, amount: p.amount }], receipts));
            });
        plan.periods
            .filter((p) => p.finished)
            .forEach((p) => {
                const part = { key: `period:${p.id}`, line: { kind: LINE.PERIOD, planId: plan.id, periodId: p.id }, take: p.collectable ? p.ceiling : 0 };
                const raw = p.items?.length ? p.items : [{ id: null, name: p.name || plan.name, amount: p.amount }];
                const date = p.date ? formatDate(p.date) : "";
                const group = p.appointmentId ? groupOf(`visit:${p.appointmentId}`, T.VISIT_GROUP(date), p.date) : groupOf(part.key, T.SESSION_GROUP(p.name || plan.name, date), p.date);
                group.items.push(...itemsOfPart(part, raw, receipts));
            });
    });
    return [...groups.values()]
        // A procedure included in the session's price costs 0: nothing to collect, so it is not on the till
        .map((g) => ({ ...g, items: g.items.filter((i) => i.amount > 0) }))
        .map((g) => ({
            ...g,
            due: g.items.filter((i) => i.state === ITEM_STATE.DUE).reduce((s, i) => s + i.left, 0),
            value: g.items.reduce((s, i) => s + i.amount, 0),
            status: g.items.some((i) => i.state === ITEM_STATE.DUE) ? "DUE" : g.items.some((i) => i.state === ITEM_STATE.PENDING) ? "PENDING" : "PAID",
        }))
        .sort((a, b) => (a.ahead !== b.ahead ? (a.ahead ? 1 : -1) : a.ahead ? String(a.date ?? "").localeCompare(String(b.date ?? "")) : String(b.date ?? "").localeCompare(String(a.date ?? ""))));
};

// The receipt lines for the items picked: one line per visit or session, its amount the items' total, naming the items
export const linesOfItems = (items) => {
    const parts = new Map();
    items.forEach((item) => {
        const line = parts.get(item.part.key) ?? { ...item.part.line, amount: 0, itemIds: [] };
        line.amount += item.left;
        if (item.id != null) line.itemIds.push(item.id);
        parts.set(item.part.key, line);
    });
    return [...parts.values()].map((line) => (line.itemIds.length ? line : { ...line, itemIds: undefined }));
};

// The item keys a receipt paid (to tick them again when it is changed or issued again): the items it names, or every
// item of the visit or session for a line paid by amount only
export const itemKeysOf = (lines, groups) => {
    const keys = new Set();
    const items = groups.flatMap((g) => g.items);
    (lines ?? []).forEach((line) => {
        const own = items.filter((i) => sameTarget(i.part.line, line));
        (line.itemIds?.length ? own.filter((i) => line.itemIds.includes(i.id)) : own).forEach((i) => keys.add(i.key));
    });
    return keys;
};
