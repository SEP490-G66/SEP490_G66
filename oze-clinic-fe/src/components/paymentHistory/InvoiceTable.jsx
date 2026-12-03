import { Link } from "react-router-dom";
import DataTable from "@/components/ui/DataTable";
import { cx } from "@/utils/cx";
import { formatCurrency, formatDate } from "@/utils/format";

const Money = ({ value, tone }) => <span className={cx("num", tone ?? "text-ink")}>{formatCurrency(value)}</span>;

// "Lịch sử thanh toán · Hoá đơn": what was billed, paid and is still owed. Refund requests are followed on their own page.
// invoices: [{ id, code, createdAt, services, plan, amount, paid, remaining, status: { label, badge }, canRefund }]
// invoiceHref(invoice) opens the invoice; refundLink(invoice) = { to, state } to ask for one.
const InvoiceTable = ({ invoices = [], labelledBy, empty = "Chưa có hoá đơn nào.", footer, invoiceHref, refundLink }) => {
    const columns = [
        {
            key: "code",
            label: "Hoá đơn",
            primary: true,
            className: "whitespace-nowrap",
            render: (invoice) => (
                <>
                    <span className="font-semibold text-ink">{invoice.code}</span>
                    <span className="block text-caption text-muted">{formatDate(invoice.createdAt)}</span>
                </>
            ),
        },
        {
            key: "content",
            label: "Nội dung",
            block: true,
            className: "min-w-44",
            render: (invoice) => (
                <>
                    <span className="font-semibold text-ink">{invoice.services[0] ?? invoice.plan}</span>
                    {invoice.services.length > 1 && <span className="block text-caption text-muted">+{invoice.services.length - 1} dịch vụ khác</span>}
                    {invoice.plan && <span className="block text-caption text-muted">{invoice.plan}</span>}
                </>
            ),
        },
        { key: "amount", label: "Phải thanh toán", align: "right", className: "whitespace-nowrap", render: (invoice) => <Money value={invoice.amount} /> },
        { key: "paid", label: "Đã trả", align: "right", className: "whitespace-nowrap", render: (invoice) => <Money value={invoice.paid} /> },
        {
            key: "remaining",
            label: "Còn phải trả",
            align: "right",
            className: "whitespace-nowrap",
            render: (invoice) => (invoice.remaining > 0 ? <span className="num font-semibold text-warning">{formatCurrency(invoice.remaining)}</span> : <span className="text-muted">—</span>),
        },
        { key: "status", label: "Trạng thái", className: "whitespace-nowrap", render: (invoice) => invoice.status && <span className={cx("badge", invoice.status.badge)}>{invoice.status.label}</span> },
        {
            key: "actions",
            label: "Thao tác",
            align: "right",
            actions: true,
            className: "whitespace-nowrap",
            render: (invoice) => (
                <div className="flex justify-end gap-2">
                    <Link to={invoiceHref(invoice)} className="btn btn-secondary h-8 px-3 text-sm">
                        Chi tiết
                    </Link>
                    {invoice.canRefund && (
                        <Link {...refundLink(invoice)} className="btn btn-secondary h-8 px-3 text-sm text-primary">
                            Yêu cầu hoàn
                        </Link>
                    )}
                </div>
            ),
        },
    ];

    return (
        <DataTable
            columns={columns}
            rows={invoices}
            labelledBy={labelledBy}
            empty={empty}
            footer={footer}
            rowClassName={(invoice) => (invoice.remaining > 0 ? "bg-warning-soft/40" : undefined)}
        />
    );
};

export default InvoiceTable;
