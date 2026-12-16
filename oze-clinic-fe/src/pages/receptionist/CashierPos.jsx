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
import { ITEM_STATE, groupsOf, itemKeysOf, linesOfItems } from "@/components/cashier/posRows";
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
const sameTarget = (a, b) => a.kind === b.kind && (a.kind === LINE.VISIT_SERVICE ? a.visitId === b.visitId : a.periodId === b.periodId);

// Thu tiền: one patient at the till (BR-TT-01..07). Each visit lists what was done in it (exam, X-ray, each procedure)
// with its price; tick what the patient pays now (each at its full price), pick cash or a QR transfer, check the
// receipt, then save it. Cash counts at once; a transfer waits for SePay (or a confirmation by hand).
const CashierPos = () => {
    const { patientId } = useParams();
    const location = useLocation();
    const navigate = useNavigate();
    const lock = useCashShiftLock();
    // Lập lại after Hoàn tác (from Quản lý phiếu thu): what the undone receipt held starts ticked with its amounts
    const redo = location.state?.redo ?? null;
    const [state, setState] = useState(null);
    const [version, setVersion] = useState(0);
    const [picked, setPicked] = useState({});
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
    const groups = useMemo(() => (view ? groupsOf(view) : []), [view]);
    const editing = view ? (state.editing ?? null) : null;
    // A receipt changed or issued again: the items it paid start ticked
    const editKeys = useMemo(() => (editing ? itemKeysOf(editing.lines, groups) : null), [editing, groups]);
    const redoKeys = useMemo(() => (redo ? itemKeysOf(redo.lines, groups) : null), [redo, groups]);
    const seed = redoKeys ?? editKeys;
    const dueGroups = groups.filter((g) => g.due > 0 && !g.ahead);
    // Sessions not done yet: paid ahead only when the patient asks, so they start unticked
    const aheadGroups = groups.filter((g) => g.due > 0 && g.ahead);
    // Visits paid or waiting for a transfer, newest first
    const otherRows = groups
        .filter((g) => g.due <= 0 && !g.ahead)
        .slice(0, 10)
        .map((g) => ({ key: g.key, name: g.name, sub: [], items: g.items, value: g.value, status: g.status }));
    // From a "Cần thu ngay" row (?add=visit:12,period:5): only those visits start ticked, older debts stay unticked
    const urgentKeys = useMemo(() => new Set(new URLSearchParams(location.search).get("add")?.split(",").filter(Boolean) ?? []), [location.search]);
    const aheadKeys = useMemo(() => new Set(aheadGroups.flatMap((g) => g.items.map((i) => i.key))), [aheadGroups]);
    const isPicked = (item) =>
        picked[item.key] ??
        (seed ? seed.has(item.key) : aheadKeys.has(item.key) ? urgentKeys.has(item.part.key) : urgentKeys.size === 0 || urgentKeys.has(item.part.key));
    const pickedItems = [...dueGroups, ...aheadGroups].flatMap((g) => g.items.filter((i) => i.state === ITEM_STATE.DUE && isPicked(i)));
    const lines = pickedItems.map((i) => ({ key: i.key, name: i.name, short: i.name, amount: i.left }));
    const total = lines.reduce((s, l) => s + l.amount, 0);
    const blocked = !lock.open || !lines.length;
    const checkout = {
        lines,
        total,
        valid: true,
        method,
        onMethod: setMethod,
        blocked,
        onPay: () => setReview({ lines, total, method, sent: linesOfItems(pickedItems) }),
    };
    const pick = (item, on) => setPicked((s) => ({ ...s, [item.key]: on }));

    const listSearch = safeListSearch(location.state?.listSearch);
    const listHref = `${ROUTES.RECEPTION_PAYMENTS}${listSearch}`;
    // Done with the receipt being issued again (saved, or dismissed): drop it so a reload starts clean
    const endRedo = () => navigate(`${location.pathname}${location.search}`, { replace: true, state: { ...location.state, redo: undefined } });

    const save = async () => {
        setSaving(true);
        const sent = review.sent;
        const result = editing
            ? await updateReceipt({ patientId: Number(patientId), receiptId: editing.id, method: review.method, lines: sent })
            : await collect({ patientId: Number(patientId), method: review.method, lines: sent });
        setSaving(false);
        if (!result.success) {
            toast.error(result.message);
            return;
        }
        // The receipt shows each item paid with its price
        const named = { ...result.data, lines: review.lines };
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
    const allItems = groups.flatMap((g) => g.items);
    const lineName = (line) => {
        const own = allItems.filter((i) => sameTarget(i.part.line, line));
        const paid = line.itemIds?.length ? own.filter((i) => line.itemIds.includes(i.id)) : own;
        return (paid.length ? paid : (line.items ?? [])).map((x) => x.name).join(", ");
    };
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
            ) : dueGroups.length === 0 && aheadGroups.length === 0 ? (
                // Nothing to take now: the patient's items and receipts only, no till
                <div className="space-y-6">
                    <PosOtherItems rows={otherRows} standalone />
                    <PosReceiptHistory receipts={state.receipts} onOpen={setShown} />
                </div>
            ) : (
                <>
                    <div className="grid grid-cols-1 items-start gap-6 xl:grid-cols-[minmax(0,1fr)_22rem]">
                        <div className="min-w-0 space-y-6">
                            {dueGroups.length > 0 && <PosDueList groups={dueGroups} isPicked={isPicked} onPick={pick} />}
                            {aheadGroups.length > 0 && <PosDueList ahead groups={aheadGroups} isPicked={isPicked} onPick={pick} />}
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
