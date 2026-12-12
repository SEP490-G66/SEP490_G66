import { useId, useState } from "react";
import Modal from "@/components/ui/Modal";
import SuggestInput from "@/components/ui/SuggestInput";
import useAsync from "@/hooks/useAsync";
import { getActiveProcedures } from "@/services/catalogService";
import { PROCEDURE_LIMITS } from "@/utils/examination";
import { formatDateTime, formatNumber } from "@/utils/format";

const FieldError = ({ id, message }) =>
    message ? (
        <p id={id} className="error-text">
            {message}
        </p>
    ) : null;

const Required = () => <span className="text-danger-solid"> *</span>;

// "Thêm thủ thuật" / "Sửa thủ thuật": what the doctor did and the quantity; no price. The name is suggested from the
// clinic's procedure list (admin "Thủ thuật"), which also gives the unit; one the list lacks is typed freely, with no
// unit. item: the one being edited, or null to add.
// subtitle: "Nguyễn Văn A · Lượt khám LK-1019-012" when adding (editing shows when the item was added).
// onSave receives { ...item, procedureId, name, unit, quantity }.
const TreatmentItemDialog = ({ item = null, patientName, subtitle, busy = false, onSave, onClose }) => {
    const ids = { name: useId(), nameError: useId(), unit: useId(), quantity: useId(), quantityError: useId() };
    const [form, setForm] = useState({
        name: item?.name ?? "",
        quantity: item?.quantity ?? 1,
    });
    const { loading, value: catalog } = useAsync(getActiveProcedures, []);
    const procedures = catalog?.success ? catalog.data : [];
    const options = procedures.map((procedure) => ({ value: procedure.name, detail: procedure.unit }));
    const picked = procedures.find((procedure) => procedure.name === form.name.trim());
    // Unchanged procedure kept from before (typed before the list, or turned off since)
    const kept = !picked && item && form.name.trim() === item.name ? item : null;
    const unit = picked?.unit ?? kept?.unit ?? "";
    const [errors, setErrors] = useState({});
    const update = (changes, field) => {
        setForm((current) => ({ ...current, ...changes }));
        if (errors[field]) setErrors((current) => ({ ...current, [field]: null }));
    };

    const description = item ? [patientName, `thêm lúc ${formatDateTime(item.createdAt)}`].filter(Boolean).join(" · ") : subtitle;

    const handleSubmit = (event) => {
        event.preventDefault();
        const name = form.name.trim();
        const nextErrors = {
            name: !name ? "Nhập thủ thuật." : name.length > PROCEDURE_LIMITS.name ? `Tên thủ thuật tối đa ${formatNumber(PROCEDURE_LIMITS.name)} ký tự.` : null,
            quantity:
                !Number.isInteger(form.quantity) || form.quantity < 1 || form.quantity > PROCEDURE_LIMITS.quantity
                    ? `Số lượng từ 1 đến ${formatNumber(PROCEDURE_LIMITS.quantity)}.`
                    : null,
        };
        setErrors(nextErrors);
        if (Object.values(nextErrors).some(Boolean)) return;
        onSave({ ...item, procedureId: picked?.id ?? kept?.procedureId ?? null, name, unit, quantity: form.quantity });
    };

    return (
        <Modal title={item ? "Sửa thủ thuật" : "Thêm thủ thuật"} description={description} onClose={onClose} closeDisabled={busy}>
            <form noValidate onSubmit={handleSubmit} className="mt-5 flex flex-col gap-4">
                <div className="field">
                    <label htmlFor={ids.name} className="label">
                        Thủ thuật
                        <Required />
                    </label>
                    <SuggestInput
                        id={ids.name}
                        options={options}
                        maxLength={PROCEDURE_LIMITS.name}
                        placeholder={loading ? "Đang tải danh mục thủ thuật…" : "Gõ để tìm hoặc nhập tên, ví dụ: trám"}
                        value={form.name}
                        aria-invalid={errors.name ? true : undefined}
                        aria-describedby={errors.name ? ids.nameError : undefined}
                        onChange={(next) => update({ name: next }, "name")}
                    />
                    <FieldError id={ids.nameError} message={errors.name} />
                    {!errors.name && !loading && form.name.trim() && !picked && !kept && (
                        <p className="text-caption text-muted">Thủ thuật chưa có trong danh mục, sẽ được lưu theo tên bạn nhập.</p>
                    )}
                    {catalog && !catalog.success && <p className="error-text">Không tải được danh mục thủ thuật, vui lòng thử lại.</p>}
                </div>

                <div className="grid grid-cols-2 gap-3">
                    <div className="field">
                        <label htmlFor={ids.unit} className="label">
                            Đơn vị tính
                        </label>
                        <input id={ids.unit} className="input" value={unit} placeholder="—" readOnly />
                    </div>
                    <div className="field">
                        <label htmlFor={ids.quantity} className="label">
                            Số lượng
                            <Required />
                        </label>
                        <input
                            id={ids.quantity}
                            className="input num"
                            inputMode="numeric"
                            value={form.quantity ?? ""}
                            aria-invalid={errors.quantity ? true : undefined}
                            aria-describedby={errors.quantity ? ids.quantityError : undefined}
                            onChange={(event) => {
                                const digits = event.target.value.replace(/\D/g, "").slice(0, 4);
                                update({ quantity: digits ? Number(digits) : null }, "quantity");
                            }}
                        />
                        <FieldError id={ids.quantityError} message={errors.quantity} />
                    </div>
                </div>

                <div className="modal-actions -mx-5 mt-2 border-t border-border px-5 pt-4 sm:-mx-6 sm:px-6">
                    <button type="button" className="btn btn-secondary" disabled={busy} onClick={onClose}>
                        Huỷ
                    </button>
                    <button type="submit" className="btn btn-primary" disabled={busy}>
                        {busy && <span className="btn-spinner" aria-hidden="true" />}
                        {item ? "Lưu thay đổi" : "Thêm thủ thuật"}
                    </button>
                </div>
            </form>
        </Modal>
    );
};

export default TreatmentItemDialog;
