import { Plus } from "lucide-react";
import { formatNumber } from "@/utils/format";
import ClinicalExamSection from "./ClinicalExamSection";
import RowActions from "./RowActions";

// "Thủ thuật đã thực hiện": what was done in this session: procedure, what exactly was done, its price, and the total the
// session costs (the plan's cost was only an estimate). No discount.
// onAdd / onEdit(item) / onRemove(item) open the dialogs (owned by the parent); without them the table is read-only.
// error: shown under the table (e.g. no procedure when the session is completed).
// emptyText / totalLabel: wording for another use (the minor surgery room).
// session: a treatment session of a plan: the procedures of the plan ("Theo phương án", in the session's share, no price)
// and the extras ("Phát sinh", charged on top) are listed apart, with the quantity. The footer adds up what the session
// costs: its share of the plan (share, null = not planned) + the extras = "Thu buổi này".
const TreatmentItemTable = ({
    items = [],
    session = false,
    share = null,
    error,
    onAdd,
    onEdit,
    onRemove,
    emptyText = "Chưa có thủ thuật nào. Thêm những gì đã làm trong buổi điều trị.",
    totalLabel = "Tổng chi phí buổi điều trị",
}) => {
    const editable = Boolean(onEdit || onRemove);
    const amountOf = (item) => (Number(item.unitPrice) || 0) * (Number(item.quantity) || 0);
    const isExtra = (item) => !session || item.isExtra !== false;
    const total = items.filter(isExtra).reduce((sum, item) => sum + amountOf(item), 0);
    const columns = (session ? 4 : 3) + (editable ? 1 : 0);
    const groups = session
        ? [
              { key: "plan", label: "Theo phương án", className: "bg-primary-soft text-primary", rows: items.filter((item) => !isExtra(item)) },
              { key: "extra", label: "Phát sinh", className: "bg-warning-soft text-warning", rows: items.filter(isExtra) },
          ].filter((group) => group.rows.length > 0)
        : [{ key: "all", rows: items }];

    const row = (item) => (
        <tr key={item.id}>
            <td data-primary className="py-3 text-body-sm text-ink">
                {item.name}
                {session && isExtra(item) && item.priceNote && <p className="text-caption text-warning">Đổi giá: {item.priceNote}</p>}
            </td>
            <td data-label="Nội dung thủ thuật" className="text-body-sm text-body">
                {item.description || "—"}
            </td>
            {session && (
                <td data-label="Số lượng" className="num text-right text-body-sm text-body">
                    {formatNumber(Number(item.quantity) || 0)}
                </td>
            )}
            <td data-label={session ? "Thành tiền" : "Đơn giá"} className="num text-right text-body-sm font-medium text-ink">
                {isExtra(item) ? formatNumber(amountOf(item)) : <span className="font-normal text-muted">Trong phần buổi</span>}
            </td>
            {editable && (
                <td data-actions className="text-right whitespace-nowrap">
                    <RowActions label={item.name} onEdit={onEdit && (() => onEdit(item))} onRemove={onRemove && (() => onRemove(item))} />
                </td>
            )}
        </tr>
    );

    return (
        <ClinicalExamSection
            title="Thủ thuật đã thực hiện"
            badge={items.length > 0 && <span className="num rounded-full bg-primary-soft px-2 py-0.5 text-caption font-medium text-primary">{items.length}</span>}
            action={
                onAdd && (
                    <button type="button" className="btn btn-primary" onClick={onAdd}>
                        <Plus className="size-4" aria-hidden="true" />
                        Thêm thủ thuật
                    </button>
                )
            }
            flush
            className="overflow-hidden"
        >
            {items.length === 0 ? (
                <p className="px-5 py-6 text-center text-muted">{emptyText}</p>
            ) : (
                <div className="table-wrap rounded-none border-0">
                    <table className="table table-stack-sm [&_td]:px-4 [&_th]:px-4">
                        <thead>
                            <tr>
                                <th scope="col">Tên thủ thuật</th>
                                <th scope="col">Nội dung thủ thuật</th>
                                {session && (
                                    <th scope="col" className="w-16 text-right">
                                        SL
                                    </th>
                                )}
                                <th scope="col" className="w-32 text-right">
                                    {session ? "Thành tiền" : "Đơn giá"}
                                </th>
                                {editable && (
                                    <th scope="col" className="w-20">
                                        <span className="sr-only">Thao tác</span>
                                    </th>
                                )}
                            </tr>
                        </thead>
                        {groups.map((group) => (
                            <tbody key={group.key}>
                                {group.label && (
                                    <tr>
                                        <th scope="colgroup" colSpan={columns} className="bg-surface-muted py-2 text-left">
                                            <span className={`rounded-full px-2 py-0.5 text-caption font-medium ${group.className}`}>{group.label}</span>
                                        </th>
                                    </tr>
                                )}
                                {group.rows.map(row)}
                            </tbody>
                        ))}
                        <tfoot className="[&>tr:first-child>*]:border-t-2 [&>tr:first-child>*]:border-border">
                            {session && (
                                <tr>
                                    <th scope="row" colSpan={3} className="pt-3 pb-1 text-right text-body-sm font-normal text-body">
                                        Phần buổi theo phương án
                                    </th>
                                    <td className="num pt-3 pb-1 text-right text-body-sm whitespace-nowrap text-body">{share == null ? "—" : `${formatNumber(share)} ₫`}</td>
                                    {editable && <td />}
                                </tr>
                            )}
                            <tr>
                                <th scope="row" colSpan={session ? 3 : 2} className={`text-right text-body-sm ${session ? "py-1 font-normal text-body" : "py-3 font-medium text-body"}`}>
                                    {totalLabel}
                                </th>
                                <td className={`num text-right whitespace-nowrap ${session ? "py-1 text-body-sm text-body" : "py-3 text-body font-semibold text-ink"}`}>{formatNumber(total)} ₫</td>
                                {editable && <td />}
                            </tr>
                            {session && (
                                <tr>
                                    <th scope="row" colSpan={3} className="py-3 text-right text-body-sm font-medium text-ink">
                                        Thu buổi này
                                    </th>
                                    <td className="num py-3 text-right text-body font-semibold whitespace-nowrap text-ink">{formatNumber((share ?? 0) + total)} ₫</td>
                                    {editable && <td />}
                                </tr>
                            )}
                        </tfoot>
                    </table>
                </div>
            )}
            {error && <p className="error-text px-5 pb-4">{error}</p>}
        </ClinicalExamSection>
    );
};

export default TreatmentItemTable;
