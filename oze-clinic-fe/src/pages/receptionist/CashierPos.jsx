import { useEffect, useMemo, useState } from "react";
import { Link, useLocation, useNavigate, useParams } from "react-router-dom";
import { toast } from "react-toastify";
import { money } from "@/components/reception/receptionUtils";
import BackLink from "@/components/navigation/BackLink";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import { LoadError, PageSkeleton } from "@/components/cashier/cashierUi";
import { PosCheckoutBar, PosCheckoutPanel } from "@/components/cashier/PosCheckout";
import { PosReceiptDialog, PosReviewDialog } from "@/components/cashier/PosDialogs";
import PosDueList from "@/components/cashier/PosDueList";
import PosOtherItems from "@/components/cashier/PosOtherItems";
import PosReceiptHistory from "@/components/cashier/PosReceiptHistory";
import { amountError, rowKeyOf, rowsOf } from "@/components/cashier/posRows";
import { ConfirmDialog, ReasonDialog } from "@/components/cashier/ReceiptActionDialogs";
import ShiftLockAlert from "@/components/cashier/ShiftLockAlert";
import useCashShiftLock from "@/components/cashier/useCashShiftLock";
import { usePageTitle } from "@/hooks/usePatientRecordNav";
import { collect, getEditableReceipt, getPaymentAccount, getReceipts, updateReceipt } from "@/services/cashierService";
import { LINE, METHOD, RECEIPT_STATUS } from "@/utils/cashier";
import { CASHIER_POS_TEXT as T, CASHIER_TEXT } from "@/utils/messages";
import { safeListSearch } from "@/utils/patientRecord";
import { ROUTES } from "@/utils/routes";

