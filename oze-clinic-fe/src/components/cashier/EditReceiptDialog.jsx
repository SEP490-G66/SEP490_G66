import { useEffect, useMemo, useState } from "react";
import { toast } from "react-toastify";
import { money } from "@/components/reception/receptionUtils";
import Modal from "@/components/ui/Modal";
import { getEditableReceipt, updateReceipt } from "@/services/cashierService";
import { METHOD } from "@/utils/cashier";
import { CASHIER_POS_TEXT as T, CASHIER_TEXT } from "@/utils/messages";
import { rowKeyOf, rowsOf } from "./posRows";

const EDIT_METHODS = [METHOD.CASH, METHOD.BANK_TRANSFER];

// Sửa phiếu: a transfer receipt still waiting for the money, changed in place (same code, so the same QR content):
// which items it pays, how much, and how. Ceilings are worked out without this receipt's own amounts. Switching to cash
// confirms it at once. onSaved(receipt) gets the receipt as saved, each line named.
const EditReceiptDialog = ({ patientId, receiptId, onClose, onSaved }) => {
    const [loaded, setLoaded] = useState(null);
    const [picked, setPicked] = useState({});
    const [amounts, setAmounts] = useState({});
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
    const rows = useMemo(() => (loaded?.success ? rowsOf(loaded.data.view).filter((r) => r.take > 0) : []), [loaded]);
    // What the receipt pays now starts ticked with its amounts
    const current = useMemo(() => {
        const map = new Map();
        (receipt?.lines ?? []).forEach((l) => {
            const key = rowKeyOf(l);
            if (key) map.set(key, (map.get(key) ?? 0) + l.amount);
        });
        return map;
    }, [receipt]);
    const methods = receipt && !EDIT_METHODS.includes(receipt.method) ? [...EDIT_METHODS, receipt.method] : EDIT_METHODS;
    const chosenMethod = method ?? receipt?.method ?? METHOD.BANK_TRANSFER;

    const isPicked = (row) => picked[row.key] ?? current.has(row.key);
    const amountOf = (row) => amounts[row.key] ?? String(current.get(row.key) ?? row.take);
    const lines = rows.filter(isPicked).map((row) => ({ ...row, amount: Number(amountOf(row)) }));
    const total = lines.reduce((s, l) => s + (Number.isFinite(l.amount) ? l.amount : 0), 0);
    const oldTotal = (receipt?.lines ?? []).reduce((s, l) => s + l.amount, 0);
    const error = !lines.length
        ? T.ERR_NONE
        : lines.some((l) => !Number.isInteger(l.amount) || l.amount <= 0)
          ? T.ERR_AMOUNT
          : lines.some((l) => l.amount > l.take)
            ? T.ERR_OVER
            : null;
    const cash = chosenMethod === METHOD.CASH;

    const save = async () => {
        setSaving(true);
        const result = await updateReceipt({ patientId, receiptId, method: chosenMethod, lines: lines.map((l) => ({ ...l.line, amount: l.amount })) });
        setSaving(false);
        if (!result.success) {
            toast.error(result.message);
            return;
        }
        const names = new Map(rows.map((r) => [r.key, r.name]));
        toast.success(cash ? T.EDIT_SAVED_CASH(receiptId) : T.EDIT_SAVED(receiptId));
        onSaved({ ...result.data, lines: result.data.lines.map((l) => ({ ...l, name: names.get(rowKeyOf(l)) ?? "" })) });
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
                        {rows.length === 0 ? (
                            <p className="text-body-sm text-muted">{T.NOTHING}</p>
                        ) : (
                            <ul className="divide-y divide-border rounded-lg border border-border">
                                {rows.map((row) => (
                                    <li key={row.key} className="flex flex-wrap items-center gap-x-3 gap-y-2 px-3 py-2.5 text-body-sm">
                                        <label className="flex min-w-0 flex-1 basis-60 cursor-pointer items-start gap-2">
                                            <input
                                                type="checkbox"
                                                className="mt-0.5 size-4 shrink-0 accent-primary"
                                                checked={isPicked(row)}
                                                disabled={saving}
                                                onChange={(e) => setPicked((s) => ({ ...s, [row.key]: e.target.checked }))}
                                            />
                                            <span className="min-w-0">
                                                <span className="block font-semibold break-words text-ink">{row.name}</span>
                                                <span className="num block text-caption text-muted">{T.EDIT_MAX(money(row.take))}</span>
                                            </span>
                                        </label>
                                        <input
                                            type="number"
                                            min={1}
                                            step={1}
                                            inputMode="numeric"
                                            className="input num ml-auto w-36 text-right"
                                            aria-label={T.TAKE_LABEL(row.name)}
                                            disabled={saving || !isPicked(row)}
                                            value={amountOf(row)}
                                            onChange={(e) => setAmounts((s) => ({ ...s, [row.key]: e.target.value }))}
                                        />
                                    </li>
                                ))}
                            </ul>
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
