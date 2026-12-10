import { Plus } from "lucide-react";
import { formatNumber } from "@/utils/format";
import ClinicalExamSection from "./ClinicalExamSection";
import RowActions from "./RowActions";

// "Thủ thuật đã thực hiện": what was done in this session, as on the clinic's treatment sheet: procedure, unit, quantity.
// No price: the session costs what its service costs in the plan. items: see utils/examination (procedures).
// onAdd / onEdit(item) / onRemove(item) open the dialogs (owned by the parent); without them the table is read-only.
// error: shown under the table (e.g. no procedure when the session is completed).
const TreatmentItemTable = ({ items = [], error, onAdd, onEdit, onRemove }) => {
    const editable = Boolean(onEdit || onRemove);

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
                <p className="px-5 py-6 text-center text-muted">Chưa có thủ thuật nào. Thêm những gì đã làm trong buổi điều trị.</p>
            ) : (
                <div className="table-wrap rounded-none border-0">
                    <table className="table table-stack-sm [&_td]:px-4 [&_th]:px-4">
                        <thead>
                            <tr>
                                <th scope="col">Thủ thuật</th>
                                <th scope="col" className="w-20">
                                    ĐVT
                                </th>
                                <th scope="col" className="w-16 text-right">
                                    SL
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
                                    <td data-label="Đơn vị tính" className="text-body-sm text-body">
                                        {item.unit}
                                    </td>
                                    <td data-label="Số lượng" className="num text-right text-body-sm text-body">
                                        {formatNumber(item.quantity)}
                                    </td>
                                    {editable && (
                                        <td data-actions className="text-right whitespace-nowrap">
                                            <RowActions label={item.name} onEdit={onEdit && (() => onEdit(item))} onRemove={onRemove && (() => onRemove(item))} />
                                        </td>
                                    )}
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </div>
            )}
            {error && <p className="error-text px-5 pb-4">{error}</p>}
        </ClinicalExamSection>
    );
};

export default TreatmentItemTable;
