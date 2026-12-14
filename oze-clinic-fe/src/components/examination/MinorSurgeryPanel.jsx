import { useState } from "react";
import ConfirmExamDialog from "@/components/examination/ConfirmExamDialog";
import TreatmentItemDialog from "@/components/examination/TreatmentItemDialog";
import TreatmentItemTable from "@/components/examination/TreatmentItemTable";
import { formatNumber } from "@/utils/format";

// The minor surgery in progress on the doctor's "Hàng chờ" (patient sent here after the examination): the procedures done
// (same dialog as a treatment session: name from the clinic's list or typed, content, price from the list when the name
// matches), then "Hoàn thành tiểu phẫu". The surgery is charged on the visit's invoice; the patient pays once at the desk.
// item: the queue row (its procedures as saved); onSave(procedures) saves the whole list; onComplete finishes.
const MinorSurgeryPanel = ({ item, busy = false, onSave, onComplete }) => {
    // null | { type: "add" } | { type: "edit", item } | { type: "delete", item } | { type: "complete" }
    const [dialog, setDialog] = useState(null);
    const procedures = item.procedures ?? [];
    const total = procedures.reduce((sum, procedure) => sum + (Number(procedure.unitPrice) || 0), 0);

    const save = async (next) => {
        if (await onSave(next)) setDialog(null);
    };
    const saveItem = (edited) =>
        save(dialog?.type === "edit" ? procedures.map((procedure) => (procedure.id === dialog.item.id ? edited : procedure)) : [...procedures, edited]);
    const removeItem = () => save(procedures.filter((procedure) => procedure.id !== dialog.item.id));
    const complete = async () => {
        if (await onComplete()) setDialog(null);
    };

    return (
        <section aria-label="Tiểu phẫu đang thực hiện" className="flex flex-col gap-3">
            <TreatmentItemTable
                items={procedures}
                emptyText="Chưa có thủ thuật nào. Thêm những gì đã làm trong lần tiểu phẫu này."
                totalLabel="Tổng chi phí tiểu phẫu"
                onAdd={busy ? undefined : () => setDialog({ type: "add" })}
                onEdit={busy ? undefined : (procedure) => setDialog({ type: "edit", item: procedure })}
                onRemove={busy ? undefined : (procedure) => setDialog({ type: "delete", item: procedure })}
            />
            <div className="flex flex-wrap items-center justify-end gap-3">
                <p className="text-caption text-muted">Chi phí tiểu phẫu được cộng vào hoá đơn của lượt khám, bệnh nhân thanh toán một lần tại quầy.</p>
                <button type="button" className="btn btn-primary" disabled={busy || procedures.length === 0} onClick={() => setDialog({ type: "complete" })}>
                    Hoàn thành tiểu phẫu
                </button>
            </div>

            {(dialog?.type === "add" || dialog?.type === "edit") && (
                <TreatmentItemDialog
                    item={dialog.item ?? null}
                    patientName={item.patientName}
                    subtitle={`${item.patientName} · Tiểu phẫu số ${item.queueNumber}`}
                    busy={busy}
                    onSave={saveItem}
                    onClose={() => setDialog(null)}
                />
            )}
            {dialog?.type === "delete" && (
                <ConfirmExamDialog
                    title="Xoá thủ thuật?"
                    description={`${dialog.item.name.replace(/[.\s]+$/, "")} sẽ bị xoá khỏi lần tiểu phẫu này.`}
                    confirmLabel="Xoá thủ thuật"
                    danger
                    busy={busy}
                    onConfirm={removeItem}
                    onClose={() => setDialog(null)}
                />
            )}
            {dialog?.type === "complete" && (
                <ConfirmExamDialog
                    title="Hoàn thành tiểu phẫu"
                    description={`${item.patientName} · ${procedures.length} thủ thuật · ${formatNumber(total)} ₫. Lượt khám kết thúc, bệnh nhân ra quầy lễ tân thanh toán. Không sửa thủ thuật được nữa.`}
                    confirmLabel="Hoàn thành tiểu phẫu"
                    busy={busy}
                    onConfirm={complete}
                    onClose={() => setDialog(null)}
                />
            )}
        </section>
    );
};

export default MinorSurgeryPanel;
