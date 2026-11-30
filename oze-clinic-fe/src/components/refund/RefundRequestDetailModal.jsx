import { Link } from "react-router-dom";
import { Check, X } from "lucide-react";
import Modal from "@/components/ui/Modal";
import StatusBadge from "@/components/ui/StatusBadge";
import { cx } from "@/utils/cx";
import { formatCurrency } from "@/utils/format";
import { REFUND_REQUEST_TEXT } from "@/utils/messages";
import { REFUND_REQUEST_STATUS_LABELS, clinicDateTime, forWhatText, processSteps, refundedAmount } from "@/utils/refundRequest";
import { getPaymentHistoryRoute } from "@/utils/routes";

const AmountRow = ({ label, children }) => (
    <div className="flex items-baseline justify-between gap-3 text-sm">
        <span className="text-muted">{label}</span>
        <span className="num font-semibold text-ink">{children}</span>
    </div>
);

const DOT_CLASS = {
    done: "bg-success-solid text-on-primary",
    current: "border-2 border-primary bg-primary-soft",
    error: "bg-danger-solid text-on-primary",
    todo: "border-2 border-border-strong bg-canvas",
};

const RefundRequestDetailModal = ({ request, code, closeButtonRef, onClose }) => {
    if (!request) {
        return (
            <Modal title={REFUND_REQUEST_TEXT.NOT_FOUND_TITLE} onClose={onClose} initialFocusRef={closeButtonRef} closeButtonRef={closeButtonRef}>
                <p className="mt-3">{REFUND_REQUEST_TEXT.NOT_FOUND_TEXT(code)}</p>
                <div className="modal-actions">
                    <button type="button" className="btn btn-secondary" onClick={onClose}>
                        {REFUND_REQUEST_TEXT.CLOSE}
                    </button>
                </div>
            </Modal>
        );
    }

    const forWhat = forWhatText(request);
    const invoiceText = [request.invoiceNumber, forWhat !== REFUND_REQUEST_TEXT.NO_VALUE ? forWhat : null].filter(Boolean).join(" · ");

    return (
        <Modal
            title={REFUND_REQUEST_TEXT.DETAIL_TITLE(request.code)}
            description={REFUND_REQUEST_TEXT.DETAIL_SENT(clinicDateTime(request.createdAt))}
            onClose={onClose}
            initialFocusRef={closeButtonRef}
            closeButtonRef={closeButtonRef}
        >
            <div className="mt-3 flex flex-wrap items-center justify-between gap-2">
                <span className="text-sm text-muted">{invoiceText || REFUND_REQUEST_TEXT.NO_VALUE}</span>
                <StatusBadge status={request.status} labels={REFUND_REQUEST_STATUS_LABELS} />
            </div>
            <div className="mt-4 flex flex-col gap-2 rounded-lg bg-surface-tint p-4">
                <span className="text-caption text-muted">Số tiền đề nghị hoàn</span>
                <span className="num text-2xl font-bold text-ink">{request.requestedAmount != null ? formatCurrency(request.requestedAmount) : REFUND_REQUEST_TEXT.NO_VALUE}</span>
                <div className="mt-1 flex flex-col gap-1.5 border-t border-border pt-3">
                    <AmountRow label="Đã thanh toán">{formatCurrency(request.paidAmount)}</AmountRow>
                    <AmountRow label="Số tiền được duyệt">{request.refundAmount != null ? formatCurrency(request.refundAmount) : "Chưa xác định"}</AmountRow>
                    <AmountRow label="Đã hoàn thực tế">{formatCurrency(refundedAmount(request))}</AmountRow>
                </div>
            </div>
            <div className="mt-4 flex flex-col gap-1 rounded-lg border border-border p-4">
                <span className="text-caption text-muted">Lý do đề nghị</span>
                {request.reasonCategory && <span className="font-semibold text-ink">{request.reasonCategory}</span>}
                <span className={cx("break-words", request.reasonCategory ? "text-sm text-muted" : "text-ink")}>{request.reason}</span>
                {request.doctorName && (
                    <span className="mt-2 border-t border-border pt-2 text-sm text-muted">
                        {REFUND_REQUEST_TEXT.DOCTOR}: <span className="text-ink">{request.doctorName}</span>
                    </span>
                )}
            </div>
            <p className="mb-3 mt-5 text-caption text-muted">{REFUND_REQUEST_TEXT.PROCESS}</p>
            <ol className="flex flex-col gap-3">
                {processSteps(request).map((step) => (
                    <li key={step.key} className="flex gap-3">
                        <span className={cx("mt-0.5 flex size-5 shrink-0 items-center justify-center rounded-full", DOT_CLASS[step.state])} aria-hidden="true">
                            {step.state === "done" && <Check className="size-3" />}
                            {step.state === "error" && <X className="size-3" />}
                        </span>
                        <div>
                            <p className="font-semibold text-ink">
                                {step.title} <span className="num font-normal text-muted">· {step.time}</span>
                            </p>
                            <p className="text-caption">{step.text}</p>
                            <span className="sr-only">{REFUND_REQUEST_TEXT.STEP_STATE[step.state]}</span>
                        </div>
                    </li>
                ))}
            </ol>
            <div className="modal-actions">
                {request.invoiceId != null && (
                    <Link to={getPaymentHistoryRoute(request.invoiceId)} className="btn btn-secondary">
                        Xem hoá đơn
                    </Link>
                )}
                <button type="button" className="btn btn-primary" onClick={onClose}>
                    {REFUND_REQUEST_TEXT.CLOSE}
                </button>
            </div>
        </Modal>
    );
};

export default RefundRequestDetailModal;
