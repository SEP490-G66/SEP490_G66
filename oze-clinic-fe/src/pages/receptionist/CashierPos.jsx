import { useEffect, useMemo, useState } from "react";
import { Link, useLocation, useNavigate, useParams } from "react-router-dom";
import { toast } from "react-toastify";
import BackLink from "@/components/navigation/BackLink";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import { money } from "@/components/reception/receptionUtils";
import { LabelBadge, LoadError, PageSkeleton, Stat, Stats } from "@/components/cashier/cashierUi";
import { rowKeyOf, rowsOf } from "@/components/cashier/posRows";
import { ConfirmDialog, ReasonDialog } from "@/components/cashier/ReceiptActionDialogs";
import ReceiptLines from "@/components/cashier/ReceiptLines";
import ShiftLockAlert from "@/components/cashier/ShiftLockAlert";
import TransferQrPanel from "@/components/cashier/TransferQrPanel";
import useCashShiftLock from "@/components/cashier/useCashShiftLock";
import Modal from "@/components/ui/Modal";
import { usePageTitle } from "@/hooks/usePatientRecordNav";
import { collect, getEditableReceipt, getPaymentAccount, getReceipts, updateReceipt } from "@/services/cashierService";
import { LINE, METHOD, RECEIPT_STATUS } from "@/utils/cashier";
import { cx } from "@/utils/cx";
import { CASHIER_POS_TEXT as T, CASHIER_TEXT } from "@/utils/messages";
import { safeListSearch } from "@/utils/patientRecord";
import { ROUTES } from "@/utils/routes";

const POS_METHODS = [METHOD.CASH, METHOD.BANK_TRANSFER];

// A transfer receipt still waiting for the money
const waitingTransfer = (receipt) => receipt.status === RECEIPT_STATUS.PENDING && receipt.method !== METHOD.CASH;
const totalOf = (receipt) => receipt.lines.reduce((s, l) => s + l.amount, 0);

