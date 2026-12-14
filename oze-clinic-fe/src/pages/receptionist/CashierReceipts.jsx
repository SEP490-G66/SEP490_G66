import { useEffect, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { ChevronLeft, ChevronRight, Eye, Search } from "lucide-react";
import { money } from "@/components/reception/receptionUtils";
import { LabelBadge, LoadError, PageSkeleton } from "@/components/cashier/cashierUi";
import EditReceiptDialog from "@/components/cashier/EditReceiptDialog";
import { ConfirmDialog, ReasonDialog } from "@/components/cashier/ReceiptActionDialogs";
import ReceiptView from "@/components/cashier/ReceiptView";
import { dateTimeText } from "@/components/cashier/cashierFormat";
import ShiftLockAlert from "@/components/cashier/ShiftLockAlert";
import useCashShiftLock from "@/components/cashier/useCashShiftLock";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import IconLinkButton from "@/components/ui/IconLinkButton";
import Pagination from "@/components/ui/Pagination";
import RowMenu from "@/components/ui/RowMenu";
import { useDebounced, usePageTitle } from "@/hooks/usePatientRecordNav";
import { clinicToday } from "@/services/receptionService";
import { getReceiptList } from "@/services/cashierService";
import { METHOD, RECEIPT_STATUS } from "@/utils/cashier";
import { addDays } from "@/utils/calendar";
import { cx } from "@/utils/cx";
import { CASHIER_POS_TEXT as T, CASHIER_TEXT } from "@/utils/messages";
import { ROUTES, getCashierAccountRoute } from "@/utils/routes";

const CRUMBS = [{ label: CASHIER_TEXT.CRUMB }, { label: T.LIST_TITLE }];
const PAGE_SIZES = [10, 20, 30];
const PAGE_SIZE_DEFAULT = 10;
const FILTERS = [
    ["", T.FILTER_ALL],
    [RECEIPT_STATUS.PENDING, CASHIER_TEXT.RECEIPT_STATUS.PENDING[0]],
    [RECEIPT_STATUS.CONFIRMED, CASHIER_TEXT.RECEIPT_STATUS.CONFIRMED[0]],
    [RECEIPT_STATUS.FAILED, CASHIER_TEXT.RECEIPT_STATUS.FAILED[0]],
    [RECEIPT_STATUS.VOIDED, CASHIER_TEXT.RECEIPT_STATUS.VOIDED[0]],
];

// Quản lý phiếu thu: the receipts of one day (with what that day took) or of every day, a page at a time, transfers
// waiting to be confirmed first, with what may be done to each now. Search, scope, day, status, page and page size live
// in the URL, so Back from a patient comes back to them.
const CashierReceipts = () => {
    const lock = useCashShiftLock();
    const [params, setParams] = useSearchParams();
    const today = clinicToday();
    const q = params.get("q") ?? "";
    const allDays = params.get("scope") === "all";
    const rawDate = params.get("date");
    const date = /^\d{4}-\d{2}-\d{2}$/.test(rawDate ?? "") && rawDate <= today ? rawDate : today;
    const filter = FILTERS.some(([value]) => value && value === params.get("status")) ? params.get("status") : "";
    const page = Math.max(1, Number.parseInt(params.get("page") ?? "1", 10) || 1);
    const size = PAGE_SIZES.includes(Number(params.get("size"))) ? Number(params.get("size")) : PAGE_SIZE_DEFAULT;
    const [box, setBox] = useState(q);
    const [result, setResult] = useState(null);
    const [version, setVersion] = useState(0);
    const [dialog, setDialog] = useState(null);
    const { schedule, cancel } = useDebounced(300);

    usePageTitle(T.LIST_DOC_TITLE);

    // Reads the URL as it is now, so a search typed a moment ago never brings back filters changed since
    const update = (changes) => {
        const next = new URLSearchParams(window.location.search);
        Object.entries(changes).forEach(([key, value]) => (value ? next.set(key, value) : next.delete(key)));
        // A new search or filter starts again from page 1
        if (!("page" in changes)) next.delete("page");
        setParams(next, { replace: true });
    };
    const setDay = (value) => update({ date: value && value !== today ? value : "" });

    // Back / Forward change q without typing: keep the box in step with the URL
    const [shownQ, setShownQ] = useState(q);
    if (shownQ !== q) {
        setShownQ(q);
        if (box.trim() !== q) setBox(q);
    }

    // The server filters, puts waiting transfers first and sends one page with the total
    const key = `${allDays ? "all" : date}|${q}|${filter}|${page}|${size}|${version}`;
    useEffect(() => {
        let active = true;
        getReceiptList({ date, search: q, allDays, status: filter, page, pageSize: size }).then((response) => active && setResult({ key, ...response }));
        return () => {
            active = false;
        };
    }, [key]); // eslint-disable-line react-hooks/exhaustive-deps

    // Reloading keeps the rows on screen (dimmed) instead of the skeleton
    const loading = result?.key !== key;
    const data = result?.success ? result.data : null;
    const rows = data?.items ?? [];
    const total = data?.totalCount ?? 0;
    const totalPages = Math.max(1, Math.ceil(total / size));
    const firstNo = (page - 1) * size + 1;
    const lastNo = Math.min(firstNo + rows.length - 1, total);
    // A page past the end (typed in the URL, or the last row left the filter): go back to the last page
    const pastEnd = Boolean(data) && !loading && page > totalPages;
    useEffect(() => {
        if (pastEnd) update({ page: totalPages > 1 ? String(totalPages) : "" });
    }, [pastEnd]); // eslint-disable-line react-hooks/exhaustive-deps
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
        const next = new URLSearchParams();
        if (size !== PAGE_SIZE_DEFAULT) next.set("size", String(size));
        setParams(next, { replace: true });
    };

    // What may be done to a receipt now, behind ⋯: confirm or fail a waiting transfer; void a paid one while its shift is
    // open, or report it once that shift is closed. Paying a treatment session or an X-ray (locked) or already reported:
    // nothing. Actions needing an open shift stay listed but greyed until one is opened
    const shiftItem = (label, kind, receipt, more = {}) => ({
        label: lock.open ? label : T.NEED_SHIFT(label),
        disabled: !lock.open,
        onSelect: () => setDialog({ kind, receipt }),
        ...more,
    });
    const menuOf = (r) => {
        if (r.status === RECEIPT_STATUS.PENDING && r.method !== METHOD.CASH)
            return [shiftItem(T.CONFIRM, "confirm", r), shiftItem(T.REJECT, "reject", r), shiftItem(T.EDIT, "edit", r)];
        if (r.status !== RECEIPT_STATUS.CONFIRMED) return [];
        if (r.shiftOpen) return [shiftItem(T.VOID, "void", r, { danger: true })];
        return r.report ? [] : [{ label: T.REPORT, onSelect: () => setDialog({ kind: "report", receipt: r }) }];
    };

    return (
        <div className="space-y-6">
            <div>
                <Breadcrumb items={CRUMBS} className="mb-2" />
                <h1 className="page-title">{T.LIST_TITLE}</h1>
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
                                {FILTERS.map(([value, label]) => (
                                    <option key={value || "all"} value={value}>
                                        {label}
                                    </option>
                                ))}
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
                            <table className="table table-stack [&_td:first-child]:pl-6 [&_td:last-child]:pr-6 [&_th:first-child]:pl-6 [&_th:last-child]:pr-6">
                                <thead>
                                    <tr className="whitespace-nowrap">
                                        <th scope="col">{T.COLS.CODE}</th>
                                        <th scope="col">{T.COLS.PATIENT}</th>
                                        <th scope="col" className="w-full">
                                            {T.COLS.ITEMS}
                                        </th>
                                        <th scope="col" className="text-right">
                                            {T.COLS.AMOUNT}
                                        </th>
                                        <th scope="col">{T.COLS.CREATED_BY}</th>
                                        <th scope="col">{T.COLS.STATUS}</th>
                                        <th scope="col" className="text-right">
                                            {T.COLS.ACTIONS}
                                        </th>
                                    </tr>
                                </thead>
                                <tbody>
                                    {rows.map((r) => (
                                        <tr key={`${r.patientId}|${r.id}`} className="cursor-pointer" onClick={() => setDialog({ kind: "view", receipt: r })}>
                                            <td data-primary className="whitespace-nowrap">
                                                <span className="num block font-semibold text-ink">{r.id}</span>
                                                <span className="num block text-caption text-muted">{dateTimeText(r.createdAt)}</span>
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
                                            <td data-label={T.COLS.ITEMS} className="min-w-56">
                                                <div>
                                                    {r.items.map((item, i) => (
                                                        <span key={i} className="block">
                                                            {item}
                                                        </span>
                                                    ))}
                                                </div>
                                            </td>
                                            <td data-label={T.COLS.AMOUNT} className="text-right whitespace-nowrap">
                                                <div>
                                                    <span className="num block font-semibold text-ink">{money(r.total)}</span>
                                                    <span className="block text-caption text-muted">{CASHIER_TEXT.METHODS[r.method] ?? r.method}</span>
                                                    {r.ref && <span className="num block text-caption text-muted">{r.ref}</span>}
                                                </div>
                                            </td>
                                            <td data-label={T.COLS.CREATED_BY} className="whitespace-nowrap text-ink">
                                                {r.receivedBy ?? CASHIER_TEXT.DASH}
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
                                                            {[r.voidedBy, r.voidedAt && dateTimeText(r.voidedAt)].filter(Boolean).join(" · ")}
                                                        </span>
                                                    )}
                                                </div>
                                            </td>
                                            <td data-actions className="text-right whitespace-nowrap" onClick={(e) => e.stopPropagation()}>
                                                <div className="flex items-center justify-end gap-2">
                                                    <IconLinkButton icon={Eye} label={T.VIEW} onClick={() => setDialog({ kind: "view", receipt: r })} />
                                                    {menuOf(r).length > 0 ? (
                                                        <RowMenu label={T.MORE_ACTIONS(r.id)} items={menuOf(r)} />
                                                    ) : (
                                                        <span className="hidden size-8 @min-[56rem]:block" aria-hidden="true" />
                                                    )}
                                                </div>
                                            </td>
                                        </tr>
                                    ))}
                                </tbody>
                            </table>
                        </div>
                        <div className="flex flex-wrap items-center justify-between gap-x-6 gap-y-3 border-t border-border px-6 py-3">
                            <p className="num text-body-sm text-muted" aria-live="polite">
                                {T.COUNT(
                                    <span key="range" className="font-semibold text-ink">
                                        {firstNo}–{lastNo}
                                    </span>,
                                    <span key="total" className="font-semibold text-ink">
                                        {total}
                                    </span>,
                                )}
                            </p>
                            <div className="flex flex-wrap items-center gap-x-6 gap-y-3">
                                <div className="flex items-center gap-2">
                                    <label htmlFor="receipt-size" className="text-body-sm text-muted">
                                        {T.PAGE_SIZE_LABEL}
                                    </label>
                                    <select
                                        id="receipt-size"
                                        className="input num w-24"
                                        value={size}
                                        onChange={(e) => update({ size: Number(e.target.value) === PAGE_SIZE_DEFAULT ? "" : e.target.value })}
                                    >
                                        {PAGE_SIZES.map((n) => (
                                            <option key={n} value={n}>
                                                {n}
                                            </option>
                                        ))}
                                    </select>
                                </div>
                                {totalPages > 1 && (
                                    <Pagination
                                        page={page}
                                        totalPages={totalPages}
                                        onChange={(next) => update({ page: next > 1 ? String(next) : "" })}
                                        label={T.PAGINATION}
                                        busy={loading}
                                    />
                                )}
                            </div>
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
            {dialog?.kind === "edit" && (
                <EditReceiptDialog
                    patientId={dialog.receipt.patientId}
                    receiptId={dialog.receipt.id}
                    onClose={() => setDialog(null)}
                    onSaved={(saved) => {
                        setVersion((v) => v + 1);
                        setDialog({ kind: "view", receipt: { ...dialog.receipt, ...saved, items: saved.lines.map((l) => l.name), total: saved.lines.reduce((t, l) => t + l.amount, 0) } });
                    }}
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
