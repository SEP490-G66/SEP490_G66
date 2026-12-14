import { money } from "@/components/reception/receptionUtils";
import { CASHIER_TEXT as TEXT } from "@/utils/messages";
import { cx } from "@/utils/cx";

// The lines of a receipt, one row per item paid for ("Khám tổng quát & tư vấn — 150.000 ₫", "Panorama — 200.000 ₫").
// line.items comes from the backend (ReceiptBreakdown): the invoice lines of a visit, the procedures of a session.
// A line that pays only part of its items (line.partial) lists them at their full price under its label, then
// "Đã thu lần này" with what was taken. A line without items falls back to describe(line).
const ReceiptLines = ({ lines, describe, className }) => (
    <ul className={cx("divide-y divide-border rounded-lg border border-border", className)}>
        {lines.flatMap((line, index) => {
            const items = line.items ?? [];
            if (!items.length) {
                return [
                    <li key={index} className="flex items-start justify-between gap-4 px-4 py-2.5 text-body-sm">
                        <span className="min-w-0 break-words text-ink">{describe(line)}</span>
                        <b className="num whitespace-nowrap text-ink">{money(line.amount)}</b>
                    </li>,
                ];
            }
            if (!line.partial) {
                return items.map((item, i) => (
                    <li key={`${index}-${i}`} className="flex items-start justify-between gap-4 px-4 py-2.5 text-body-sm">
                        <span className="min-w-0 break-words text-ink">{item.name}</span>
                        <b className="num whitespace-nowrap text-ink">{money(item.amount)}</b>
                    </li>
                ));
            }
            return [
                <li key={index} className="px-4 py-2.5 text-body-sm">
                    {describe(line) && <span className="block text-caption text-muted">{describe(line)}</span>}
                    <ul className="mt-1 space-y-1">
                        {items.map((item, i) => (
                            <li key={i} className="flex items-start justify-between gap-4 text-body">
                                <span className="min-w-0 break-words">{item.name}</span>
                                <span className="num whitespace-nowrap">{money(item.amount)}</span>
                            </li>
                        ))}
                    </ul>
                    <div className="mt-1.5 flex items-start justify-between gap-4 border-t border-dashed border-border pt-1.5">
                        <span className="font-medium text-ink">{TEXT.RECEIPT_PAID_NOW}</span>
                        <b className="num whitespace-nowrap text-ink">{money(line.amount)}</b>
                    </div>
                    <small className="mt-1 block text-caption text-muted">{TEXT.RECEIPT_PARTIAL_NOTE}</small>
                </li>,
            ];
        })}
    </ul>
);

export default ReceiptLines;
