import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { toast } from "react-toastify";
import { money } from "@/components/reception/receptionUtils";
import { LabelBadge, LoadError, PageSkeleton, Stat, Stats } from "@/components/cashier/cashierUi";
import ShiftLockAlert from "@/components/cashier/ShiftLockAlert";
import useCashShiftLock from "@/components/cashier/useCashShiftLock";
import Modal from "@/components/ui/Modal";
import { usePageTitle } from "@/hooks/usePatientRecordNav";
import { clinicToday } from "@/services/receptionService";
import { confirmTransferByHand, getReceiptList, rejectTransfer, reportReceipt, voidReceipt } from "@/services/cashierService";
import { METHOD, RECEIPT_STATUS } from "@/utils/cashier";
import { cx } from "@/utils/cx";
import { CASHIER_POS_TEXT as T, CASHIER_TEXT } from "@/utils/messages";
import { getCashierAccountRoute } from "@/utils/routes";

const REPORTED = "REPORTED";
const FILTERS = [
    ["", T.FILTER_ALL],
    [RECEIPT_STATUS.PENDING, CASHIER_TEXT.RECEIPT_STATUS.PENDING[0]],
    [RECEIPT_STATUS.CONFIRMED, CASHIER_TEXT.RECEIPT_STATUS.CONFIRMED[0]],
    [RECEIPT_STATUS.REJECTED, CASHIER_TEXT.RECEIPT_STATUS.REJECTED[0]],
    [RECEIPT_STATUS.VOIDED, CASHIER_TEXT.RECEIPT_STATUS.VOIDED[0]],
    [REPORTED, T.REPORTED_FILTER],
];

// What a reason dialog does: reject a waiting transfer (BR-TT-08), void a receipt taken by mistake while its shift is
// open (BR-TT-09), or report it to the manager once that shift is closed (BR-TT-13)
const REASON_ACTION = {
    reject: { title: T.REJECT_TITLE, label: T.REJECT_REASON, note: null, submit: T.REJECT, run: rejectTransfer, done: T.DONE.REJECT, primary: false },
    void: { title: T.VOID_TITLE, label: T.VOID_REASON, note: T.VOID_NOTE, submit: T.VOID, run: voidReceipt, done: T.DONE.VOID, primary: false },
    report: { title: T.REPORT_TITLE, label: T.REPORT_REASON, note: T.REPORT_NOTE, submit: T.REPORT, run: reportReceipt, done: T.DONE.REPORT, primary: true },
};

const Summary = ({ receipt }) => (
    <dl className="mt-3 space-y-1.5 text-body-sm">
        <div className="flex justify-between gap-4">
            <dt className="text-muted">{T.PATIENT}</dt>
            <dd className="m-0 font-semibold text-ink">{receipt.patientName}</dd>
        </div>
        <div className="flex justify-between gap-4">
            <dt className="text-muted">{T.AMOUNT}</dt>
            <dd className="num m-0 font-semibold text-ink">{money(receipt.total)}</dd>
        </div>
    </dl>
);

