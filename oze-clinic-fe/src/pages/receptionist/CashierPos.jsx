import { useEffect, useMemo, useState } from "react";
import { Link, useLocation, useParams } from "react-router-dom";
import { toast } from "react-toastify";
import BackLink from "@/components/navigation/BackLink";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import { money } from "@/components/reception/receptionUtils";
import { LabelBadge, LoadError, PageSkeleton, Stat, Stats } from "@/components/cashier/cashierUi";
import ShiftLockAlert from "@/components/cashier/ShiftLockAlert";
import TransferQrPanel from "@/components/cashier/TransferQrPanel";
import useCashShiftLock from "@/components/cashier/useCashShiftLock";
import Modal from "@/components/ui/Modal";
import { usePageTitle } from "@/hooks/usePatientRecordNav";
import { collect, getPaymentAccount, getReceipts } from "@/services/cashierService";
import { LINE, METHOD, RECEIPT_STATUS } from "@/utils/cashier";
import { cx } from "@/utils/cx";
import { formatDate } from "@/utils/format";
import { CASHIER_POS_TEXT as T, CASHIER_TEXT } from "@/utils/messages";
import { safeListSearch } from "@/utils/patientRecord";
import { ROUTES } from "@/utils/routes";

const POS_METHODS = [METHOD.CASH, METHOD.BANK_TRANSFER];

const statusOf = ({ ready, left, take }) => {
    if (!ready) return "NOT_YET";
    if (left <= 0) return "PAID";
    return take > 0 ? "DUE" : "PENDING";
};