const POS_METHODS = [METHOD.CASH, METHOD.BANK_TRANSFER];
// A transfer receipt still waiting for the money
const waitingTransfer = (receipt) => receipt.status === RECEIPT_STATUS.PENDING && receipt.method !== METHOD.CASH;
const totalOf = (receipt) => receipt.lines.reduce((s, l) => s + l.amount, 0);
// What a receipt pays, by till row
const amountsByRow = (lines) => {
    const map = new Map();
    (lines ?? []).forEach((l) => {
        const key = rowKeyOf(l);
        if (key) map.set(key, (map.get(key) ?? 0) + l.amount);
    });
    return map;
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
    const redoAmounts = useMemo(() => (redo ? amountsByRow(redo.lines) : null), [redo]);
    const [state, setState] = useState(null);
    const [version, setVersion] = useState(0);
    const [picked, setPicked] = useState({});
    const [amounts, setAmounts] = useState({});
    const [method, setMethod] = useState(() => (POS_METHODS.includes(redo?.method) ? redo.method : METHOD.CASH));
    const [review, setReview] = useState(null);
    const [saving, setSaving] = useState(false);
    const [shown, setShown] = useState(null);
    // A waiting transfer being confirmed or failed by hand: { kind: "confirm" | "reject", receipt }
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
    const editAmounts = useMemo(() => (editing ? amountsByRow(editing.lines) : null), [editing]);
    const seed = redoAmounts ?? editAmounts;
    const dueRows = rows.filter((r) => r.take > 0 && !r.ahead);
    // Sessions not done yet: paid ahead only when the patient asks, so they start unticked
    const aheadRows = rows.filter((r) => r.take > 0 && r.ahead);
    const otherRows = rows.filter((r) => r.take <= 0);
    // From a "Cần thu ngay" row (?add=visit:12,period:5): only those lines start ticked, older debts stay unticked
    const urgentKeys = useMemo(() => new Set(new URLSearchParams(location.search).get("add")?.split(",").filter(Boolean) ?? []), [location.search]);
    const isPicked = (row) =>
        picked[row.key] ?? (seed ? seed.has(row.key) : row.ahead ? urgentKeys.has(row.key) : urgentKeys.size === 0 || urgentKeys.has(row.key));
    const amountOf = (row) => amounts[row.key] ?? seed?.get(row.key) ?? row.take;
    const lines = [...dueRows, ...aheadRows].filter(isPicked).map((row) => ({ ...row, amount: amountOf(row) }));
    const total = lines.reduce((s, l) => s + l.amount, 0);
    const valid = lines.every((l) => !amountError(l, l.amount));
    const blocked = !lock.open || !lines.length || !valid;
    const checkout = {
        lines,
        total,
        valid,
        method,
        onMethod: setMethod,
        blocked,
        onPay: () => setReview({ lines, total, method }),
    };
    const pick = (row, on) => {
        setPicked((s) => ({ ...s, [row.key]: on }));
        // Ticked again: back to the full amount, not what was typed before
        if (on)
            setAmounts((s) => {
                const rest = { ...s };
                delete rest[row.key];
                return rest;
            });
    };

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

    // Waiting transfers of this patient, in the shape the confirm / reject dialogs show
    const rowNames = new Map(rows.map((r) => [r.key, r.name]));
    const lineName = (line) => rowNames.get(rowKeyOf(line)) ?? (line.items ?? []).map((x) => x.name).join(", ");
    const waitingReceipts = view ? state.receipts.filter(waitingTransfer) : [];
    const asItem = (r) => ({ ...r, patientId: Number(patientId), patientName: view.name, patientCode: view.code, items: r.lines.map(lineName), total: totalOf(r) });
    const actDone = () => {
        setAct(null);
        setVersion((v) => v + 1);
    };

    return (
        <div className="space-y-6">
            <div>
                <div className="mb-2 flex min-w-0 items-center gap-3">
                    <BackLink to={listHref} label={CASHIER_TEXT.BACK_LIST_LABEL} />
                    <Breadcrumb
                        items={[{ label: CASHIER_TEXT.CRUMB }, { label: CASHIER_TEXT.LIST_TITLE, href: listHref }, { label: view?.name ?? T.TITLE }]}
                        className="min-w-0 flex-wrap max-sm:[&>*:nth-child(-n+2)]:hidden max-sm:[&>*:nth-last-child(-n+2)]:hidden"
                    />
                </div>
                <h1 className="page-title">{T.TITLE}</h1>
                {view && (
                    <p className="mt-1 text-body-sm">
                        <b className="font-semibold text-ink">{view.name}</b>{" "}
                        <span className="num text-muted">
                            · {view.code} · {String(view.phone ?? "").replace(/^\+84/, "0")}
                        </span>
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
            {view &&
                waitingReceipts.map((r) => (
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
            {loading ? (
                <PageSkeleton />
            ) : !view ? (
                <LoadError onRetry={() => setVersion((v) => v + 1)} />
            ) : dueRows.length === 0 && aheadRows.length === 0 ? (
                // Nothing to take now: the patient's items and receipts only, no till
                <div className="space-y-6">
                    <PosOtherItems rows={otherRows} standalone />
                    <PosReceiptHistory receipts={state.receipts} onOpen={setShown} />
                </div>
            ) : (
                <>
                    <div className="grid grid-cols-1 items-start gap-6 xl:grid-cols-[minmax(0,1fr)_22rem]">
                        <div className="min-w-0 space-y-6">
                            {[
                                [false, dueRows],
                                [true, aheadRows],
                            ].map(
                                ([ahead, list]) =>
                                    list.length > 0 && (
                                        <PosDueList
                                            key={ahead ? "ahead" : "due"}
                                            ahead={ahead}
                                            rows={list}
                                            isPicked={isPicked}
                                            onPick={pick}
                                            amountOf={amountOf}
                                            onAmount={(row, amount) => setAmounts((s) => ({ ...s, [row.key]: amount }))}
                                            errorOf={(row) => amountError(row, amountOf(row))}
                                        />
                                    ),
                            )}
                            <PosOtherItems rows={otherRows} />
                            <PosReceiptHistory receipts={state.receipts} onOpen={setShown} />
                        </div>
                        <PosCheckoutPanel checkout={checkout} />
                    </div>
                    <PosCheckoutBar checkout={checkout} />
                </>
            )}
            {review && <PosReviewDialog patient={view} review={review} saving={saving} onBack={() => setReview(null)} onSave={save} />}
            {shown && <PosReceiptDialog patientId={Number(patientId)} receipt={shown} onClose={closeShown} onSettled={(status) => setShown((r) => (r ? { ...r, status } : r))} />}
            {act?.kind === "confirm" && <ConfirmDialog receipt={asItem(act.receipt)} onClose={() => setAct(null)} onDone={actDone} />}
            {act?.kind === "reject" && <ReasonDialog kind="reject" receipt={asItem(act.receipt)} onClose={() => setAct(null)} onDone={actDone} />}
        </div>
    );
};

export default CashierPos;
