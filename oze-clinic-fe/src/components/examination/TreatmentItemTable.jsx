import { Plus } from "lucide-react";
import { formatNumber } from "@/utils/format";
import ClinicalExamSection from "./ClinicalExamSection";
import RowActions from "./RowActions";

// "Thủ thuật đã thực hiện": what was done in this session: procedure, what exactly was done, its price, and the total the
// session costs (the plan's cost was only an estimate). No discount.
// onAdd / onEdit(item) / onRemove(item) open the dialogs (owned by the parent); without them the table is read-only.
// error: shown under the table (e.g. no procedure when the session is completed).
// emptyText / totalLabel: wording for another use (the minor surgery room).
const TreatmentItemTable = ({
    items = [],
    error,
    onAdd,
    onEdit,
    onRemove,
    emptyText = "Chưa có thủ thuật nào. Thêm những gì đã làm trong buổi điều trị.",
    totalLabel = "Tổng chi phí buổi điều trị",
}) => {
    const editable = Boolean(onEdit || onRemove);
    const amountOf = (item) => (Number(item.unitPrice) || 0) * (Number(item.quantity) || 0);
    const total = items.reduce((sum, item) => sum + amountOf(item), 0);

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
                                <th scope="col" className="w-32 text-right">
                                    Đơn giá
                                </th>
                                {editable && (
                                    <th scope="col" className="w-20">
                                        <span className="sr-only">Thao tác</span>
                                    </th>
                                )}
                            </tr>
                        </thead>
                        <tbody>
                            {items.map((item) => (
                                <tr key={item.id}>
                                    <td data-primary className="py-3 text-body-sm text-ink">
                                        {item.name}
                                    </td>
                                    <td data-label="Nội dung thủ thuật" className="text-body-sm text-body">
                                        {item.description || "—"}
                                    </td>
                                    <td data-label="Đơn giá" className="num text-right text-body-sm font-medium text-ink">
                                        {formatNumber(amountOf(item))}
                                    </td>
                                    {editable && (
                                        <td data-actions className="text-right whitespace-nowrap">
                                            <RowActions label={item.name} onEdit={onEdit && (() => onEdit(item))} onRemove={onRemove && (() => onRemove(item))} />
                                        </td>
                                    )}
                                </tr>
                            ))}
                        </tbody>
                        <tfoot>
                            <tr>
                                <th scope="row" colSpan={2} className="py-3 text-right text-body-sm font-medium text-body">
                                    {totalLabel}
                                </th>
                                <td className="num py-3 text-right text-body font-semibold text-ink">{formatNumber(total)} ₫</td>
                                {editable && <td />}
                            </tr>
                        </tfoot>
                    </table>
                </div>
            )}
            {error && <p className="error-text px-5 pb-4">{error}</p>}
        </ClinicalExamSection>
    );
};

export default TreatmentItemTable;