// A waiting transfer is changed from the till itself (Thanh toán), so the dialog only shows it
const ReceiptDialog = ({ patientId, receipt, onClose, onSettled }) => {
    const total = totalOf(receipt);
    const waiting = waitingTransfer(receipt);
    return (
        <Modal
            size="lg"
            title={T.RECEIPT(receipt.id)}
            description={[receipt.createdAt?.replace("T", " "), receipt.receivedBy && T.MADE_BY(receipt.receivedBy)].filter(Boolean).join(" · ")}
            onClose={onClose}
        >
            <ReceiptLines lines={receipt.lines} describe={(line) => line.name} className="mt-3" />
            <div className="mt-3 flex items-baseline justify-between rounded-lg bg-primary-softer px-4 py-3">
                <span className="text-muted">{T.RECEIPT_TOTAL}</span>
                <span className="num font-heading text-heading-3 font-bold whitespace-nowrap text-ink">{money(total)}</span>
            </div>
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

// Thu tiền: one patient at the till (BR-TT-01..07). Pick the items, set the amount of each, pick cash or a QR transfer,
// check the receipt, then save it. Cash counts at once; a transfer waits for SePay (or a confirmation by hand).
const CashierPos = () => {
    const { patientId } = useParams();
    const location = useLocation();
    const navigate = useNavigate();
    const lock = useCashShiftLock();
    // Lập lại after Hoàn tác (from Quản lý phiếu thu): what the undone receipt held starts ticked with its amounts
    const redo = location.state?.redo ?? null;
    const redoAmounts = useMemo(
        () => (redo ? new Map((redo.lines ?? []).map((l) => [rowKeyOf(l), l.amount]).filter(([key]) => key)) : null),
        [redo],
    );
    const [state, setState] = useState(null);
    const [version, setVersion] = useState(0);
    const [picked, setPicked] = useState({});
    const [amounts, setAmounts] = useState({});
    const [method, setMethod] = useState(() => (POS_METHODS.includes(redo?.method) ? redo.method : METHOD.CASH));
    const [review, setReview] = useState(null);
    const [saving, setSaving] = useState(false);
    const [shown, setShown] = useState(null);
    // A waiting transfer being worked on: { kind: "edit" | "confirm" | "reject", receipt }
    const [act, setAct] = useState(null);

    usePageTitle(T.DOC_TITLE);

    useEffect(() => {
        let active = true;
        Promise.all([getPaymentAccount(patientId), getReceipts({ patientId })]).then(async ([account, receipts]) => {
            const list = receipts.success ? receipts.data : [];
            // The newest transfer still waiting goes back into the till: its items start ticked with its amounts and its
            // method, and Thanh toán changes that receipt (same code) instead of making a second one
            const waiting = list.find(waitingTransfer) ?? null;
            const editable = waiting ? await getEditableReceipt({ patientId, receiptId: waiting.id }) : null;
            if (!active) return;
            const editing = editable?.success ? editable.data.receipt : null;
            setState({
                key: `${patientId}|${version}`,
                account: editing ? { success: true, data: editable.data.view } : account,
                receipts: list,
                editing,
            });
            setPicked({});
            setAmounts({});
            if (editing && !redo) setMethod(POS_METHODS.includes(editing.method) ? editing.method : METHOD.BANK_TRANSFER);
        });
        return () => {
            active = false;
        };
        // redo only seeds the first load
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [patientId, version]);

    const loading = state?.key !== `${patientId}|${version}`;
    const view = !loading && state?.account.success ? state.account.data : null;
    const rows = useMemo(() => (view ? rowsOf(view) : []), [view]);
    const editing = view ? (state.editing ?? null) : null;
    // What the waiting transfer pays, by till row
    const editAmounts = useMemo(() => {
        if (!editing) return null;
        const map = new Map();
        editing.lines.forEach((l) => {
            const key = rowKeyOf(l);
            if (key) map.set(key, (map.get(key) ?? 0) + l.amount);
        });
        return map;
    }, [editing]);
    const takeable = rows.filter((r) => r.take > 0);
    // From a "Cần thu ngay" row (?add=visit:12,period:5): only those lines start ticked, older debts stay unticked
    const urgentKeys = useMemo(() => new Set(new URLSearchParams(location.search).get("add")?.split(",").filter(Boolean) ?? []), [location.search]);
    const seed = redoAmounts ?? editAmounts;
    const isPicked = (row) => picked[row.key] ?? (seed ? seed.has(row.key) : urgentKeys.size === 0 || urgentKeys.has(row.key));
    const amountOf = (row) => amounts[row.key] ?? String(seed?.get(row.key) ?? row.take);
    const lines = takeable.filter(isPicked).map((row) => ({ ...row, amount: Number(amountOf(row)) }));
    const total = lines.reduce((s, l) => s + (Number.isFinite(l.amount) ? l.amount : 0), 0);
    // BR-TT-05: partial payments are fine, more than what is still owed is not
    const error = !lines.length
        ? T.ERR_NONE
        : lines.some((l) => !Number.isInteger(l.amount) || l.amount <= 0)
          ? T.ERR_AMOUNT
          : lines.some((l) => l.amount > l.take)
            ? T.ERR_OVER
            : null;

    const listSearch = safeListSearch(location.state?.listSearch);
    const listHref = `${ROUTES.RECEPTION_PAYMENTS}${listSearch}`;
    // Done with the receipt being issued again (saved, or dismissed): drop it so a reload starts clean
    const endRedo = () => navigate(`${location.pathname}${location.search}`, { replace: true, state: { ...location.state, redo: undefined } });

    const save = async () => {
        setSaving(true);
        const sent = review.lines.map((l) => ({ ...l.line, amount: l.amount }));
        const result = editing
            ? await updateReceipt({ patientId: Number(patientId), receiptId: editing.id, method: review.method, lines: sent })
            : await collect({ patientId: Number(patientId), method: review.method, lines: sent });
        setSaving(false);
        if (!result.success) {
            toast.error(result.message);
            return;
        }
        const names = new Map(review.lines.map((l) => [l.line.kind === LINE.VISIT_SERVICE ? `v${l.line.visitId}` : `${l.line.kind}${l.line.periodId ?? l.line.planId}`, l.name]));
        const named = {
            ...result.data,
            lines: result.data.lines.map((l) => ({
                ...l,
                name: names.get(l.kind === LINE.VISIT_SERVICE ? `v${l.visitId}` : `${l.kind}${l.periodId ?? l.planId}`) ?? "",
            })),
        };
        setReview(null);
        if (redo) endRedo();
        setShown(named);
        toast.success(!editing ? T.SAVED(result.data.id) : review.method === METHOD.CASH ? T.EDIT_SAVED_CASH(result.data.id) : T.PAY_UPDATED(result.data.id));
    };

    const closeShown = () => {
        setShown(null);
        setVersion((v) => v + 1);
    };

    // Waiting transfers of this patient, with each line named like its till row
    const rowNames = new Map(rows.map((r) => [r.key, r.name]));
    const lineName = (line) => rowNames.get(rowKeyOf(line)) ?? (line.items ?? []).map((x) => x.name).join(", ");
    const waitingReceipts = view ? state.receipts.filter(waitingTransfer) : [];
    // The shape the confirm / reject dialogs show
    const asItem = (r) => ({ ...r, patientId: Number(patientId), patientName: view.name, patientCode: view.code, items: r.lines.map(lineName), total: totalOf(r) });
    const actDone = () => {
        setAct(null);
        setVersion((v) => v + 1);
    };

    return (
        <div className="app-content min-h-full space-y-5">
            <div>
                <div className="mb-2 flex items-center gap-3">
                    <BackLink to={listHref} label={CASHIER_TEXT.BACK_LIST_LABEL} />
                    <Breadcrumb
                        items={[{ label: CASHIER_TEXT.CRUMB }, { label: CASHIER_TEXT.LIST_TITLE, href: listHref }, { label: view?.name ?? T.TITLE }]}
                        className="min-w-0 flex-wrap"
                    />
                </div>
                <h1 className="page-title">{T.TITLE}</h1>
                {view && (
                    <p className="page-description">
                        <b className="text-ink">{view.name}</b> · <span className="num">{view.code}</span> ·{" "}
                        <span className="num">{String(view.phone ?? "").replace(/^\+84/, "0")}</span>
                    </p>
                )}
            </div>
            <ShiftLockAlert lock={lock} />
            {redo && (
                <div role="status" className="alert alert-info flex flex-wrap items-center gap-3">
                    <span className="min-w-60 flex-1">{T.REDO_NOTE(redo.id, money(redo.total ?? 0))}</span>
                    <Link to={ROUTES.RECEPTION_PAYMENTS} className="btn btn-secondary h-9">
                        {T.REDO_OTHER_PATIENT}
                    </Link>
                    <button type="button" className="btn btn-secondary h-9" onClick={endRedo}>
                        {T.REDO_DISMISS}
                    </button>
                </div>
            )}
            {loading ? (
                <PageSkeleton />
            ) : !view ? (
                <LoadError onRetry={() => setVersion((v) => v + 1)} />
            ) : (
                <>
                    {waitingReceipts.map((r) => (
                        <div key={r.id} role="status" className="alert alert-info flex flex-wrap items-center gap-3">
                            <span className="min-w-60 flex-1">
                                <b className="num text-ink">{T.PENDING_BAR(r.id, money(totalOf(r)))}</b>
                                <span className="block text-caption">{r.id === editing?.id ? T.PENDING_BAR_IN_TILL : T.PENDING_BAR_HINT}</span>
                            </span>
                            <div className="flex flex-wrap gap-2">
                                <button type="button" className="btn btn-secondary h-9" disabled={!lock.open} onClick={() => setAct({ kind: "confirm", receipt: r })}>
                                    {T.CONFIRM_SUBMIT}
                                </button>
                                <button type="button" className="btn btn-secondary h-9" disabled={!lock.open} onClick={() => setAct({ kind: "reject", receipt: r })}>
                                    {T.REJECT}
                                </button>
                            </div>
                        </div>
                    ))}
                    <Stats>
                        <Stat label={CASHIER_TEXT.NOW_DUE} value={money(view.owed)} tone="primary" />
                        {view.pending > 0 && <Stat label={CASHIER_TEXT.PENDING_TOTAL} value={money(view.pending)} />}
                        {view.refundable > 0 && <Stat label={CASHIER_TEXT.PLAN_REFUND} value={money(view.refundable)} />}
                    </Stats>
                    <div className="grid items-start gap-5 xl:grid-cols-[minmax(0,1fr)_22rem]">
                        <div className="space-y-5">
                            <section className="rounded-xl border border-border bg-canvas" aria-labelledby="pos-items-title">
                                <h2 id="pos-items-title" className="section-title px-5 pt-4 pb-2">
                                    {T.ITEMS}
                                </h2>
                                {rows.length === 0 ? (
                                    <p className="px-5 pb-6 text-body-sm text-muted">{T.NOTHING}</p>
                                ) : (
                                    <div className="table-wrap">
                                        <table className="table">
                                            <thead>
                                                <tr>
                                                    <th className="w-10" scope="col">
                                                        <span className="sr-only">{T.PICKED}</span>
                                                    </th>
                                                    <th scope="col">{T.COL_ITEM}</th>
                                                    <th scope="col" className="text-right">
                                                        {T.COL_VALUE}
                                                    </th>
                                                    <th scope="col" className="text-right">
                                                        {T.COL_LEFT}
                                                    </th>
                                                    <th scope="col">{T.COL_STATUS}</th>
                                                    <th scope="col" className="text-right">
                                                        {T.COL_TAKE}
                                                    </th>
                                                </tr>
                                            </thead>
                                            <tbody>
                                                {rows.map((row) => {
                                                    const can = row.take > 0;
                                                    return (
                                                        <tr key={row.key} className={cx(!can && "text-muted")}>
                                                            <td>
                                                                {can && (
                                                                    <input
                                                                        type="checkbox"
                                                                        className="size-4 accent-primary"
                                                                        aria-label={T.PICK(row.name)}
                                                                        checked={isPicked(row)}
                                                                        onChange={(e) =>
                                                                            setPicked((s) => ({
                                                                                ...s,
                                                                                [row.key]: e.target.checked,
                                                                            }))
                                                                        }
                                                                    />
                                                                )}
                                                            </td>
                                                            <td>
                                                                <span className={cx("font-semibold", can ? "text-ink" : "text-muted")}>{row.name}</span>
                                                                {row.sub && <span className="block text-caption text-muted">{row.sub}</span>}
                                                            </td>
                                                            <td className="num text-right whitespace-nowrap">{money(row.value)}</td>
                                                            <td className="num text-right whitespace-nowrap">{row.ready || can ? money(row.left) : "—"}</td>
                                                            <td>
                                                                <LabelBadge map={T.ITEM_STATUS} value={row.status} />
                                                            </td>
                                                            <td className="text-right">
                                                                {can && (
                                                                    <input
                                                                        type="number"
                                                                        min={1}
                                                                        step={1}
                                                                        inputMode="numeric"
                                                                        className="input num w-36 text-right"
                                                                        aria-label={T.TAKE_LABEL(row.name)}
                                                                        disabled={!isPicked(row)}
                                                                        value={amountOf(row)}
                                                                        onChange={(e) =>
                                                                            setAmounts((s) => ({
                                                                                ...s,
                                                                                [row.key]: e.target.value,
                                                                            }))
                                                                        }
                                                                    />
                                                                )}
                                                            </td>
                                                        </tr>
                                                    );
                                                })}
                                            </tbody>
                                        </table>
                                    </div>
                                )}
                            </section>
                            <section className="rounded-xl border border-border bg-canvas p-5" aria-labelledby="pos-history-title">
                                <div className="mb-2 flex items-center justify-between gap-3">
                                    <h2 id="pos-history-title" className="section-title">
                                        {T.HISTORY}
                                    </h2>
                                    <Link to={ROUTES.RECEPTION_RECEIPTS} className="text-body-sm font-semibold text-primary hover:underline">
                                        {T.OPEN_RECEIPTS}
                                    </Link>
                                </div>
                                {state.receipts.length === 0 ? (
                                    <p className="text-body-sm text-muted">{T.NO_HISTORY}</p>
                                ) : (
                                    <ul className="divide-y divide-border">
                                        {state.receipts.map((r) => (
                                            <li key={r.id} className="flex flex-wrap items-center justify-between gap-3 py-2 text-body-sm">
                                                <span className="num font-semibold text-ink">{r.id}</span>
                                                <span className="text-muted">{r.createdAt?.replace("T", " ")}</span>
                                                <span className="num ml-auto font-semibold text-ink">{money(r.lines.reduce((s, l) => s + l.amount, 0))}</span>
                                                <LabelBadge map={CASHIER_TEXT.RECEIPT_STATUS} value={r.status} />
                                            </li>
                                        ))}
                                    </ul>
                                )}
                            </section>
                        </div>
                        <aside className="rounded-xl border border-border bg-canvas p-5 xl:sticky xl:top-4" aria-labelledby="pos-checkout-title">
                            <h2 id="pos-checkout-title" className="section-title mb-3">
                                {T.CHECKOUT}
                            </h2>
                            <dl className="space-y-1.5 text-body-sm">
                                <div className="flex justify-between">
                                    <dt className="text-muted">{T.PICKED}</dt>
                                    <dd className="m-0 font-semibold text-ink">{T.PICKED_COUNT(lines.length)}</dd>
                                </div>
                                <div className="flex justify-between">
                                    <dt className="text-muted">{T.SERVICE_TOTAL}</dt>
                                    <dd className="num m-0 font-semibold text-ink">{money(total)}</dd>
                                </div>
                            </dl>
                            <div className="my-3 rounded-lg bg-primary-softer px-4 py-3">
                                <p className="text-caption text-muted">{T.TOTAL}</p>
                                <p className="num font-heading text-heading-2 font-bold text-ink">{money(total)}</p>
                            </div>
                            <fieldset>
                                <legend className="label label-required mb-1.5">{T.METHOD}</legend>
                                {POS_METHODS.map((m) => (
                                    <label key={m} className="mb-1.5 flex cursor-pointer items-center gap-2 rounded-lg border border-border px-3 py-2 text-body-sm">
                                        <input type="radio" name="pos-method" className="accent-primary" checked={method === m} onChange={() => setMethod(m)} />
                                        {T.METHODS[m]}
                                    </label>
                                ))}
                            </fieldset>
                            {takeable.length > 0 && error && (
                                <p role="alert" className="mt-2 text-body-sm text-danger">
                                    {error}
                                </p>
                            )}
                            <button type="button" className="btn btn-primary mt-3 h-11 w-full" disabled={!lock.open || !!error} onClick={() => setReview({ lines, total, method })}>
                                {T.PAY(money(total))}
                            </button>
                        </aside>
                    </div>
                </>
            )}
            {review && (
                <Modal title={T.REVIEW} description={`${view.name} · ${view.code}`} onClose={() => !saving && setReview(null)} closeDisabled={saving}>
                    <dl className="mt-3 space-y-1.5 text-body-sm">
                        {review.lines.map((l) => (
                            <div key={l.key} className="flex justify-between gap-4">
                                <dt className="text-muted">{l.name}</dt>
                                <dd className="num m-0 font-semibold text-ink">{money(l.amount)}</dd>
                            </div>
                        ))}
                    </dl>
                    <div className="mt-3 flex items-baseline justify-between rounded-lg bg-primary-softer px-4 py-3">
                        <span className="text-muted">{T.RECEIPT_TOTAL}</span>
                        <span className="num font-heading text-heading-3 font-bold text-ink">{money(review.total)}</span>
                    </div>
                    <p className="mt-3 text-body-sm">
                        <span className="text-muted">{T.METHOD}: </span>
                        <b className="text-ink">{T.METHODS[review.method]}</b>
                    </p>
                    <div className="modal-actions">
                        <button type="button" className="btn btn-secondary" disabled={saving} onClick={() => setReview(null)}>
                            {T.BACK}
                        </button>
                        <button type="button" className="btn btn-primary" disabled={saving} onClick={save}>
                            {saving && <span className="btn-spinner" aria-hidden="true" />}
                            {review.method === METHOD.CASH ? T.CONFIRM_CASH : T.MAKE_QR}
                        </button>
                    </div>
                </Modal>
            )}
            {shown && (
                <ReceiptDialog
                    patientId={Number(patientId)}
                    receipt={shown}
                    onClose={closeShown}
                    onSettled={(status) => setShown((r) => (r ? { ...r, status } : r))}
                />
            )}
            {act?.kind === "confirm" && <ConfirmDialog receipt={asItem(act.receipt)} onClose={() => setAct(null)} onDone={actDone} />}
            {act?.kind === "reject" && <ReasonDialog kind="reject" receipt={asItem(act.receipt)} onClose={() => setAct(null)} onDone={actDone} />}
        </div>
    );
};

export default CashierPos;
