import { Eye } from "lucide-react";
import { Link } from "react-router-dom";
import { money } from "@/components/reception/receptionUtils";
import IconLinkButton from "@/components/ui/IconLinkButton";
import { CASHIER_POS_TEXT as T, CASHIER_TEXT } from "@/utils/messages";
import { ROUTES } from "@/utils/routes";
import { dateTimeText } from "./cashierFormat";
import { LabelBadge } from "./cashierUi";

// Phiếu thu của bệnh nhân: every receipt, newest first; the eye opens it (view, print, the QR of a waiting transfer)
const PosReceiptHistory = ({ receipts, onOpen }) => (
    <section className="rounded-lg border border-border bg-canvas p-5" aria-labelledby="pos-history-title">
        <div className="mb-1 flex flex-wrap items-center justify-between gap-x-3 gap-y-1">
            <h2 id="pos-history-title" className="font-heading text-heading-3 text-ink">
                {T.HISTORY} <span className="num text-muted">({receipts.length})</span>
            </h2>
            <Link to={ROUTES.RECEPTION_RECEIPTS} className="text-body-sm font-medium text-primary hover:underline">
                {T.OPEN_RECEIPTS}
            </Link>
        </div>
        {receipts.length === 0 ? (
            <p className="py-3 text-body-sm text-muted">{T.NO_HISTORY}</p>
        ) : (
            <ul className="divide-y divide-border">
                {receipts.map((r) => (
                    <li key={r.id} className="flex items-center justify-between gap-4 py-3 text-body-sm">
                        <span className="min-w-0">
                            <span className="num block font-semibold text-ink">{r.id}</span>
                            <span className="num block text-caption text-muted">
                                {[dateTimeText(r.createdAt), CASHIER_TEXT.METHODS[r.method] ?? r.method].filter(Boolean).join(" · ")}
                            </span>
                        </span>
                        <span className="flex items-center gap-3">
                            <span className="flex flex-col items-end gap-1 sm:flex-row sm:items-center sm:gap-3">
                                <span className="num font-semibold whitespace-nowrap text-ink">{money(r.lines.reduce((s, l) => s + l.amount, 0))}</span>
                                <LabelBadge map={CASHIER_TEXT.RECEIPT_STATUS} value={r.status} />
                            </span>
                            <IconLinkButton icon={Eye} label={T.VIEW_RECEIPT(r.id)} onClick={() => onOpen(r)} />
                        </span>
                    </li>
                ))}
            </ul>
        )}
    </section>
);

export default PosReceiptHistory;
