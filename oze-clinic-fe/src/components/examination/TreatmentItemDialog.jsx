import { useId, useState } from "react";
import Modal from "@/components/ui/Modal";
import SuggestInput from "@/components/ui/SuggestInput";
import useAsync from "@/hooks/useAsync";
import { findProcedureByName, getActiveProcedures } from "@/services/catalogService";
import { PROCEDURE_LIMITS } from "@/utils/examination";
import { formatDateTime, formatNumber } from "@/utils/format";

const FieldError = ({ id, message }) =>
    message ? (
        <p id={id} className="error-text">
            {message}
        </p>
    ) : null;

const Required = () => <span className="text-danger-solid"> *</span>;

// "Thêm thủ thuật" / "Sửa thủ thuật": procedure name (suggested from the clinic's list, admin "Thủ thuật", or typed freely),
// what exactly was done, and its price. A name of the list (same name, case and spaces ignored, accents must match) takes
// the list's price, which cannot be changed here; a name the list lacks is priced by the doctor.
// No quantity or discount: the session costs the sum of its procedures' prices.
// item: the one being edited, or null to add.
// subtitle: "Nguyễn Văn A · Lượt khám LK-1019-012" when adding (editing shows when the item was added).
// onSave receives { ...item, procedureId, name, unit, description, quantity: 1, unitPrice }.
const TreatmentItemDialog = ({ item = null, patientName, subtitle, busy = false, onSave, onClose }) => {
    const ids = {
        name: useId(),
        nameError: useId(),
        description: useId(),
        descriptionError: useId(),
        unitPrice: useId(),
        unitPriceError: useId(),
        unitPriceHint: useId(),
    };
    const [form, setForm] = useState({
        name: item?.name ?? "",
        description: item?.description ?? "",
        unitPrice: item?.unitPrice ?? null,
    });
    const { loading, value: catalog } = useAsync(getActiveProcedures, []);
    const procedures = catalog?.success ? catalog.data : [];
    const options = procedures.map((procedure) => ({ value: procedure.name }));
    const picked = findProcedureByName(procedures, form.name);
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
            description:
                form.description.trim().length > PROCEDURE_LIMITS.description ? `Nội dung thủ thuật tối đa ${formatNumber(PROCEDURE_LIMITS.description)} ký tự.` : null,
            unitPrice: picked
                ? null
                : form.unitPrice == null
                  ? "Nhập đơn giá (nhập 0 nếu không tính tiền)."
                  : form.unitPrice > PROCEDURE_LIMITS.unitPrice
                    ? "Đơn giá quá lớn."
                    : null,
        };
        setErrors(nextErrors);
        if (Object.values(nextErrors).some(Boolean)) return;
        onSave({
            ...item,
            procedureId: picked?.id ?? kept?.procedureId ?? null,
            name: picked?.name ?? name,
            unit,
            description: form.description.trim(),
            quantity: 1,
            unitPrice: picked ? picked.price : form.unitPrice,
        });
    };

    return (
        <Modal title={item ? "Sửa thủ thuật" : "Thêm thủ thuật"} description={description} onClose={onClose} closeDisabled={busy}>
            <form noValidate onSubmit={handleSubmit} className="mt-5 flex flex-col gap-4">
                <div className="field">
                    <label htmlFor={ids.name} className="label">
                        Tên thủ thuật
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

                <div className="field">
                    <label htmlFor={ids.description} className="label">
                        Nội dung thủ thuật
                    </label>
                    <input
                        id={ids.description}
                        className="input"
                        maxLength={PROCEDURE_LIMITS.description}
                        placeholder="Ví dụ: Hàn r37"
                        value={form.description}
                        aria-invalid={errors.description ? true : undefined}
                        aria-describedby={errors.description ? ids.descriptionError : undefined}
                        onChange={(event) => update({ description: event.target.value }, "description")}
                    />
                    <FieldError id={ids.descriptionError} message={errors.description} />
                </div>

                <div className="field">
                    <label htmlFor={ids.unitPrice} className="label">
                        Đơn giá (₫)
                        <Required />
                    </label>
                    <input
                        id={ids.unitPrice}
                        className={picked ? "input input-readonly num" : "input num"}
                        inputMode="numeric"
                        placeholder="Ví dụ: 320.000"
                        readOnly={Boolean(picked)}
                        value={picked ? formatNumber(picked.price) : form.unitPrice == null ? "" : formatNumber(form.unitPrice)}
                        aria-invalid={errors.unitPrice ? true : undefined}
                        aria-describedby={errors.unitPrice ? ids.unitPriceError : picked ? ids.unitPriceHint : undefined}
                        onChange={(event) => {
                            if (picked) return;
                            const digits = event.target.value.replace(/\D/g, "").slice(0, 10);
                            update({ unitPrice: digits ? Number(digits) : null }, "unitPrice");
                        }}
                    />
                    <FieldError id={ids.unitPriceError} message={errors.unitPrice} />
                    {picked && (
                        <p id={ids.unitPriceHint} className="text-caption text-muted">
                            Đơn giá theo danh mục thủ thuật, không sửa được.
                        </p>
                    )}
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
