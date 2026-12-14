import { useState } from "react";
import { toast } from "react-toastify";
import { money } from "@/components/reception/receptionUtils";
import Modal from "@/components/ui/Modal";
import { confirmTransferByHand, rejectTransfer, reportReceipt, undoReceipt } from "@/services/cashierService";
import { cx } from "@/utils/cx";
import { CASHIER_POS_TEXT as T, CASHIER_TEXT } from "@/utils/messages";
import { dateTimeText } from "./cashierFormat";

// Dialogs that change a receipt (Quản lý phiếu thu, and the waiting transfers on the till). receipt = the list item
// shape: { id, patientId, patientName, patientCode, method, ref, createdAt, items, total }

// What a reason dialog does: reject a waiting transfer (BR-TT-08), undo (Hoàn tác) a receipt taken by mistake while the
// receptionist's shift is open (BR-TT-09), or report it to the manager once that shift is closed (BR-TT-13)
const REASON_ACTION = {
    reject: { title: T.REJECT_TITLE, label: T.REJECT_REASON, note: T.REJECT_NOTE, hint: T.REJECT_HINT, submit: T.REJECT, run: rejectTransfer, done: T.DONE.REJECT, primary: false },
    void: { title: T.VOID_TITLE, label: T.VOID_REASON, note: T.VOID_NOTE, hint: T.VOID_HINT, submit: T.VOID, run: undoReceipt, done: T.DONE.VOID, primary: false },
    report: { title: T.REPORT_TITLE, label: T.REPORT_REASON, note: T.REPORT_NOTE, submit: T.REPORT, run: reportReceipt, done: T.DONE.REPORT, primary: true },
};

// What the receptionist is about to change: who, when, how, what it paid and how much
const Summary = ({ receipt }) => (
    <dl className="mt-3 space-y-1.5 text-body-sm">
        <div className="flex justify-between gap-4">
            <dt className="text-muted">{T.PATIENT}</dt>
            <dd className="m-0 text-right font-semibold text-ink">
                {receipt.patientName} <span className="num font-normal text-muted">· {receipt.patientCode}</span>
            </dd>
        </div>
        <div className="flex justify-between gap-4">
            <dt className="text-muted">{T.TAKEN_AT}</dt>
            <dd className="num m-0 text-ink">{dateTimeText(receipt.createdAt)}</dd>
        </div>
        <div className="flex justify-between gap-4">
            <dt className="text-muted">{T.COLS.METHOD}</dt>
            <dd className="m-0 text-right text-ink">
                {CASHIER_TEXT.METHODS[receipt.method] ?? receipt.method}
                {receipt.ref && <span className="num block text-caption text-muted">{receipt.ref}</span>}
            </dd>
        </div>
        <div className="flex justify-between gap-4">
            <dt className="text-muted">{T.COLS.ITEMS}</dt>
            <dd className="m-0 text-right text-ink">
                {receipt.items.map((item, i) => (
                    <span key={i} className="block">
                        {item}
                    </span>
                ))}
            </dd>
        </div>
        <div className="flex justify-between gap-4 border-t border-border pt-1.5">
            <dt className="font-semibold text-ink">{T.AMOUNT}</dt>
            <dd className="num m-0 font-semibold text-ink">{money(receipt.total)}</dd>
        </div>
    </dl>
);

export const ReasonDialog = ({ kind, receipt, onClose, onDone }) => {
    const action = REASON_ACTION[kind];
    const [reason, setReason] = useState("");
    const [saving, setSaving] = useState(false);
    const submit = async () => {
        setSaving(true);
        const result = await action.run({ patientId: receipt.patientId, receiptId: receipt.id, reason });
        setSaving(false);
        if (!result.success) {
            toast.error(result.message);
            return;
        }
        toast.success(action.done);
        onDone(kind);
    };
    return (
        <Modal title={action.title(receipt.id)} onClose={() => !saving && onClose()} closeDisabled={saving}>
            <Summary receipt={receipt} />
            {action.note && <p className="mt-3 text-body-sm text-muted">{action.note}</p>}
            <div className="field mt-3">
                <label htmlFor="receipt-reason" className="label label-required">
                    {action.label}
                </label>
                <textarea id="receipt-reason" className="input" maxLength={500} placeholder={action.hint} value={reason} onChange={(e) => setReason(e.target.value)} />
            </div>
            <div className="modal-actions">
                <button type="button" className="btn btn-secondary" disabled={saving} onClick={onClose}>
                    {T.CLOSE}
                </button>
                <button type="button" className={cx("btn", action.primary ? "btn-primary" : "btn-danger")} disabled={saving || !reason.trim()} onClick={submit}>
                    {saving && <span className="btn-spinner" aria-hidden="true" />}
                    {action.submit}
                </button>
            </div>
        </Modal>
    );
};

// BR-TT-07a: confirming a transfer by hand is the fallback when SePay did not report it. The receptionist reads the
// bank transaction code on the statement; the backend refuses a code already used.
export const ConfirmDialog = ({ receipt, onClose, onDone }) => {
    const [reference, setReference] = useState("");
    const [checked, setChecked] = useState(false);
    const [saving, setSaving] = useState(false);
    const submit = async () => {
        setSaving(true);
        const result = await confirmTransferByHand({ patientId: receipt.patientId, receiptId: receipt.id, reference });
        setSaving(false);
        if (!result.success) {
            toast.error(result.message);
            return;
        }
        toast.success(T.DONE.CONFIRM);
        onDone();
    };
    return (
        <Modal title={T.CONFIRM_TITLE(receipt.id)} onClose={() => !saving && onClose()} closeDisabled={saving}>
            <Summary receipt={receipt} />
            <div className="field mt-3">
                <label htmlFor="bank-code" className="label label-required">
                    {T.BANK_CODE}
                </label>
                <input id="bank-code" className="input" maxLength={100} value={reference} onChange={(e) => setReference(e.target.value)} />
            </div>
            <label className="mt-3 flex items-center gap-2 text-body-sm text-ink">
                <input type="checkbox" className="size-4 accent-primary" checked={checked} onChange={(e) => setChecked(e.target.checked)} />
                {T.CHECKED(money(receipt.total))}
            </label>
            <div className="modal-actions">
                <button type="button" className="btn btn-secondary" disabled={saving} onClick={onClose}>
                    {T.CLOSE}
                </button>
                <button type="button" className="btn btn-primary" disabled={saving || !reference.trim() || !checked} onClick={submit}>
                    {saving && <span className="btn-spinner" aria-hidden="true" />}
                    {T.CONFIRM_SUBMIT}
                </button>
            </div>
        </Modal>
    );
};
