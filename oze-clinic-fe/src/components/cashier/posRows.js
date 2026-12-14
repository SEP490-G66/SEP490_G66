import { LINE } from "@/utils/cashier";
import { formatDate } from "@/utils/format";
import { CASHIER_POS_TEXT as T } from "@/utils/messages";

const statusOf = ({ ready, left, take }) => {
    if (!ready) return "NOT_YET";
    if (left <= 0) return "PAID";
    return take > 0 ? "DUE" : "PENDING";
};

// Every amount this patient can owe, as rows of the till: each treatment session (đợt, BR-TT-01) and each walk-in
// visit. take = the most that may be taken now (pending transfers are held); ahead = a session not done yet, paid
// only when the patient wants to pay before.
export const rowsOf = (view) => {
    const rows = [];
    view.plans.forEach((plan) => {
        plan.periods.forEach((p) => {
            const value = p.amount;
            const date = p.date ? formatDate(p.date) : null;
            rows.push({
                key: `period:${p.id}`,
                name: T.PERIOD_ITEM(p.seq, p.name || plan.name),
                short: T.PERIOD_SHORT(p.seq),
                // Done: the day it was done; not yet: the day booked
                sub: [plan.name, date && (p.finished ? T.DONE_ON(date) : T.BOOKED_ON(date))].filter(Boolean),
                value,
                left: p.finished ? p.due : value - p.paid,
                take: p.collectable ? p.ceiling : 0,
                ready: p.finished,
                ahead: !p.finished,
                line: { kind: LINE.PERIOD, planId: plan.id, periodId: p.id },
            });
        });
    });
    view.visits
        .filter((v) => v.remaining > 0)
        .forEach((v) => {
            const date = formatDate(v.date);
            rows.push({
                key: `visit:${v.id}`,
                name: T.VISIT_ITEM(date, v.services.map((s) => s.name).join(", ")),
                short: T.VISIT_SHORT(date),
                sub: [],
                value: v.amount,
                left: v.remaining,
                take: v.ceiling,
                ready: true,
                ahead: false,
                line: { kind: LINE.VISIT_SERVICE, visitId: v.id },
            });
        });
    return rows.map((row) => ({ ...row, status: statusOf(row) }));
};

// BR-TT-05: a part of what is owed is fine, more than may be taken now is not
export const amountError = (row, amount) => {
    if (!Number.isInteger(amount) || amount <= 0) return T.ERR_AMOUNT;
    if (amount > row.take) return T.ERR_OVER(row.take);
    return null;
};

// The till row a line of a receipt paid (PLAN lines of older receipts have no row)
export const rowKeyOf = (line) => (line.kind === LINE.PERIOD ? `period:${line.periodId}` : line.kind === LINE.VISIT_SERVICE ? `visit:${line.visitId}` : null);