const ReasonDialog = ({ kind, receipt, onClose, onDone }) => {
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
        onDone();
    };
    return (
        <Modal title={action.title(receipt.id)} onClose={() => !saving && onClose()} closeDisabled={saving}>
            <Summary receipt={receipt} />
            {action.note && <p className="mt-3 text-body-sm text-muted">{action.note}</p>}
            <div className="field mt-3">
                <label htmlFor="receipt-reason" className="label label-required">
                    {action.label}
                </label>
                <textarea id="receipt-reason" className="input" maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} />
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
const ConfirmDialog = ({ receipt, onClose, onDone }) => {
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

// Quản lý phiếu thu: every receipt of one day, with what may be done to it now
const CashierReceipts = () => {
    const lock = useCashShiftLock();
    const [date, setDate] = useState(clinicToday());
    const [filter, setFilter] = useState("");
    const [search, setSearch] = useState("");
    const [result, setResult] = useState(null);
    const [version, setVersion] = useState(0);
    const [dialog, setDialog] = useState(null);

    usePageTitle(T.LIST_TITLE);

    useEffect(() => {
        let active = true;
        const timer = setTimeout(() => {
            getReceiptList({ date, search }).then((response) => active && setResult({ key: `${date}|${search}|${version}`, ...response }));
        }, 250);
        return () => {
            active = false;
            clearTimeout(timer);
        };
    }, [date, search, version]);

    const loading = result?.key !== `${date}|${search}|${version}`;
    const all = result?.success ? result.data : [];
    const rows = all.filter((r) => !filter || (filter === REPORTED ? r.report && r.status === RECEIPT_STATUS.CONFIRMED : r.status === filter));
    const sumOf = (list) => list.reduce((s, r) => s + r.total, 0);
    const done = () => {
        setDialog(null);
        setVersion((v) => v + 1);
    };

    const actions = (r) => {
        if (r.status === RECEIPT_STATUS.PENDING && r.method !== METHOD.CASH) {
            return (
                <>
                    <button type="button" className="btn btn-primary h-8 px-3 text-sm" disabled={!lock.open} onClick={() => setDialog({ kind: "confirm", receipt: r })}>
                        {T.CONFIRM}
                    </button>
                    <button type="button" className="btn btn-secondary h-8 px-3 text-sm" disabled={!lock.open} onClick={() => setDialog({ kind: "reject", receipt: r })}>
                        {T.REJECT}
                    </button>
                </>
            );
        }
        if (r.status !== RECEIPT_STATUS.CONFIRMED) return null;
        if (r.locked) return <span className="text-caption text-muted">{T.LOCKED}</span>;
        if (r.shiftOpen) {
            return (
                <button type="button" className="btn btn-secondary h-8 px-3 text-sm text-danger" disabled={!lock.open} onClick={() => setDialog({ kind: "void", receipt: r })}>
                    {T.VOID}
                </button>
            );
        }
        if (r.report) return <span className="text-caption text-muted">{T.WAIT_MANAGER}</span>;
        return (
            <button type="button" className="btn btn-secondary h-8 px-3 text-sm" onClick={() => setDialog({ kind: "report", receipt: r })}>
                {T.REPORT}
            </button>
        );
    };

    return (
        <div className="app-content min-h-full space-y-5">
            <div>
                <h1 className="page-title">{T.LIST_TITLE}</h1>
                <p className="page-description">{T.LIST_DESC}</p>
            </div>
            <ShiftLockAlert lock={lock} />
            <Stats>
                <Stat label={T.TAKEN_IN_SHIFT} value={money(sumOf(all.filter((r) => r.status === RECEIPT_STATUS.CONFIRMED)))} tone="primary" />
                <Stat label={T.WAITING} value={all.filter((r) => r.status === RECEIPT_STATUS.PENDING).length} />
                <Stat label={T.VOIDED_IN_SHIFT} value={money(sumOf(all.filter((r) => r.status === RECEIPT_STATUS.VOIDED)))} />
                <Stat label={T.REPORTED_COUNT} value={all.filter((r) => r.report && r.status === RECEIPT_STATUS.CONFIRMED).length} />
            </Stats>
            <section className="rounded-xl border border-border bg-canvas p-5">
                <div className="mb-4 flex flex-wrap items-end gap-3">
                    <div className="field w-full sm:w-72">
                        <label htmlFor="receipt-search" className="label">
                            {T.SEARCH}
                        </label>
                        <input id="receipt-search" type="search" className="input" placeholder={T.SEARCH_PLACEHOLDER} value={search} onChange={(e) => setSearch(e.target.value)} />
                    </div>
                    <div className="field">
                        <label htmlFor="receipt-date" className="label">
                            {T.DATE}
                        </label>
                        <input id="receipt-date" type="date" className="input" value={date} max={clinicToday()} onChange={(e) => setDate(e.target.value || clinicToday())} />
                    </div>
                </div>
                <div className="mb-4 flex flex-wrap gap-2" role="group" aria-label={T.STATUS}>
                    {FILTERS.map(([value, label]) => (
                        <button
                            key={value || "all"}
                            type="button"
                            aria-pressed={filter === value}
                            className={cx("rounded-full border px-3 py-1 text-body-sm", filter === value ? "border-primary bg-primary-softer font-semibold text-primary" : "border-border text-muted")}
                            onClick={() => setFilter(value)}
                        >
                            {label}
                        </button>
                    ))}
                </div>
                {loading ? (
                    <PageSkeleton />
                ) : !result?.success ? (
                    <LoadError onRetry={() => setVersion((v) => v + 1)} />
                ) : (
                    <div className="table-wrap">
                        <table className="table">
                            <thead>
                                <tr>
                                    <th scope="col">{T.COLS.CODE}</th>
                                    <th scope="col">{T.COLS.TIME}</th>
                                    <th scope="col">{T.COLS.PATIENT}</th>
                                    <th scope="col">{T.COLS.ITEMS}</th>
                                    <th scope="col">{T.COLS.METHOD}</th>
                                    <th scope="col" className="text-right">
                                        {T.COLS.AMOUNT}
                                    </th>
                                    <th scope="col">{T.COLS.STATUS}</th>
                                    <th scope="col" className="text-right">
                                        {T.COLS.ACTIONS}
                                    </th>
                                </tr>
                            </thead>
                            <tbody>
                                {rows.length === 0 && (
                                    <tr>
                                        <td colSpan={8} className="py-8 text-center text-muted">
                                            {T.EMPTY}
                                        </td>
                                    </tr>
                                )}
                                {rows.map((r) => (
                                    <tr key={r.id}>
                                        <td className="num font-semibold whitespace-nowrap text-ink">{r.id}</td>
                                        <td className="num whitespace-nowrap">{r.createdAt?.slice(11, 16)}</td>
                                        <td>
                                            <Link to={getCashierAccountRoute(r.patientId)} className="font-semibold text-primary hover:underline">
                                                {r.patientName}
                                            </Link>
                                            <span className="block text-caption text-muted">{r.patientCode}</span>
                                        </td>
                                        <td className="min-w-48">
                                            {r.items.map((item, i) => (
                                                <span key={i} className="block">
                                                    {item}
                                                </span>
                                            ))}
                                        </td>
                                        <td className="whitespace-nowrap">
                                            {CASHIER_TEXT.METHODS[r.method] ?? r.method}
                                            {r.ref && <span className="num block text-caption text-muted">{r.ref}</span>}
                                        </td>
                                        <td className="num text-right font-semibold whitespace-nowrap text-ink">{money(r.total)}</td>
                                        <td>
                                            <LabelBadge map={CASHIER_TEXT.RECEIPT_STATUS} value={r.status} />
                                            {r.reason && <span className="block text-caption text-muted">{r.reason}</span>}
                                            {r.voidedBy && <span className="block text-caption text-muted">{[r.voidedBy, r.voidedAt?.replace("T", " ")].filter(Boolean).join(" · ")}</span>}
                                            {r.report && r.status === RECEIPT_STATUS.CONFIRMED && <span className="block text-caption text-muted">{T.REPORTED}</span>}
                                        </td>
                                        <td className="text-right whitespace-nowrap">
                                            <div className="flex justify-end gap-2">{actions(r)}</div>
                                        </td>
                                    </tr>
                                ))}
                            </tbody>
                        </table>
                    </div>
                )}
            </section>
            {dialog?.kind === "confirm" && <ConfirmDialog receipt={dialog.receipt} onClose={() => setDialog(null)} onDone={done} />}
            {dialog && dialog.kind !== "confirm" && <ReasonDialog kind={dialog.kind} receipt={dialog.receipt} onClose={() => setDialog(null)} onDone={done} />}
        </div>
    );
};

export default CashierReceipts;
