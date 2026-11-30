import { useId, useState } from "react";
import Modal from "@/components/ui/Modal";
import { PROCEDURE_LIMITS, PROCEDURE_UNITS, parseMoney, procedureAmount } from "@/utils/examination";
import { formatDateTime, formatNumber } from "@/utils/format";

const FieldError = ({ id, message }) =>
    message ? (
        <p id={id} className="error-text">
            {message}
        </p>
    ) : null;

const Required = () => <span className="text-danger-solid"> *</span>;

// "Thêm thủ thuật" / "Sửa thủ thuật": what the doctor did, typed in (not picked from the service catalog), its unit, quantity
// and unit price; the amount is worked out. item: the one being edited, or null to add.
// subtitle: "Nguyễn Văn A · Lượt khám LK-1019-012" when adding (editing shows when the item was added).
// onSave receives { ...item, name, unit, quantity, unitPrice }.
const TreatmentItemDialog = ({ item = null, patientName, subtitle, busy = false, onSave, onClose }) => {
    const ids = { name: useId(), nameError: useId(), unit: useId(), quantity: useId(), quantityError: useId(), price: useId(), priceError: useId() };
    const [form, setForm] = useState({
        name: item?.name ?? "",
        unit: item?.unit ?? "Răng",
        quantity: item?.quantity ?? 1,
        unitPrice: item?.unitPrice ?? null,
    });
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
            name: !name ? "Nhập tên thủ thuật." : name.length > PROCEDURE_LIMITS.name ? `Tối đa ${PROCEDURE_LIMITS.name} ký tự.` : null,
            quantity:
                !Number.isInteger(form.quantity) || form.quantity < 1 || form.quantity > PROCEDURE_LIMITS.quantity
                    ? `Số lượng từ 1 đến ${formatNumber(PROCEDURE_LIMITS.quantity)}.`
                    : null,
            unitPrice: form.unitPrice == null ? "Nhập đơn giá." : null,
        };
        setErrors(nextErrors);
        if (Object.values(nextErrors).some(Boolean)) return;
        onSave({ ...item, name, unit: form.unit, quantity: form.quantity, unitPrice: form.unitPrice });
    };

    return (
        <Modal title={item ? "Sửa thủ thuật" : "Thêm thủ thuật"} description={description} onClose={onClose} closeDisabled={busy}>
            <form noValidate onSubmit={handleSubmit} className="mt-5 flex flex-col gap-4">
                <div className="field">
                    <label htmlFor={ids.name} className="label">
                        Thủ thuật
                        <Required />
                    </label>
                    <input
                        id={ids.name}
                        className="input"
                        maxLength={PROCEDURE_LIMITS.name}
                        placeholder="Ví dụ: Trám composite"
                        value={form.name}
                        aria-invalid={errors.name ? true : undefined}
                        aria-describedby={errors.name ? ids.nameError : undefined}
                        onChange={(event) => update({ name: event.target.value }, "name")}
                    />
                    <FieldError id={ids.nameError} message={errors.name} />
                </div>

                <div className="grid grid-cols-2 gap-3 sm:grid-cols-3">
                    <div className="field">
                        <label htmlFor={ids.unit} className="label">
                            Đơn vị tính
                        </label>
                        <select id={ids.unit} className="input" value={form.unit} onChange={(event) => update({ unit: event.target.value }, "unit")}>
                            {PROCEDURE_UNITS.map((unit) => (
                                <option key={unit} value={unit}>
                                    {unit}
                                </option>
                            ))}
                        </select>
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
                    <div className="field col-span-2 sm:col-span-1">
                        <label htmlFor={ids.price} className="label">
                            Đơn giá (₫)
                            <Required />
                        </label>
                        <input
                            id={ids.price}
                            className="input num"
                            inputMode="numeric"
                            placeholder="0"
                            value={form.unitPrice == null ? "" : formatNumber(form.unitPrice)}
                            aria-invalid={errors.unitPrice ? true : undefined}
                            aria-describedby={errors.unitPrice ? ids.priceError : undefined}
                            onChange={(event) => update({ unitPrice: parseMoney(event.target.value) }, "unitPrice")}
                        />
                        <FieldError id={ids.priceError} message={errors.unitPrice} />
                    </div>
                </div>

                <p className="flex items-baseline justify-between gap-3 rounded-[10px] bg-surface-tint px-3.5 py-2.5 text-body-sm">
                    <span className="text-body">Thành tiền</span>
                    <span className="num font-semibold text-ink">{formatNumber(procedureAmount(form))} ₫</span>
                </p>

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
