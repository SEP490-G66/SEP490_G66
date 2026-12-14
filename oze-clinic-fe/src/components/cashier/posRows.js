import { formatDate } from "@/utils/format";
import { LINE } from "@/utils/cashier";
import { CASHIER_POS_TEXT as T } from "@/utils/messages";

// Rows of the till (Thu tiền): shared by the till itself and by Sửa phiếu of a waiting transfer receipt

const statusOf = ({ ready, left, take }) => {
    if (!ready) return "NOT_YET";
    if (left <= 0) return "PAID";
    return take > 0 ? "DUE" : "PENDING";
};

// Every amount this patient can owe, as rows of the till: each treatment session (đợt, BR-TT-01) and each walk-in
// visit. Only what was done takes money. take = the most that may be taken now (pending transfers are held).
export const rowsOf = (view) => {
    const rows = [];
    view.plans.forEach((plan) => {
        plan.periods.forEach((p) => {
            const value = p.amount;
            rows.push({
                key: `period:${p.id}`,
                group: "PERIOD",
                name: T.PERIOD_ITEM(p.seq, p.name || plan.name),
                // Done: the day it was done; not yet: the day booked
                sub: [plan.name, p.date && (p.finished ? T.DONE_ON(formatDate(p.date)) : T.BOOKED_ON(formatDate(p.date)))].filter(Boolean).join(" · "),
                value,
                left: p.finished ? p.due : value - p.paid,
                take: p.collectable ? p.ceiling : 0,
                ready: p.finished,
                line: { kind: LINE.PERIOD, planId: plan.id, periodId: p.id },
            });
        });
    });
    view.visits
        .filter((v) => v.remaining > 0)
        .forEach((v) => {
            const services = v.services.map((s) => s.name).join(", ");
            rows.push({
                key: `visit:${v.id}`,
                group: "VISIT",
                name: T.VISIT_ITEM(formatDate(v.date), services),
                value: v.amount,
                left: v.remaining,
                take: v.ceiling,
                ready: true,
                line: { kind: LINE.VISIT_SERVICE, visitId: v.id },
            });
        });
    return rows.map((row) => ({ ...row, status: statusOf(row) }));
};

// The till row a line of a receipt paid (PLAN lines of older receipts have no row)
export const rowKeyOf = (line) => (line.kind === LINE.PERIOD ? `period:${line.periodId}` : line.kind === LINE.VISIT_SERVICE ? `visit:${line.visitId}` : null);