<<<<<<< HEAD
// Every amount this patient can owe, as rows of the till: each treatment session (đợt, BR-TT-01) and each walk-in
// visit. Only what was done takes money. take = the most that may be taken now (pending transfers are held).
const rowsOf = (view) => {
    const rows = [];
    view.plans.forEach((plan) => {
        plan.periods.forEach((p) => {
            const value = p.amount;
            rows.push({
                key: `period:${p.id}`,
                group: "PERIOD",
                name: T.PERIOD_ITEM(p.seq, p.name || plan.name),
                sub: [plan.name, p.date && formatDate(p.date)].filter(Boolean).join(" · "),
                value,
                left: p.finished ? p.due : value - p.paid,
                take: p.collectable ? p.ceiling : 0,
                ready: p.finished,
                line: { kind: LINE.PERIOD, planId: plan.id, periodId: p.id },
=======
// Every amount this patient can owe, as rows of the till: the deposit still to pay, a plan paid in full, each treatment
// session (đợt, BR-TT-01), and each walk-in visit. take = the most that may be taken now (pending transfers are held).
// A session not due yet may be paid ahead (the whole plan at once): it can be ticked but starts unticked.
const rowsOf = (view) => {
    const rows = [];
    view.plans.forEach((plan) => {
        if (plan.option === OPTION.DEPOSIT) {
            const left = Math.max(0, plan.depositRequired - plan.depositPaid);
            rows.push({ key: `dep:${plan.id}`, group: "DEPOSIT", name: T.DEPOSIT_ITEM(plan.name), value: plan.depositRequired, left, take: plan.depositToPay, ready: true, line: { kind: LINE.DEPOSIT, planId: plan.id } });
        }
        if (plan.option === OPTION.FULL) {
            rows.push({ key: `full:${plan.id}`, group: "FULL", name: T.FULL_ITEM(plan.name), value: plan.planPrice, left: plan.fullDue, take: plan.fullCeiling, ready: true, line: { kind: LINE.FULL, planId: plan.id } });
        }
        plan.periods
            .filter((p) => plan.option !== OPTION.FULL || p.extraAmount > 0)
            .forEach((p) => {
                const value = plan.option === OPTION.FULL ? p.extraAmount : p.amount;
                const left = plan.option === OPTION.FULL ? p.extraDue : p.due;
                rows.push({
                    key: `period:${p.id}`,
                    group: "PERIOD",
                    name: T.PERIOD_ITEM(p.seq, p.name || plan.name),
                    // Done: the day it was done; not yet: the day booked
                    sub: [plan.name, p.date && (p.finished ? T.DONE_ON(formatDate(p.date)) : T.BOOKED_ON(formatDate(p.date)))].filter(Boolean).join(" · "),
                    value,
                    // Ahead: what is left once the deposit not used yet is counted
                    left: p.ahead ? p.ceiling : left,
                    take: p.collectable ? p.ceiling : 0,
                    // Due now: done, or the next session of a service paid stage by stage
                    ready: !p.ahead,
                    ahead: p.ahead,
                    line: { kind: LINE.PERIOD, planId: plan.id, periodId: p.id },
                });
>>>>>>> main
            });
        });
    });
    view.visits
        .filter((v) => v.remaining > 0)
        .forEach((v) => {
            const services = v.services.map((s) => s.name).join(", ");
            rows.push({
                key: `visit:${v.id}`,
                group: "VISIT",
                name: T.VISIT_ITEM(formatDate(v.date), services),
                value: v.amount,
                left: v.remaining,
                take: v.ceiling,
                ready: true,
                line: { kind: LINE.VISIT_SERVICE, visitId: v.id },
            });
        });
    return rows.map((row) => ({ ...row, status: statusOf(row) }));
};

const ReceiptDialog = ({ patientId, receipt, onClose, onSettled }) => {
    const total = receipt.lines.reduce((s, l) => s + l.amount, 0);
    const waiting = receipt.status === RECEIPT_STATUS.PENDING && receipt.method !== METHOD.CASH;
    return (
        <Modal
            title={T.RECEIPT(receipt.id)}
            description={[receipt.createdAt?.replace("T", " "), receipt.receivedBy && T.MADE_BY(receipt.receivedBy)].filter(Boolean).join(" · ")}
            onClose={onClose}
        >
            <dl className="mt-3 space-y-1.5 text-body-sm">
                {receipt.lines.map((line) => (
                    <div key={line.paymentId ?? line.name} className="flex justify-between gap-4">
                        <dt className="text-muted">{line.name}</dt>
                        <dd className="num m-0 font-semibold text-ink">{money(line.amount)}</dd>
                    </div>
                ))}
            </dl>
            <div className="mt-3 flex items-baseline justify-between rounded-lg bg-primary-softer px-4 py-3">
                <span className="text-muted">{T.RECEIPT_TOTAL}</span>
                <span className="num font-heading text-heading-3 font-bold text-ink">{money(total)}</span>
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
    const takeable = rows.filter((r) => r.take > 0);
    // From a "Cần thu ngay" row (?add=visit:12,period:5): only those lines start ticked, older debts stay unticked
    const urgentKeys = useMemo(() => new Set(new URLSearchParams(location.search).get("add")?.split(",").filter(Boolean) ?? []), [location.search]);
<<<<<<< HEAD
    const isPicked = (row) => picked[row.key] ?? (urgentKeys.size === 0 || urgentKeys.has(row.key));
    const amountOf = (row) => amounts[row.key] ?? String(row.take);
=======
    const isPicked = (row) => picked[row.key] ?? (!row.ahead && (urgentKeys.size === 0 || urgentKeys.has(row.key)));
    // A deposit ticked with sessions paid ahead: the deposit already pays the first of them, so they start lower (by seq)
    const depositLeft = new Map(
        takeable.filter((r) => r.group === "DEPOSIT" && isPicked(r)).map((r) => [r.line.planId, Number(amounts[r.key] ?? r.take) || 0]),
    );
    const aheadTake = new Map(
        takeable
            .filter((r) => r.ahead)
            .map((r) => {
                const left = depositLeft.get(r.line.planId) ?? 0;
                const covered = Math.min(left, r.take);
                depositLeft.set(r.line.planId, left - covered);
                return [r.key, r.take - covered];
            }),
    );
    const amountOf = (row) => amounts[row.key] ?? String(aheadTake.get(row.key) ?? row.take);
>>>>>>> main
    const lines = takeable.filter(isPicked).map((row) => ({ ...row, amount: Number(amountOf(row)) }));
    const total = lines.reduce((s, l) => s + (Number.isFinite(l.amount) ? l.amount : 0), 0);
    // BR-TT-05: partial payments are fine, more than what is still owed is not
<<<<<<< HEAD
=======
    // A deposit and sessions paid ahead together: never more than what is left of the plan (CashierCalculator.ReceiptError)
    const overPlan = (view?.plans ?? []).some(
        (plan) =>
            plan.option === OPTION.DEPOSIT &&
            lines.filter((l) => l.line.planId === plan.id).reduce((s, l) => s + l.amount, 0) > plan.periods.reduce((s, p) => s + p.ceiling, 0),
    );
>>>>>>> main
    const error = !lines.length
        ? T.ERR_NONE
        : lines.some((l) => !Number.isInteger(l.amount) || l.amount <= 0)
          ? T.ERR_AMOUNT
          : lines.some((l) => l.amount > l.take)
            ? T.ERR_OVER
<<<<<<< HEAD
            : null;
=======
            : overPlan
              ? T.ERR_OVER_PLAN
              : null;
>>>>>>> main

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
            {loading ? (
                <PageSkeleton />
            ) : !view ? (
                <LoadError onRetry={() => setVersion((v) => v + 1)} />
            ) : (
                <>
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
            {shown && <ReceiptDialog patientId={Number(patientId)} receipt={shown} onClose={closeShown} onSettled={(status) => setShown((r) => (r ? { ...r, status } : r))} />}
        </div>
    );
};

export default CashierPos;
