import { useEffect, useMemo, useState } from "react";
import { toast } from "react-toastify";
import { money } from "@/components/reception/receptionUtils";
import Modal from "@/components/ui/Modal";
import { getEditableReceipt, updateReceipt } from "@/services/cashierService";
import { METHOD } from "@/utils/cashier";
import { CASHIER_POS_TEXT as T, CASHIER_TEXT } from "@/utils/messages";
import { PosVisitGroup } from "./PosDueList";
import { ITEM_STATE, groupsOf, itemKeysOf, linesOfItems } from "./posRows";

const EDIT_METHODS = [METHOD.CASH, METHOD.BANK_TRANSFER];

// Sửa phiếu: a transfer receipt still waiting for the money, changed in place (same code, so the same QR content):
// which items it pays (each at its full price) and how. Items are worked out without this receipt, so what it paid is
// open again and starts ticked. Switching to cash confirms it at once. onSaved(receipt) gets the receipt, one line per item.
const EditReceiptDialog = ({ patientId, receiptId, onClose, onSaved }) => {
    const [loaded, setLoaded] = useState(null);
    const [picked, setPicked] = useState({});
    const [method, setMethod] = useState(null);
    const [saving, setSaving] = useState(false);

    useEffect(() => {
        let active = true;
        getEditableReceipt({ patientId, receiptId }).then((result) => active && setLoaded(result));
        return () => {
            active = false;
        };
    }, [patientId, receiptId]);

    const receipt = loaded?.success ? loaded.data.receipt : null;
    const groups = useMemo(() => (loaded?.success ? groupsOf(loaded.data.view).filter((g) => g.due > 0) : []), [loaded]);
    const current = useMemo(() => itemKeysOf(receipt?.lines, groups), [receipt, groups]);
    const methods = receipt && !EDIT_METHODS.includes(receipt.method) ? [...EDIT_METHODS, receipt.method] : EDIT_METHODS;
    const chosenMethod = method ?? receipt?.method ?? METHOD.BANK_TRANSFER;

    const isPicked = (item) => picked[item.key] ?? current.has(item.key);
    const pickedItems = groups.flatMap((g) => g.items.filter((i) => i.state === ITEM_STATE.DUE && isPicked(i)));
    const total = pickedItems.reduce((s, i) => s + i.left, 0);
    const oldTotal = (receipt?.lines ?? []).reduce((s, l) => s + l.amount, 0);
    const error = !pickedItems.length ? T.ERR_NONE : null;
    const cash = chosenMethod === METHOD.CASH;

    const save = async () => {
        setSaving(true);
        const result = await updateReceipt({ patientId, receiptId, method: chosenMethod, lines: linesOfItems(pickedItems) });
        setSaving(false);
        if (!result.success) {
            toast.error(result.message);
            return;
        }
        toast.success(cash ? T.EDIT_SAVED_CASH(receiptId) : T.EDIT_SAVED(receiptId));
        onSaved({ ...result.data, lines: pickedItems.map((i) => ({ key: i.key, name: i.name, amount: i.left })) });
    };

    return (
        <Modal title={T.EDIT_TITLE(receiptId)} description={T.EDIT_DESC} size="lg" onClose={() => !saving && onClose()} closeDisabled={saving}>
            {!loaded ? (
                <div className="skeleton mt-3 h-40 rounded-lg" />
            ) : !loaded.success ? (
                <p role="alert" className="alert alert-danger mt-3">
                    {loaded.message}
                </p>
            ) : (
                <>
                    <fieldset className="mt-3">
                        <legend className="label label-required mb-1.5">{T.ITEMS}</legend>
                        {groups.length === 0 ? (
                            <p className="text-body-sm text-muted">{T.NOTHING}</p>
                        ) : (
                            <div className="space-y-3">
                                {groups.map((group) => (
                                    <PosVisitGroup
                                        key={group.key}
                                        group={group}
                                        isPicked={isPicked}
                                        onPick={(item, on) => setPicked((s) => ({ ...s, [item.key]: on }))}
                                        disabled={saving}
                                        compact
                                    />
                                ))}
                            </div>
                        )}
                    </fieldset>
                    <fieldset className="mt-3">
                        <legend className="label label-required mb-1.5">{T.METHOD}</legend>
                        <div className="flex flex-wrap gap-2">
                            {methods.map((m) => (
                                <label key={m} className="flex cursor-pointer items-center gap-2 rounded-lg border border-border px-3 py-2 text-body-sm">
                                    <input type="radio" name="edit-method" className="accent-primary" checked={chosenMethod === m} disabled={saving} onChange={() => setMethod(m)} />
                                    {T.METHODS[m] ?? CASHIER_TEXT.METHODS[m]}
                                </label>
                            ))}
                        </div>
                        {cash && <p className="mt-1.5 text-body-sm text-muted">{T.EDIT_CASH_NOTE}</p>}
                    </fieldset>
                    <dl className="mt-3 space-y-1 rounded-lg bg-primary-softer px-4 py-3 text-body-sm">
                        <div className="flex items-baseline justify-between gap-4">
                            <dt className="text-muted">{T.EDIT_OLD_TOTAL}</dt>
                            <dd className="num m-0 whitespace-nowrap text-ink">{money(oldTotal)}</dd>
                        </div>
                        <div className="flex items-baseline justify-between gap-4">
                            <dt className="font-semibold text-ink">{T.EDIT_NEW_TOTAL}</dt>
                            <dd className="num m-0 font-heading text-heading-3 font-bold whitespace-nowrap text-ink">{money(total)}</dd>
                        </div>
                    </dl>
                    {error && (
                        <p role="alert" className="mt-2 text-body-sm text-danger">
                            {error}
                        </p>
                    )}
                </>
            )}
            <div className="modal-actions">
                <button type="button" className="btn btn-secondary" disabled={saving} onClick={onClose}>
                    {T.CLOSE}
                </button>
                {receipt && (
                    <button type="button" className="btn btn-primary" disabled={saving || !!error} onClick={save}>
                        {saving && <span className="btn-spinner" aria-hidden="true" />}
                        {cash ? T.EDIT_SAVE_CASH : T.EDIT_SAVE}
                    </button>
                )}
            </div>
        </Modal>
    );
};

export default EditReceiptDialog;
