import { useEffect, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { ChevronLeft, ChevronRight, CircleCheck, CircleX, Clock, Flag, ReceiptText, Search, Undo2 } from "lucide-react";
import { toast } from "react-toastify";
import { money } from "@/components/reception/receptionUtils";
import { LabelBadge, LoadError, PageSkeleton } from "@/components/cashier/cashierUi";
import ReceiptView from "@/components/cashier/ReceiptView";
import { dateTimeText } from "@/components/cashier/cashierFormat";
import ShiftLockAlert from "@/components/cashier/ShiftLockAlert";
import useCashShiftLock from "@/components/cashier/useCashShiftLock";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import IconLinkButton from "@/components/ui/IconLinkButton";
import Modal from "@/components/ui/Modal";
import { useDebounced, usePageTitle } from "@/hooks/usePatientRecordNav";
import { clinicToday } from "@/services/receptionService";
import { confirmTransferByHand, getReceiptList, rejectTransfer, reportReceipt, undoReceipt } from "@/services/cashierService";
import { METHOD, RECEIPT_STATUS } from "@/utils/cashier";
import { addDays, dmy } from "@/utils/calendar";
import { cx } from "@/utils/cx";
import { CASHIER_POS_TEXT as T, CASHIER_TEXT } from "@/utils/messages";
import { ROUTES, getCashierAccountRoute } from "@/utils/routes";

// Every item a receipt line paid for; the list shows the first ones and "+N" (the tooltip has them all)
const itemNames = (line) => (line?.items ?? []).map((x) => x.name).filter(Boolean).join(", ");

const CRUMBS = [{ label: CASHIER_TEXT.CRUMB }, { label: T.LIST_TITLE }];
const REPORTED = "REPORTED";
// Tất cả các ngày: receipts loaded at a time (CashierConstants.ReceiptPage.Default)
const PAGE = 50;
const FILTERS = [
    ["", T.FILTER_ALL],
    [RECEIPT_STATUS.PENDING, CASHIER_TEXT.RECEIPT_STATUS.PENDING[0]],
    [RECEIPT_STATUS.CONFIRMED, CASHIER_TEXT.RECEIPT_STATUS.CONFIRMED[0]],
    [RECEIPT_STATUS.FAILED, CASHIER_TEXT.RECEIPT_STATUS.FAILED[0]],
    [RECEIPT_STATUS.VOIDED, CASHIER_TEXT.RECEIPT_STATUS.VOIDED[0]],
    [REPORTED, T.REPORTED_FILTER],
];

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

const ActionNote = ({ icon: Icon, label }) => (
    <span
        className="inline-flex size-9 items-center justify-center text-muted @max-[56rem]:w-auto @max-[56rem]:gap-1.5 @max-[56rem]:text-caption"
        title={label}
    >
        <Icon className="size-4 shrink-0" aria-hidden="true" />
        <span className="sr-only @max-[56rem]:not-sr-only @max-[56rem]:text-left">{label}</span>
    </span>
);

// "2026-12-12T16:08" -> "16:08", or "12/12/2026 16:08" when the list spans every day
const timeText = (value, withDate) => (withDate ? `${dmy(value?.slice(0, 10))} ${value?.slice(11, 16) ?? ""}` : value?.slice(11, 16));

// Quản lý phiếu thu: every receipt of one day (with what that day took), or the newest receipts of every day, with what
// may be done to each now. Search, scope, day and status live in the URL, so Back from a patient comes back to them.
const CashierReceipts = () => {
    const lock = useCashShiftLock();
    const [params, setParams] = useSearchParams();
    const today = clinicToday();
    const q = params.get("q") ?? "";
    const allDays = params.get("scope") === "all";
    const rawDate = params.get("date");
    const date = /^\d{4}-\d{2}-\d{2}$/.test(rawDate ?? "") && rawDate <= today ? rawDate : today;
    const filter = FILTERS.some(([value]) => value && value === params.get("status")) ? params.get("status") : "";
    const [box, setBox] = useState(q);
    const [take, setTake] = useState(PAGE);
    const [result, setResult] = useState(null);
    const [version, setVersion] = useState(0);
    const [dialog, setDialog] = useState(null);
    const { schedule, cancel } = useDebounced(300);

    usePageTitle(T.LIST_DOC_TITLE);

    // Reads the URL as it is now, so a search typed a moment ago never brings back filters changed since
    const update = (changes) => {
        const next = new URLSearchParams(window.location.search);
        Object.entries(changes).forEach(([key, value]) => (value ? next.set(key, value) : next.delete(key)));
        setParams(next, { replace: true });
        setTake(PAGE);
    };
    const setDay = (value) => update({ date: value && value !== today ? value : "" });

    // Back / Forward change q without typing: keep the box in step with the URL
    const [shownQ, setShownQ] = useState(q);
    if (shownQ !== q) {
        setShownQ(q);
        if (box.trim() !== q) setBox(q);
    }

    // One day: every receipt of the day comes at once and the chips filter here. Tất cả các ngày: the server filters and
    // sends PAGE more each time "Xem thêm" is pressed
    const key = `${allDays ? "all" : date}|${q}|${allDays ? filter : ""}|${allDays ? take : ""}|${version}`;
    useEffect(() => {
        let active = true;
        getReceiptList({
            date,
            search: q,
            allDays,
            status: allDays ? filter : "",
            take,
        }).then((response) => active && setResult({ key, ...response }));
        return () => {
            active = false;
        };
    }, [key]); // eslint-disable-line react-hooks/exhaustive-deps

    // Reloading keeps the rows on screen (dimmed) instead of the skeleton
    const loading = result?.key !== key;
    const data = result?.success ? result.data : null;
    const all = data?.items ?? [];
    const matches = (r, value) => !value || (value === REPORTED ? r.report && r.status === RECEIPT_STATUS.CONFIRMED : r.status === value);
    const rows = allDays ? all : all.filter((r) => matches(r, filter));
    const filtered = Boolean(q || filter || allDays || date !== today);
    const accountState = {
        from: ROUTES.RECEPTION_RECEIPTS,
        listSearch: `?${params}`,
    };
    const navigate = useNavigate();
    // After Hoàn tác the receptionist issues the receipt again: the till of that patient opens with what the undone
    // receipt held (items, amounts, method), and from there another patient can be picked
    const done = (kind) => {
        const undone = kind === "void" ? dialog?.receipt : null;
        setDialog(null);
        if (undone) {
            navigate(getCashierAccountRoute(undone.patientId), {
                state: {
                    redo: { id: undone.id, method: undone.method, total: undone.total, patientName: undone.patientName, lines: undone.lines },
                },
            });
            return;
        }
        setVersion((v) => v + 1);
    };
    const clearFilters = () => {
        cancel();
        setBox("");
        setParams(new URLSearchParams(), { replace: true });
        setTake(PAGE);
    };

    const shiftAction = (label) => (lock.open ? label : T.NEED_SHIFT(label));
    const actions = (r) => {
        const view = <IconLinkButton icon={ReceiptText} label={T.VIEW} stackLabel onClick={() => setDialog({ kind: "view", receipt: r })} />;
        if (r.status === RECEIPT_STATUS.PENDING && r.method !== METHOD.CASH) {
            return (
                <>
                    <IconLinkButton
                        icon={CircleCheck}
                        variant="btn-primary"
                        label={shiftAction(T.CONFIRM)}
                        stackLabel
                        disabled={!lock.open}
                        onClick={() => setDialog({ kind: "confirm", receipt: r })}
                    />
                    <IconLinkButton
                        icon={CircleX}
                        label={shiftAction(T.REJECT)}
                        stackLabel
                        disabled={!lock.open}
                        onClick={() => setDialog({ kind: "reject", receipt: r })}
                    />
                    {view}
                </>
            );
        }
        if (r.status !== RECEIPT_STATUS.CONFIRMED) return view;
        const fix = r.shiftOpen ? (
            <IconLinkButton
                icon={Undo2}
                label={shiftAction(T.VOID)}
                stackLabel
                className={cx(lock.open && "text-danger")}
                disabled={!lock.open}
                onClick={() => setDialog({ kind: "void", receipt: r })}
            />
        ) : r.report ? (
            <ActionNote icon={Clock} label={T.WAIT_MANAGER} />
        ) : (
            <IconLinkButton icon={Flag} label={T.REPORT} stackLabel onClick={() => setDialog({ kind: "report", receipt: r })} />
        );
        return (
            <>
                {fix}
                {view}
            </>
        );
    };

    return (
        <div className="space-y-6">
            <div>
                <Breadcrumb items={CRUMBS} className="mb-2" />
                <h1 className="page-title">{T.LIST_TITLE}</h1>
                <p className="page-description">{T.LIST_DESC}</p>
            </div>
            <ShiftLockAlert lock={lock} />
            <section className="overflow-hidden rounded-lg border border-border bg-canvas">
                <div className="space-y-4 p-6">
                    <div className="flex flex-wrap items-end gap-4">
                        <div className="field w-full sm:w-72">
                            <label htmlFor="receipt-search" className="label">
                                {T.SEARCH}
                            </label>
                            <div className="search">
                                <Search aria-hidden="true" />
                                <input
                                    id="receipt-search"
                                    type="search"
                                    className="input"
                                    placeholder={T.SEARCH_PLACEHOLDER}
                                    value={box}
                                    onChange={(e) => {
                                        const value = e.target.value;
                                        setBox(value);
                                        schedule(() => update({ q: value.trim() }));
                                    }}
                                />
                            </div>
                        </div>
                        <div className="field w-full sm:w-auto sm:min-w-48">
                            <label htmlFor="receipt-status" className="label">
                                {T.STATUS}
                            </label>
                            <select id="receipt-status" className="input w-full" value={filter} onChange={(e) => update({ status: e.target.value })}>
                                {FILTERS.map(([value, label]) => {
                                    // Counts are known only when the whole day is loaded
                                    const count = allDays || !data ? null : all.filter((r) => matches(r, value)).length;
                                    return (
                                        <option key={value || "all"} value={value}>
                                            {count === null ? label : `${label} (${count})`}
                                        </option>
                                    );
                                })}
                            </select>
                        </div>
                        <div className="field w-full sm:w-auto sm:min-w-44">
                            <label htmlFor="receipt-scope" className="label">
                                {T.SCOPE}
                            </label>
                            <select
                                id="receipt-scope"
                                className="input w-full"
                                value={allDays ? "all" : "day"}
                                onChange={(e) => update({ scope: e.target.value === "all" ? "all" : "" })}
                            >
                                {Object.entries(T.SCOPES).map(([value, label]) => (
                                    <option key={value} value={value}>
                                        {label}
                                    </option>
                                ))}
                            </select>
                        </div>
                        {!allDays && (
                            <div className="field w-full sm:w-auto">
                                <label htmlFor="receipt-date" className="label">
                                    {T.DATE}
                                </label>
                                <div className="flex flex-wrap items-center gap-2">
                                    <IconLinkButton icon={ChevronLeft} label={T.PREVIOUS_DAY} onClick={() => setDay(addDays(date, -1))} />
                                    <input
                                        id="receipt-date"
                                        type="date"
                                        className="input min-w-40 flex-1 sm:w-auto sm:flex-none"
                                        value={date}
                                        max={today}
                                        onChange={(e) => setDay(e.target.value)}
                                    />
                                    <IconLinkButton icon={ChevronRight} label={T.NEXT_DAY} disabled={date >= today} onClick={() => setDay(addDays(date, 1))} />
                                    <button type="button" className="btn btn-secondary" disabled={date === today} onClick={() => setDay("")}>
                                        {T.TODAY}
                                    </button>
                                </div>
                            </div>
                        )}
                    </div>
                    {data?.day && (
                        <p className="text-body-sm text-muted">
                            {T.DAY_TAKEN}: <span className="num font-semibold text-ink">{money(data.day.confirmedTotal)}</span> (
                            {T.RECEIPT_COUNT(data.day.confirmedCount)})
                            {data.day.voidedCount > 0 && (
                                <>
                                    {" · "}
                                    {T.DAY_VOIDED}: <span className="num font-semibold text-ink">{money(data.day.voidedTotal)}</span> (
                                    {T.RECEIPT_COUNT(data.day.voidedCount)})
                                </>
                            )}
                        </p>
                    )}
                </div>
                {!result ? (
                    <div className="border-t border-border p-6">
                        <PageSkeleton />
                    </div>
                ) : !result.success ? (
                    <div className="border-t border-border p-6">
                        <LoadError onRetry={() => setVersion((v) => v + 1)} />
                    </div>
                ) : rows.length === 0 ? (
                    <div className={cx("empty-state border-t border-border", loading && "opacity-60")} aria-busy={loading ? "true" : undefined}>
                        <p className="empty-state-text" aria-live="polite">
                            {filtered ? T.EMPTY_FILTERED : T.EMPTY}
                        </p>
                        {filtered && (
                            <button type="button" className="btn btn-secondary mt-4" onClick={clearFilters}>
                                {T.CLEAR_FILTERS}
                            </button>
                        )}
                    </div>
                ) : (
                    <>
                        <div
                            className={cx("table-wrap rounded-none border-x-0 border-b-0 transition-opacity", loading && "opacity-60")}
                            aria-busy={loading ? "true" : undefined}
                        >
                            <table className="table table-stack">
                                <thead>
                                    <tr className="whitespace-nowrap">
                                        <th scope="col">{T.COLS.CODE}</th>
                                        <th scope="col">{T.COLS.TIME}</th>
                                        <th scope="col">{T.COLS.PATIENT}</th>
                                        <th scope="col" className="w-full">
                                            {T.COLS.ITEMS}
                                        </th>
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
                                    {rows.map((r) => (
                                        <tr key={`${r.patientId}|${r.id}`} className="cursor-pointer" onClick={() => setDialog({ kind: "view", receipt: r })}>
                                            <td data-primary className="num font-semibold whitespace-nowrap text-ink">
                                                {r.id}
                                            </td>
                                            <td data-label={T.COLS.TIME} className="num whitespace-nowrap">
                                                {timeText(r.createdAt, allDays)}
                                            </td>
                                            <td data-label={T.COLS.PATIENT}>
                                                <div>
                                                    <Link
                                                        to={getCashierAccountRoute(r.patientId)}
                                                        state={accountState}
                                                        className="font-semibold whitespace-nowrap text-ink hover:text-primary"
                                                        onClick={(e) => e.stopPropagation()}
                                                    >
                                                        {r.patientName}
                                                    </Link>
                                                    <span className="num block text-caption text-muted">{r.patientCode}</span>
                                                </div>
                                            </td>
                                            <td data-label={T.COLS.ITEMS} className="min-w-36">
                                                <div>
                                                    {r.items.map((item, i) => (
                                                        <span key={i} className="block" title={itemNames(r.lines?.[i]) || undefined}>
                                                            {item}
                                                        </span>
                                                    ))}
                                                </div>
                                            </td>
                                            <td data-label={T.COLS.METHOD} className="whitespace-nowrap">
                                                <div>
                                                    {CASHIER_TEXT.METHODS[r.method] ?? r.method}
                                                    {r.ref && <span className="num block text-caption text-muted">{r.ref}</span>}
                                                </div>
                                            </td>
                                            <td data-label={T.COLS.AMOUNT} className="num text-right font-semibold whitespace-nowrap text-ink">
                                                {money(r.total)}
                                            </td>
                                            <td data-label={T.COLS.STATUS}>
                                                <div className="flex flex-col items-end gap-0.5 @min-[56rem]:items-start">
                                                    <LabelBadge map={CASHIER_TEXT.RECEIPT_STATUS} value={r.status} />
                                                    {r.reason && (
                                                        <span className="line-clamp-2 max-w-56 text-caption text-muted" title={r.reason}>
                                                            {r.reason}
                                                        </span>
                                                    )}
                                                    {r.voidedBy && (
                                                        <span className="text-caption text-muted">
                                                            {[r.voidedBy, r.voidedAt && timeText(r.voidedAt, true)].filter(Boolean).join(" · ")}
                                                        </span>
                                                    )}
                                                    {r.report && r.status === RECEIPT_STATUS.CONFIRMED && (
                                                        <span className="text-caption text-muted">{T.REPORTED}</span>
                                                    )}
                                                </div>
                                            </td>
                                            <td data-actions className="text-right whitespace-nowrap" onClick={(e) => e.stopPropagation()}>
                                                <div className="flex justify-end gap-2 @max-[56rem]:flex-wrap">{actions(r)}</div>
                                            </td>
                                        </tr>
                                    ))}
                                </tbody>
                            </table>
                        </div>
                        <div className="flex flex-wrap items-center justify-between gap-x-6 gap-y-3 border-t border-border px-6 py-3">
                            <p className="num text-body-sm text-muted" aria-live="polite">
                                {allDays ? T.ALL_DAYS_NOTE(rows.length) : T.SHOWN(rows.length)}
                                {allDays && data?.hasMore && !q && ` ${T.ALL_DAYS_HINT}`}
                            </p>
                            {allDays && data?.hasMore && (
                                <button type="button" className="btn btn-secondary" disabled={loading} onClick={() => setTake((t) => t + PAGE)}>
                                    {loading && <span className="btn-spinner" aria-hidden="true" />}
                                    {T.LOAD_MORE}
                                </button>
                            )}
                        </div>
                    </>
                )}
            </section>
            {dialog?.kind === "view" && (
                <ReceiptView
                    receipt={dialog.receipt}
                    patientId={dialog.receipt.patientId}
                    patientName={dialog.receipt.patientName}
                    describe={(line) => dialog.receipt.items[dialog.receipt.lines.indexOf(line)] ?? ""}
                    onClose={() => setDialog(null)}
                    onSettled={() => setVersion((v) => v + 1)}
                />
            )}
            {dialog?.kind === "confirm" && <ConfirmDialog receipt={dialog.receipt} onClose={() => setDialog(null)} onDone={done} />}
            {dialog && ["reject", "void", "report"].includes(dialog.kind) && (
                <ReasonDialog kind={dialog.kind} receipt={dialog.receipt} onClose={() => setDialog(null)} onDone={done} />
            )}
        </div>
    );
};

export default CashierReceipts;
