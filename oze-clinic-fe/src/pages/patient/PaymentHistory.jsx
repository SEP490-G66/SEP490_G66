import { useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { CircleCheck, ClipboardList, History, Info, Wallet } from "lucide-react";
import AppointmentTabs from "@/components/appointment/AppointmentTabs";
import InstallmentTable from "@/components/patientDebt/InstallmentTable";
import InvoiceTable from "@/components/paymentHistory/InvoiceTable";
import DataTable from "@/components/ui/DataTable";
import FilterBar, { FILTER_SEARCH_CLASS, FILTER_SELECT_CLASS } from "@/components/ui/FilterBar";
import FilterSelect from "@/components/ui/FilterSelect";
import ListFooter from "@/components/ui/ListFooter";
import PageHeader from "@/components/ui/PageHeader";
import PageLoadState from "@/components/ui/PageLoadState";
import SearchInput from "@/components/ui/SearchInput";
import SortSelect from "@/components/ui/SortSelect";
import useAsync from "@/hooks/useAsync";
import usePagedList from "@/hooks/usePagedList";
import { getMyDebtAccounts, getMyPaymentReceipts } from "@/services/patientBillingService";
import { getMyRefundRequests } from "@/services/refundRequestService";
import { cx } from "@/utils/cx";
import { formatCurrency } from "@/utils/format";
import { norm } from "@/utils/medicalRecord";
import { BOOKING_ERROR_CODE, PATIENT_DEBT_STATUS, PAYMENT_HISTORY_STATUS } from "@/utils/messages";
import { REFUND_NAV_FLAG, isOpenRefund } from "@/utils/refundRequest";
import { ROUTES, getPaymentHistoryRoute } from "@/utils/routes";

const TITLE_ID = "payment-history-title";
const TAB = { INVOICES: "invoices", INSTALLMENTS: "installments", TRANSACTIONS: "transactions" };
const TAB_PARAM = "tab";
const DUE = "due";
const INVOICE_STATUS_OPTIONS = [
    { value: DUE, label: "Chưa tất toán" },
    ...["unpaid", "partial", "paid"].map((value) => ({ value, label: PAYMENT_HISTORY_STATUS[value].label })),
];
const DEBT_STATUS_OPTIONS = Object.entries(PATIENT_DEBT_STATUS).map(([value, meta]) => ({ value, label: meta.label }));
const SORT_OPTIONS = [
    { value: "new", label: "Ngày lập mới nhất" },
    { value: "old", label: "Ngày lập cũ nhất" },
];

// "16/10/2026" -> "2026-10-16" (the mappers keep display dates; the tables and filters need ISO).
const toIso = (date) => (/^\d{2}\/\d{2}\/\d{4}$/.test(date ?? "") ? date.split("/").reverse().join("-") : "");

const statusOf = (resource) => {
    if (resource.loading) return "loading";
    if (!resource.error && resource.value?.code === BOOKING_ERROR_CODE.PROFILE_NOT_FOUND) return "unlinked";
    return resource.error || !resource.value?.success ? "failed" : "ready";
};

const sum = (list, read) => list.reduce((total, item) => total + read(item), 0);

const toInvoiceRow = (receipt, refunds) => {
    const requests = refunds.filter((request) => request.invoiceId === receipt.id);
    return {
        id: receipt.id,
        code: receipt.no,
        createdAt: toIso(receipt.date),
        services: [...new Set(receipt.lines.map((line) => line.name))],
        plan: receipt.isPlan ? receipt.title : "",
        amount: receipt.net,
        paid: receipt.paid,
        remaining: receipt.left,
        statusKey: receipt.status,
        status: PAYMENT_HISTORY_STATUS[receipt.status],
        canRefund: receipt.paid > 0 && !requests.some(isOpenRefund),
        search: receipt.search,
    };
};

const toInstallmentRow = (item) => ({
    id: item.id,
    name: item.name,
    doctorName: item.doctorName,
    installmentCount: item.stages.length,
    total: item.total,
    paid: item.paid,
    remaining: Math.max(item.total - item.paid, 0),
    statusKey: item.status,
    status: PATIENT_DEBT_STATUS[item.status],
    createdAt: toIso(item.start),
    search: item.search,
});

const toTransactionRows = (receipts) =>
    receipts.flatMap((receipt) =>
        receipt.pays.map((payment) => ({
            id: payment.key,
            invoiceId: receipt.id,
            code: payment.receiptCode,
            createdAt: toIso(payment.date),
            date: payment.date,
            invoice: receipt.no,
            method: payment.method,
            amount: payment.amount,
            refunded: payment.refunded,
            search: norm([payment.receiptCode, receipt.no, payment.method, payment.date].filter(Boolean).join(" ")),
        })),
    );

const DateRange = ({ id, from, to, setFrom, setTo }) => (
    <>
        <div className="field w-full sm:w-auto">
            <label htmlFor={`${id}-from`} className="label">
                Từ ngày
            </label>
            <input id={`${id}-from`} type="date" className="input" value={from} max={to || undefined} onChange={(event) => setFrom(event.target.value)} />
        </div>
        <div className="field w-full sm:w-auto">
            <label htmlFor={`${id}-to`} className="label">
                Đến ngày
            </label>
            <input id={`${id}-to`} type="date" className="input" value={to} min={from || undefined} onChange={(event) => setTo(event.target.value)} />
        </div>
    </>
);

const inRange = (date, from, to) => (!from || date >= from) && (!to || date <= to);

const InvoicesTab = ({ receipts, refunds, status, setStatus }) => {
    const [search, setSearch] = useState("");
    const [from, setFrom] = useState("");
    const [to, setTo] = useState("");
    const keyword = norm(search.trim());
    const all = receipts.map((receipt) => toInvoiceRow(receipt, refunds));
    const rows = all
        .filter(
            (row) =>
                (!keyword || row.search.includes(keyword)) &&
                (!status || (status === DUE ? row.remaining > 0 : row.statusKey === status)) &&
                inRange(row.createdAt, from, to),
        )
        .sort((a, b) => b.createdAt.localeCompare(a.createdAt) || b.id - a.id);
    const list = usePagedList(rows, { resetKey: `${keyword}|${status}|${from}|${to}` });

    const clear = () => {
        setSearch("");
        setStatus("");
        setFrom("");
        setTo("");
    };

    return (
        <div className="flex flex-col gap-4">
            <FilterBar canClear={Boolean(keyword || status || from || to)} onClear={clear}>
                <SearchInput id="invoice-search" label="Tìm theo mã hoá đơn, nội dung" placeholder="Mã hoá đơn, nội dung…" value={search} onChange={setSearch} className={FILTER_SEARCH_CLASS} />
                <FilterSelect id="invoice-status" label="Trạng thái" allLabel="Tất cả trạng thái" options={INVOICE_STATUS_OPTIONS} value={status} onChange={setStatus} className={FILTER_SELECT_CLASS} />
                <DateRange id="invoice" from={from} to={to} setFrom={setFrom} setTo={setTo} />
            </FilterBar>
            <InvoiceTable
                invoices={list.rows}
                labelledBy={TITLE_ID}
                empty={all.length ? "Không tìm thấy dữ liệu phù hợp." : "Bạn chưa có hoá đơn nào."}
                footer={list.total > 0 && <ListFooter list={list} label="Phân trang hoá đơn" />}
                invoiceHref={(invoice) => getPaymentHistoryRoute(invoice.id)}
                refundLink={(invoice) => ({ to: ROUTES.REFUND_REQUESTS, state: { [REFUND_NAV_FLAG]: true, createFor: invoice.id } })}
            />
        </div>
    );
};

const TransactionsTab = ({ receipts }) => {
    const [search, setSearch] = useState("");
    const [from, setFrom] = useState("");
    const [to, setTo] = useState("");
    const keyword = norm(search.trim());
    const all = toTransactionRows(receipts);
    const rows = all
        .filter((row) => (!keyword || row.search.includes(keyword)) && inRange(row.createdAt, from, to))
        .sort((a, b) => b.createdAt.localeCompare(a.createdAt) || Number(b.id) - Number(a.id));
    const list = usePagedList(rows, { resetKey: `${keyword}|${from}|${to}` });

    const clear = () => {
        setSearch("");
        setFrom("");
        setTo("");
    };

    const columns = [
        { key: "code", label: "Mã giao dịch", primary: true, render: (row) => <span className="font-semibold text-ink">{row.code ?? "—"}</span> },
        { key: "date", label: "Ngày giao dịch" },
        { key: "invoice", label: "Hoá đơn" },
        { key: "method", label: "Phương thức" },
        { key: "amount", label: "Số tiền", align: "right", render: (row) => <span className="num font-semibold text-ink">{formatCurrency(row.amount)}</span> },
        {
            key: "status",
            label: "Trạng thái",
            render: (row) => <span className={cx("badge", row.refunded ? "badge-neutral" : "badge-success")}>{row.refunded ? "Đã hoàn" : "Thành công"}</span>,
        },
        {
            key: "actions",
            label: "Thao tác",
            align: "right",
            actions: true,
            render: (row) => (
                <Link to={getPaymentHistoryRoute(row.invoiceId)} className="btn btn-secondary h-9 px-3">
                    Chi tiết
                </Link>
            ),
        },
    ];

    return (
        <div className="flex flex-col gap-4">
            <FilterBar canClear={Boolean(keyword || from || to)} onClear={clear}>
                <SearchInput id="transaction-search" label="Tìm theo mã giao dịch, hoá đơn" placeholder="Mã giao dịch, hoá đơn…" value={search} onChange={setSearch} className={FILTER_SEARCH_CLASS} />
                <DateRange id="transaction" from={from} to={to} setFrom={setFrom} setTo={setTo} />
            </FilterBar>
            <DataTable
                columns={columns}
                rows={list.rows}
                labelledBy={TITLE_ID}
                empty={all.length ? "Không tìm thấy dữ liệu phù hợp." : "Bạn chưa có giao dịch nào."}
                footer={list.total > 0 && <ListFooter list={list} label="Phân trang giao dịch" />}
            />
        </div>
    );
};

const InstallmentsTab = ({ items }) => {
    const [search, setSearch] = useState("");
    const [status, setStatus] = useState("");
    const [sort, setSort] = useState("new");
    const keyword = norm(search.trim());
    const all = items.filter((item) => item.type !== "once").map(toInstallmentRow);
    const rows = all
        .filter((row) => (!keyword || row.search.includes(keyword)) && (!status || row.statusKey === status))
        .sort((a, b) => (sort === "new" ? b.createdAt.localeCompare(a.createdAt) : a.createdAt.localeCompare(b.createdAt)));
    const list = usePagedList(rows, { resetKey: `${keyword}|${status}|${sort}` });

    const clear = () => {
        setSearch("");
        setStatus("");
        setSort("new");
    };

    return (
        <div className="flex flex-col gap-4">
            <FilterBar canClear={Boolean(keyword || status || sort !== "new")} onClear={clear}>
                <SearchInput id="installment-search" label="Tìm theo tên dịch vụ, bác sĩ" placeholder="Tìm theo tên dịch vụ, bác sĩ" value={search} onChange={setSearch} className={FILTER_SEARCH_CLASS} />
                <FilterSelect id="installment-status" label="Trạng thái" allLabel="Tất cả trạng thái" options={DEBT_STATUS_OPTIONS} value={status} onChange={setStatus} className={FILTER_SELECT_CLASS} />
                <SortSelect id="installment-sort" options={SORT_OPTIONS} value={sort} onChange={setSort} />
            </FilterBar>
            <InstallmentTable
                plans={list.rows}
                offset={list.offset}
                labelledBy={TITLE_ID}
                empty={all.length ? "Không có khoản trả theo đợt phù hợp." : "Bạn chưa có khoản trả theo đợt nào."}
                footer={list.total > 0 && <ListFooter list={list} label="Phân trang trả theo đợt" />}
            />
        </div>
    );
};

const Stat = ({ icon: Icon, tone, label, value, valueTone, sub }) => (
    <div className="card-app flex items-center gap-4">
        <span className={cx("grid size-11 shrink-0 place-items-center rounded-xl", tone)} aria-hidden="true">
            <Icon className="size-5" />
        </span>
        <div className="flex min-w-0 flex-col">
            <span className="text-sm text-muted">{label}</span>
            <span className={cx("num text-2xl font-bold", valueTone ?? "text-ink")}>{value}</span>
            {sub && <span className="text-caption text-muted">{sub}</span>}
        </div>
    </div>
);

// "Lịch sử thanh toán": the totals, then invoices, plans paid in several đợt and the payments recorded at the desk.
// The patient only reads here; paying is done at reception.
const PaymentHistory = () => {
    const [searchParams, setSearchParams] = useSearchParams();
    const param = searchParams.get(TAB_PARAM);
    const tab = Object.values(TAB).includes(param) ? param : TAB.INVOICES;
    const [version, setVersion] = useState(0);
    const [invoiceStatus, setInvoiceStatus] = useState("");
    const receiptsState = useAsync(() => getMyPaymentReceipts(), [version]);
    const accountsState = useAsync(() => getMyDebtAccounts(), [version]);
    const refundsState = useAsync(() => getMyRefundRequests().catch(() => null), [version]);
    const current = tab === TAB.INSTALLMENTS ? accountsState : receiptsState;
    const status = statusOf(current);
    const receipts = statusOf(receiptsState) === "ready" ? receiptsState.value.data.items : [];
    const accounts = statusOf(accountsState) === "ready" ? accountsState.value.data.items : [];
    const refunds = refundsState.value?.success ? refundsState.value.data.items : [];

    const due = receipts.filter((receipt) => receipt.left > 0).length;
    const openRefunds = refunds.filter(isOpenRefund).length;
    const payments = receipts.reduce((count, receipt) => count + receipt.pays.length, 0);

    const tabs = [
        { key: TAB.INVOICES, label: "Hoá đơn", count: receipts.length },
        { key: TAB.INSTALLMENTS, label: "Thanh toán theo đợt", count: accounts.filter((item) => item.type !== "once").length },
        { key: TAB.TRANSACTIONS, label: "Giao dịch", count: payments },
    ];

    const selectTab = (key) => setSearchParams(key === TAB.INVOICES ? {} : { [TAB_PARAM]: key }, { replace: true });

    const showInvoices = (value) => {
        setInvoiceStatus(value);
        selectTab(TAB.INVOICES);
    };

    return (
        <>
            <PageHeader
                id={TITLE_ID}
                title="Lịch sử thanh toán"
                description="Theo dõi hoá đơn, các đợt thanh toán và giao dịch tại Nha khoa OZE."
                actions={
                    <Link to={ROUTES.REFUND_REQUESTS} className="btn btn-secondary">
                        <History className="size-4" aria-hidden="true" />
                        Theo dõi hoàn tiền
                    </Link>
                }
            />

            {statusOf(receiptsState) === "ready" && (
                <>
                    <div className="mb-5 grid gap-4 md:grid-cols-3">
                        <Stat icon={ClipboardList} tone="bg-primary-soft text-primary" label="Tổng giá trị hoá đơn" value={formatCurrency(sum(receipts, (receipt) => receipt.net))} />
                        <Stat icon={CircleCheck} tone="bg-success-soft text-success" label="Đã thanh toán" value={formatCurrency(sum(receipts, (receipt) => receipt.paid))} valueTone="text-success" />
                        <Stat
                            icon={Wallet}
                            tone="bg-warning-soft text-warning"
                            label="Số dư chưa thanh toán"
                            value={formatCurrency(sum(receipts, (receipt) => receipt.left))}
                            valueTone="text-warning"
                            sub={`${due} hoá đơn chưa tất toán`}
                        />
                    </div>
                    <div className="card-app mb-5 flex flex-wrap items-center justify-between gap-3 py-4">
                        <div>
                            <p className="font-semibold text-ink">Hoá đơn và giao dịch</p>
                            <p className="text-caption text-muted">Chọn bộ lọc nhanh để tra cứu.</p>
                        </div>
                        <div className="flex flex-wrap gap-2">
                            <button type="button" className={cx("btn btn-secondary", tab === TAB.INVOICES && !invoiceStatus && "border-primary text-primary")} onClick={() => showInvoices("")}>
                                Tất cả hoá đơn
                            </button>
                            <button type="button" className={cx("btn btn-secondary", tab === TAB.INVOICES && invoiceStatus === DUE && "border-primary text-primary")} onClick={() => showInvoices(DUE)}>
                                Chưa tất toán ({due})
                            </button>
                            <Link to={ROUTES.REFUND_REQUESTS} className="btn btn-secondary">
                                Yêu cầu đang xử lý ({openRefunds})
                            </Link>
                        </div>
                    </div>
                </>
            )}

            <section className="flex flex-col gap-4" aria-labelledby={TITLE_ID}>
                <AppointmentTabs tabs={tabs} selected={tab} onSelect={selectTab} labelledBy={TITLE_ID} idPrefix="payment-history" />
                <div id="payment-history-panel" role="tabpanel" aria-labelledby={`payment-history-tab-${tab}`}>
                    <PageLoadState status={status} onRetry={() => setVersion((value) => value + 1)} />
                    {status === "ready" && tab === TAB.INVOICES && (
                        <InvoicesTab receipts={receipts} refunds={refunds} status={invoiceStatus} setStatus={setInvoiceStatus} />
                    )}
                    {status === "ready" && tab === TAB.INSTALLMENTS && <InstallmentsTab items={accounts} />}
                    {status === "ready" && tab === TAB.TRANSACTIONS && <TransactionsTab receipts={receipts} />}
                </div>
            </section>

            <div className="mt-5 flex items-start gap-2 rounded-lg bg-surface-tint p-4 text-sm text-muted">
                <Info className="mt-0.5 size-4 shrink-0 text-primary" aria-hidden="true" />
                <span>Thanh toán bằng tiền mặt hoặc chuyển khoản tại quầy lễ tân. Chi phí dự kiến của buổi chưa thực hiện không được tính vào số dư chưa thanh toán.</span>
            </div>
        </>
    );
};

export default PaymentHistory;
