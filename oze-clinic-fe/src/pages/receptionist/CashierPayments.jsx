import { useEffect, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { Banknote, ChevronLeft, ChevronRight, Eye, Search } from "lucide-react";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import IconLinkButton from "@/components/ui/IconLinkButton";
import Pagination from "@/components/ui/Pagination";
import { money, dmy, phoneText } from "@/components/reception/receptionUtils";
import { LabelBadge, LoadError } from "@/components/cashier/cashierUi";
import { dateTimeText } from "@/components/cashier/cashierFormat";
import ShiftLockAlert from "@/components/cashier/ShiftLockAlert";
import useCashShiftLock from "@/components/cashier/useCashShiftLock";
import { useDebounced, usePageTitle } from "@/hooks/usePatientRecordNav";
import { LIVE_NOTIFICATION_EVENT } from "@/hooks/useLiveNotifications";
import { getPaymentPatients } from "@/services/cashierService";
import { clinicToday } from "@/services/receptionService";
import { PATIENT_STATUS_ORDER } from "@/utils/cashier";
import { addDays } from "@/utils/calendar";
import { CASHIER_TEXT as TEXT } from "@/utils/messages";
import { ROUTES, getCashierAccountRoute } from "@/utils/routes";

const CRUMBS = [{ label: TEXT.CRUMB }, { label: TEXT.LIST_TITLE }];
const C = TEXT.COLUMNS;

const PAGE_SIZES = [10, 20, 30];
const PAGE_SIZE_DEFAULT = 10;

const sizeFromUrl = (raw) => (PAGE_SIZES.includes(Number(raw)) ? Number(raw) : PAGE_SIZE_DEFAULT);

// "Cấy ghép Implant răng 36 +1": plans by name first, then walk-ins by the services done in them
const servicesText = (patient) => {
    const [first, ...rest] = patient.open;
    if (!first) return TEXT.DASH;
    const label = first.label || TEXT.VISIT_ON(dmy(first.date).slice(0, 5));
    return rest.length ? `${label} ${TEXT.MORE(rest.length)}` : label;
};

// Thanh toán: the patients who came on one day (today by default) and their payment state; a typed search stays in
// that day. Earlier money is looked up in Hóa đơn, what was not paid goes to Công nợ
const CashierPayments = () => {
    const navigate = useNavigate();
    // Only warns here: Thu tiền itself refuses to save while no shift is open
    const lock = useCashShiftLock();
    const [params, setParams] = useSearchParams();
    const accountState = { from: ROUTES.RECEPTION_PAYMENTS, listSearch: `?${params}` };
    const q = params.get("q") ?? "";
    const today = clinicToday();
    const rawDate = params.get("date");
    const dateOk = /^\d{4}-\d{2}-\d{2}$/.test(rawDate ?? "") && rawDate < today;
    const date = dateOk ? rawDate : today;
    const status = PATIENT_STATUS_ORDER.includes(params.get("status")) ? params.get("status") : "";
    const page = Math.max(1, Number.parseInt(params.get("page") ?? "1", 10) || 1);
    const rawSize = params.get("size");
    const size = sizeFromUrl(rawSize);
    const [box, setBox] = useState(q);
    const [result, setResult] = useState(null);
    const [version, setVersion] = useState(0);
    // A notification (a patient sent to the desk, a payment...) reloads the list in place, without the skeleton
    const [refresh, setRefresh] = useState(0);
    const { schedule, cancel } = useDebounced(300);

    usePageTitle(TEXT.LIST_DOC_TITLE);

    // Reads the URL as it is now, so a search typed a moment ago never brings back filters changed since
    const update = (changes) => {
        const next = new URLSearchParams(window.location.search);
        Object.entries(changes).forEach(([key, value]) => (value ? next.set(key, value) : next.delete(key)));
        // A new search or filter starts again from page 1
        if (!("page" in changes)) next.delete("page");
        setParams(next, { replace: true });
    };

    useEffect(() => {
        // Today is the default: no date in the URL; an old ?day= is dropped
        const dayInvalid = params.has("day") || (rawDate !== null && !dateOk);
        const sizeInvalid = rawSize !== null && String(sizeFromUrl(rawSize)) !== rawSize;
        const sizeDefault = rawSize !== null && !sizeInvalid && Number(rawSize) === PAGE_SIZE_DEFAULT;
        if (!dayInvalid && !sizeInvalid && !sizeDefault) return;
        const next = new URLSearchParams(window.location.search);
        if (dayInvalid) {
            next.delete("day");
            if (!dateOk) next.delete("date");
        }
        if (sizeInvalid || sizeDefault) next.delete("size");
        setParams(next, { replace: true });
    }, [params, rawDate, dateOk, rawSize, setParams]);

    // Back / Forward change q without typing: keep the box in step with the URL
    const [shownQ, setShownQ] = useState(q);
    if (shownQ !== q) {
        setShownQ(q);
        if (box.trim() !== q) setBox(q);
    }

    const clearFilters = () => {
        cancel();
        setBox("");
        const next = new URLSearchParams();
        if (size !== PAGE_SIZE_DEFAULT) next.set("size", String(size));
        setParams(next, { replace: true });
    };

    useEffect(() => {
        let active = true;
        getPaymentPatients({ q, date, status, page, pageSize: size }).then(
            (response) => active && setResult({ key: `${q}|${date}|${status}|${page}|${size}|${version}`, ...response }),
        );
        return () => {
            active = false;
        };
    }, [q, date, status, page, size, version, refresh]);

    useEffect(() => {
        const reload = () => setRefresh((n) => n + 1);
        window.addEventListener(LIVE_NOTIFICATION_EVENT, reload);
        return () => window.removeEventListener(LIVE_NOTIFICATION_EVENT, reload);
    }, []);

    const loading = result?.key !== `${q}|${date}|${status}|${page}|${size}|${version}`;
    const rows = result?.data?.items ?? [];
    const total = result?.data?.totalCount ?? 0;
    const totalPages = result?.data?.totalPages ?? 1;
    const firstNo = (page - 1) * size + 1;
    const lastNo = Math.min(firstNo + rows.length - 1, total);
    const filtered = Boolean(q || status || date !== today);
    const setDay = (value) => update({ date: value && value < today ? value : "" });
    const failed = !loading && result && !result.success;
    const empty = !loading && !failed && !rows.length;

    return (
        <div className="space-y-6">
            <div>
                <Breadcrumb items={CRUMBS} className="mb-2" />
                <h1 className="page-title">{TEXT.LIST_TITLE}</h1>
            </div>
            <ShiftLockAlert lock={lock} quiet />
            <section className="overflow-hidden rounded-lg border border-border bg-canvas">
                <div className="p-6">
                    <div className="flex flex-wrap items-end gap-4">
                        <div className="field w-full sm:w-80">
                            <label htmlFor="cashier-search" className="label">
                                {TEXT.SEARCH_LABEL}
                            </label>
                            <div className="search">
                                <Search aria-hidden="true" />
                                <input
                                    id="cashier-search"
                                    type="search"
                                    className="input"
                                    placeholder={TEXT.SEARCH_PLACEHOLDER}
                                    value={box}
                                    onChange={(e) => {
                                        const value = e.target.value;
                                        setBox(value);
                                        schedule(() => update({ q: value.trim() }));
                                    }}
                                />
                            </div>
                        </div>
                        <div className="field w-full sm:w-auto">
                            <label htmlFor="cashier-date" className="label">
                                {TEXT.DAY_LABEL}
                            </label>
                            <div className="flex flex-wrap items-center gap-2">
                                <IconLinkButton icon={ChevronLeft} label={TEXT.PREVIOUS_DAY} onClick={() => setDay(addDays(date, -1))} />
                                <input
                                    id="cashier-date"
                                    type="date"
                                    className="input min-w-40 flex-1 sm:w-auto sm:flex-none"
                                    value={date}
                                    max={today}
                                    onChange={(e) => setDay(e.target.value)}
                                />
                                <IconLinkButton icon={ChevronRight} label={TEXT.NEXT_DAY} disabled={date >= today} onClick={() => setDay(addDays(date, 1))} />
                                <button type="button" className="btn btn-secondary" disabled={date === today} onClick={() => setDay("")}>
                                    {TEXT.TODAY}
                                </button>
                            </div>
                        </div>
                        <div className="field w-full sm:w-auto sm:min-w-48">
                            <label htmlFor="cashier-status" className="label">
                                {TEXT.STATUS_LABEL}
                            </label>
                            <select id="cashier-status" className="input w-full" value={status} onChange={(e) => update({ status: e.target.value })}>
                                <option value="">{TEXT.STATUS_ALL}</option>
                                {PATIENT_STATUS_ORDER.map((value) => (
                                    <option key={value} value={value}>
                                        {TEXT.PATIENT_STATUS[value][0]}
                                    </option>
                                ))}
                            </select>
                        </div>
                    </div>
                </div>
                {failed ? (
                    <div className="border-t border-border p-6">
                        <LoadError onRetry={() => setVersion((v) => v + 1)} />
                    </div>
                ) : empty ? (
                    <div className="empty-state border-t border-border">
                        <p className="empty-state-text">{TEXT.EMPTY}</p>
                        {filtered && (
                            <button type="button" className="btn btn-secondary mt-4" onClick={clearFilters}>
                                {TEXT.CLEAR_FILTERS}
                            </button>
                        )}
                    </div>
                ) : (
                    <>
                        <div className="table-wrap rounded-none border-x-0 border-b-0" aria-busy={loading ? "true" : undefined}>
                            <table className="table table-stack [&_td:first-child]:pl-6 [&_td:last-child]:pr-6 [&_th:first-child]:pl-6 [&_th:last-child]:pr-6">
                                <thead>
                                    <tr className="whitespace-nowrap">
                                        <th scope="col">{C.PATIENT}</th>
                                        <th scope="col">{C.LAST_VISIT}</th>
                                        <th scope="col" className="w-full">
                                            {C.SERVICES}
                                        </th>
                                        <th scope="col" className="text-right">
                                            {C.OWED}
                                        </th>
                                        <th scope="col">{C.STATUS}</th>
                                        <th scope="col" className="text-right">
                                            {C.ACTIONS}
                                        </th>
                                    </tr>
                                </thead>
                                <tbody>
                                    {loading
                                        ? [1, 2, 3, 4].map((n) => (
                                              <tr key={n}>
                                                  <td colSpan={6}>
                                                      <span className="skeleton block h-5 w-full" />
                                                  </td>
                                              </tr>
                                          ))
                                        : rows.map((p) => (
                                              <tr
                                                  key={p.id}
                                                  className="cursor-pointer"
                                                  onClick={() => navigate(getCashierAccountRoute(p.id, p.urgentAdd), { state: accountState })}
                                              >
                                                  <td data-primary>
                                                      <Link
                                                          to={getCashierAccountRoute(p.id, p.urgentAdd)}
                                                          state={accountState}
                                                          className="whitespace-nowrap font-semibold text-ink hover:text-primary"
                                                          onClick={(e) => e.stopPropagation()}
                                                      >
                                                          {p.name}
                                                      </Link>
                                                      <span className="num block whitespace-nowrap text-caption text-muted">
                                                          {p.code} · {phoneText(p.phone)}
                                                      </span>
                                                  </td>
                                                  <td data-label={C.LAST_VISIT} className="num whitespace-nowrap">
                                                      {p.lastVisitAt ? dateTimeText(p.lastVisitAt) : p.lastVisit ? dmy(p.lastVisit) : TEXT.DASH}
                                                  </td>
                                                  <td data-label={C.SERVICES} className="min-w-48">
                                                      <span className="line-clamp-2" title={p.open.map((o) => o.label).filter(Boolean).join(" · ")}>
                                                          {servicesText(p)}
                                                      </span>
                                                  </td>
                                                  <td data-label={C.OWED} className="num whitespace-nowrap text-right">
                                                      {p.owed > 0 ? (
                                                          <div>
                                                              <span className="font-semibold text-ink">{money(p.owed)}</span>
                                                              {/* Only when part of it waits: all of it waiting is the status already */}
                                                              {p.pending > 0 && p.pending < p.owed && (
                                                                  <span className="block text-caption text-warning">{TEXT.OWED_PENDING(money(p.pending))}</span>
                                                              )}
                                                          </div>
                                                      ) : (
                                                          <span className="text-muted">{TEXT.DASH}</span>
                                                      )}
                                                  </td>
                                                  <td data-label={C.STATUS} className="whitespace-nowrap">
                                                      <LabelBadge map={TEXT.PATIENT_STATUS} value={p.status} />
                                                  </td>
                                                  <td data-actions className="text-right whitespace-nowrap">
                                                      {p.owedHeld > 0 ? (
                                                          <Link
                                                              to={getCashierAccountRoute(p.id, p.urgentAdd)}
                                                              state={accountState}
                                                              className="btn btn-primary h-9 gap-1.5 px-3 text-sm max-md:h-11"
                                                              onClick={(e) => e.stopPropagation()}
                                                          >
                                                              <Banknote className="size-4" aria-hidden="true" />
                                                              {TEXT.ROW_ACTION.COLLECT}
                                                          </Link>
                                                      ) : (
                                                          <span onClick={(e) => e.stopPropagation()}>
                                                              <IconLinkButton
                                                                  icon={Eye}
                                                                  label={TEXT.ROW_ACTION.VIEW_FOR(p.name)}
                                                                  to={getCashierAccountRoute(p.id, p.urgentAdd)}
                                                                  state={accountState}
                                                                  stackLabel={TEXT.ROW_ACTION.VIEW}
                                                              />
                                                          </span>
                                                      )}
                                                  </td>
                                              </tr>
                                          ))}
                                </tbody>
                            </table>
                        </div>
                        <div className="flex flex-wrap items-center justify-between gap-x-6 gap-y-3 border-t border-border px-6 py-3">
                            <p className="num text-body-sm text-muted" aria-live="polite">
                                {!loading &&
                                    TEXT.COUNT(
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
                                    <label htmlFor="cashier-size" className="text-body-sm text-muted">
                                        {TEXT.PAGE_SIZE_LABEL}
                                    </label>
                                    <select
                                        id="cashier-size"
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
                                        label={TEXT.PAGINATION}
                                        busy={loading}
                                    />
                                )}
                            </div>
                        </div>
                    </>
                )}
            </section>
        </div>
    );
};

export default CashierPayments;
