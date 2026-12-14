import { money } from "@/components/reception/receptionUtils";
import Modal from "@/components/ui/Modal";
import { METHOD, RECEIPT_STATUS } from "@/utils/cashier";
import { CASHIER_POS_TEXT as T, CASHIER_TEXT } from "@/utils/messages";
import { dateTimeText } from "./cashierFormat";
import { LabelBadge } from "./cashierUi";
import TransferQrPanel from "./TransferQrPanel";

const Lines = ({ lines, total }) => (
    <>
        <dl className="mt-3 space-y-1.5 text-body-sm">
            {lines.map((line, i) => (
                <div key={line.key ?? line.paymentId ?? i} className="flex justify-between gap-4">
                    <dt className="min-w-0 break-words text-muted">{line.name}</dt>
                    <dd className="num m-0 font-semibold whitespace-nowrap text-ink">{money(line.amount)}</dd>
                </div>
            ))}
        </dl>
        <div className="mt-3 flex items-baseline justify-between rounded-lg bg-primary-softer px-4 py-3">
            <span className="text-muted">{T.RECEIPT_TOTAL}</span>
            <span className="num font-heading text-heading-3 font-bold whitespace-nowrap text-ink">{money(total)}</span>
        </div>
    </>
);

// Kiểm tra phiếu thu: the last look before the receipt is saved
export const PosReviewDialog = ({ patient, review, saving, onBack, onSave }) => (
    <Modal title={T.REVIEW} description={`${patient.name} · ${patient.code}`} onClose={() => !saving && onBack()} closeDisabled={saving}>
        <Lines lines={review.lines} total={review.total} />
        <p className="mt-3 text-body-sm">
            <span className="text-muted">{T.METHOD}: </span>
            <b className="text-ink">{T.METHODS[review.method]}</b>
        </p>
        <div className="modal-actions">
            <button type="button" className="btn btn-secondary" disabled={saving} onClick={onBack}>
                {T.BACK}
            </button>
            <button type="button" className="btn btn-primary" disabled={saving} onClick={onSave}>
                {saving && <span className="btn-spinner" aria-hidden="true" />}
                {review.method === METHOD.CASH ? T.CONFIRM_CASH : T.MAKE_QR}
            </button>
        </div>
    </Modal>
);

// One receipt: its lines, status, the QR while a transfer waits, print once it is paid
export const PosReceiptDialog = ({ patientId, receipt, onClose, onSettled }) => {
    const total = receipt.lines.reduce((s, l) => s + l.amount, 0);
    const waiting = receipt.status === RECEIPT_STATUS.PENDING && receipt.method !== METHOD.CASH;
    return (
        <Modal
            size="lg"
            title={T.RECEIPT(receipt.id)}
            description={[dateTimeText(receipt.createdAt), receipt.receivedBy && T.MADE_BY(receipt.receivedBy)].filter(Boolean).join(" · ")}
            onClose={onClose}
        >
            <Lines lines={receipt.lines} total={total} />
            <div className="mt-3 flex items-center justify-between text-body-sm">
                <span className="text-muted">{T.STATUS}</span>
                <LabelBadge map={CASHIER_TEXT.RECEIPT_STATUS} value={receipt.status} />
            </div>
            {waiting && <TransferQrPanel patientId={patientId} receipt={receipt} amount={total} onSettled={onSettled} />}
            <div className="modal-actions">
                {receipt.status === RECEIPT_STATUS.CONFIRMED && (
                    <button type="button" className="btn btn-secondary" onClick={() => window.print()}>
                        {T.PRINT}
                    </button>
                )}
                <button type="button" className="btn btn-primary" onClick={onClose}>
                    {T.CLOSE}
                </button>
            </div>
        </Modal>
    );
};
