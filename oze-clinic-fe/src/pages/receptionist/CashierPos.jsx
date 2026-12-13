import { useEffect, useMemo, useState } from "react";
import { useLocation, useParams } from "react-router-dom";
import { toast } from "react-toastify";
import BackLink from "@/components/navigation/BackLink";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import { LoadError, PageSkeleton } from "@/components/cashier/cashierUi";
import { PosCheckoutBar, PosCheckoutPanel } from "@/components/cashier/PosCheckout";
import { PosReceiptDialog, PosReviewDialog } from "@/components/cashier/PosDialogs";
import PosDueList from "@/components/cashier/PosDueList";
import PosOtherItems from "@/components/cashier/PosOtherItems";
import PosReceiptHistory from "@/components/cashier/PosReceiptHistory";
import { amountError, rowsOf } from "@/components/cashier/posRows";
import ShiftLockAlert from "@/components/cashier/ShiftLockAlert";
import useCashShiftLock from "@/components/cashier/useCashShiftLock";
import { usePageTitle } from "@/hooks/usePatientRecordNav";
import { collect, getPaymentAccount, getReceipts } from "@/services/cashierService";
import { LINE, METHOD } from "@/utils/cashier";
import { CASHIER_POS_TEXT as T, CASHIER_TEXT } from "@/utils/messages";
import { safeListSearch } from "@/utils/patientRecord";
import { ROUTES } from "@/utils/routes";

// Thu tiền: one patient at the till (BR-TT-01..07). Pick the items, set the amount of each, pick cash or a QR transfer,
// check the receipt, then save it. Cash counts at once; a transfer waits for SePay (or a confirmation by hand).
const CashierPos = () => {
    const { patientId } = useParams();
    const location = useLocation();
    const lock = useCashShiftLock();
    const [state, setState] = useState(null);
    const [version, setVersion] = useState(0);
    const [picked, setPicked] = useState({});
    const [amounts, setAmounts] = useState({});
    const [method, setMethod] = useState(METHOD.CASH);
    const [review, setReview] = useState(null);
    const [saving, setSaving] = useState(false);
    const [shown, setShown] = useState(null);

    usePageTitle(T.DOC_TITLE);

    useEffect(() => {
        let active = true;
        Promise.all([getPaymentAccount(patientId), getReceipts({ patientId })]).then(([account, receipts]) => {
            if (!active) return;
            setState({
                key: `${patientId}|${version}`,
                account,
                receipts: receipts.success ? receipts.data : [],
            });
            setPicked({});
            setAmounts({});
        });
        return () => {
            active = false;
        };
    }, [patientId, version]);

    const loading = state?.key !== `${patientId}|${version}`;
    const view = !loading && state?.account.success ? state.account.data : null;
    const rows = useMemo(() => (view ? rowsOf(view) : []), [view]);
    const dueRows = rows.filter((r) => r.take > 0 && !r.ahead);
    // Sessions not done yet: paid ahead only when the patient asks, so they start unticked
    const aheadRows = rows.filter((r) => r.take > 0 && r.ahead);
    const otherRows = rows.filter((r) => r.take <= 0);
    // From a "Cần thu ngay" row (?add=visit:12,period:5): only those lines start ticked, older debts stay unticked
    const urgentKeys = useMemo(() => new Set(new URLSearchParams(location.search).get("add")?.split(",").filter(Boolean) ?? []), [location.search]);
    const isPicked = (row) => picked[row.key] ?? (row.ahead ? urgentKeys.has(row.key) : urgentKeys.size === 0 || urgentKeys.has(row.key));
    const amountOf = (row) => amounts[row.key] ?? row.take;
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

    const save = async () => {
        setSaving(true);
        const result = await collect({
            patientId: Number(patientId),
            method,
            lines: review.lines.map((l) => ({ ...l.line, amount: l.amount })),
        });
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
        setShown(named);
        toast.success(T.SAVED(result.data.id));
    };

    const closeShown = () => {
        setShown(null);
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
        </div>
    );
};

export default CashierPos;
