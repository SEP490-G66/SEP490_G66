import { useState } from "react";
import Modal from "@/components/ui/Modal";
import { money } from "@/components/reception/receptionUtils";
import { METHOD, RECEIPT_STATUS } from "@/utils/cashier";
import { CASHIER_TEXT as TEXT } from "@/utils/messages";
import { LabelBadge } from "./cashierUi";
import ReceiptLines from "./ReceiptLines";
import { dateTimeText } from "./cashierFormat";
import TransferQrPanel from "./TransferQrPanel";

// The receipt just saved (or a waiting transfer reopened from the history): what it paid for, item by item, and totals.
// A transfer still waiting shows the VietQR to scan; onSettled(status) when SePay (or a colleague) settles it.
// onEdit (optional): Sửa phiếu, offered while the transfer is still waiting.
const ReceiptView = ({ receipt, patientId, patientName, describe, onClose, onSettled, onEdit }) => {
    const total = receipt.lines.reduce((t, l) => t + l.amount, 0);
    const transfer = receipt.method !== METHOD.CASH && receipt.status === RECEIPT_STATUS.PENDING;
    // The status as it is now: SePay may confirm the transfer while the receipt is open
    const [status, setStatus] = useState(receipt.status);
    const settled = (next) => {
        setStatus(next);
        onSettled?.(next);
    };
    return (
        <Modal title={TEXT.RECEIPT_TITLE(receipt.id)} description={`${patientName} · ${dateTimeText(receipt.createdAt)}`} size="lg" onClose={onClose}>
            <ReceiptLines lines={receipt.lines} describe={describe} />
            <dl className="mt-4 grid grid-cols-[1fr_auto] gap-x-6 gap-y-1.5 text-body-sm">
                <dt className="font-semibold text-ink">{TEXT.TOTAL}</dt>
                <dd className="num m-0 text-right font-heading text-heading-3 font-bold whitespace-nowrap text-ink">{money(total)}</dd>
                <dt className="text-muted">{TEXT.METHOD}</dt>
                <dd className="m-0 flex flex-wrap items-center justify-end gap-2 text-ink">
                    {TEXT.METHODS[receipt.method]} <LabelBadge map={TEXT.RECEIPT_STATUS} value={status} />
                </dd>
            </dl>
            {transfer && <TransferQrPanel patientId={patientId} receipt={receipt} amount={total} onSettled={settled} />}
            <p className="mt-3 text-caption text-muted">
                {[receipt.ref && TEXT.RECEIPT_REF(receipt.ref), receipt.note, TEXT.RECEIPT_RECEIVED_BY(receipt.receivedBy)].filter(Boolean).join(" · ")}
            </p>
            <div className="modal-actions">
                {onEdit && transfer && status === RECEIPT_STATUS.PENDING && (
                    <button type="button" className="btn btn-secondary" onClick={() => onEdit(receipt)}>
                        {TEXT.EDIT_RECEIPT}
                    </button>
                )}
                <button type="button" className="btn btn-primary" onClick={onClose}>
                    {TEXT.CLOSE}
                </button>
            </div>
        </Modal>
    );
};

export default ReceiptView;
