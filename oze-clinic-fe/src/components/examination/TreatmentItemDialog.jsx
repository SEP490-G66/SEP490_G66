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
// what exactly was done (the tooth goes here: "Hàn r37"), and its price. A name of the list (same name, case and spaces
// ignored, accents must match) takes the list's price; a name the list lacks is priced by the doctor.
// session (a treatment session of a plan): the procedure is of the plan (Theo phương án: recorded only, the session's share
// covers it, no price) or an extra (Phát sinh: charged on top), with a quantity. An extra of the list starts at the list's
// price and may be changed, with the reason. Without session (minor surgery): quantity 1 and the list's price as it is.
// In a session the procedure is picked by its service ("Dịch vụ") and the service's type ("Loại dịch vụ"): its name and
// price come from them (the type's price, the service's when it has no type), the name can be written more precisely.
// "Khác": a procedure no service covers, named and priced by the doctor.
// services (session): [{ id, name, price, types: [{ id, name, price }] }] the services in use with their types in use.
// item: the one being edited, or null to add.
// subtitle: "Nguyễn Văn A · Lượt khám LK-1019-012" when adding (editing shows when the item was added).
// onSave receives { ...item, procedureId, serviceId, serviceVariantId, name, unit, description, quantity, unitPrice, isExtra,
// priceNote }.
const OTHER = "other";

// The services offered; the one of the item being edited stays even when it was turned off since (with its type)
const serviceOptionsOf = (services, item) => {
    if (!item?.serviceId) return services;
    const id = String(item.serviceId);
    const kept = services.find((service) => String(service.id) === id);
    const keptType = item.serviceVariantId ? { id: String(item.serviceVariantId), name: item.name, price: null } : null;
    if (!kept) return [...services, { id, name: item.name, price: null, types: keptType ? [keptType] : [] }];
    if (keptType && !kept.types.some((type) => String(type.id) === keptType.id))
        return services.map((service) => (service === kept ? { ...service, types: [...service.types, keptType] } : service));
    return services;
};

const TreatmentItemDialog = ({ item = null, patientName, subtitle, session = false, services = [], busy = false, onSave, onClose }) => {
    const ids = {
        name: useId(),
        nameError: useId(),
        description: useId(),
        descriptionError: useId(),
        unitPrice: useId(),
        unitPriceError: useId(),
        unitPriceHint: useId(),
        quantity: useId(),
        quantityError: useId(),
        priceNote: useId(),
        priceNoteError: useId(),
        service: useId(),
        serviceError: useId(),
        type: useId(),
        typeError: useId(),
    };
    const [form, setForm] = useState({
        name: item?.name ?? "",
        description: item?.description ?? "",
        unitPrice: item?.unitPrice ?? null,
        quantity: item?.quantity ?? 1,
        // Items saved before the choice existed were charged: they are extras
        isExtra: item ? item.isExtra !== false : true,
        priceNote: item?.priceNote ?? "",
        // Recorded before services were picked: "Khác"
        serviceId: item?.serviceId ? String(item.serviceId) : item ? OTHER : "",
        typeId: item?.serviceVariantId ? String(item.serviceVariantId) : "",
    });
    // Minor surgery: the clinic's procedure list (a session picks a service instead)
    const { loading, value: catalog } = useAsync(session ? async () => null : getActiveProcedures, []);
    const procedures = catalog?.success ? catalog.data : [];
    const options = procedures.map((procedure) => ({ value: procedure.name }));
    const picked = session ? null : findProcedureByName(procedures, form.name);
    // Unchanged procedure kept from before (typed before the list, or turned off since)
    const kept = !picked && item && form.name.trim() === item.name ? item : null;

    // Session: the service and type picked, and their price
    const serviceOptions = session ? serviceOptionsOf(services, item) : [];
    const isOther = session && form.serviceId === OTHER;
    const service = session && !isOther ? (serviceOptions.find((entry) => String(entry.id) === form.serviceId) ?? null) : null;
    const types = service?.types ?? [];
    const type = types.find((entry) => String(entry.id) === form.typeId) ?? null;
    const listPrice = !service ? null : type ? type.price : types.length ? null : service.price;

    const unit = isOther ? (item?.unit ?? "") : session ? "" : (picked?.unit ?? kept?.unit ?? "");
    const priced = !session || form.isExtra;
    const listed = session ? listPrice != null : Boolean(picked);
    // An extra may take another price than the list's (with the reason); in minor surgery the list's price stands
    const editablePrice = session ? form.isExtra && (listed || isOther || Boolean(service)) : !picked;
    const unitPrice = session ? (form.unitPrice ?? listPrice) : picked ? picked.price : form.unitPrice;
    const priceChanged = session && form.isExtra && listed && unitPrice !== listPrice;

    const pickService = (serviceId) => {
        const next = serviceOptions.find((entry) => String(entry.id) === serviceId);
        // A service without types names the procedure; a type does once picked; "Khác" is typed
        const name = next && !next.types.length ? next.name : "";
        setForm((current) => ({ ...current, serviceId, typeId: "", unitPrice: null, priceNote: "", name }));
        setErrors((current) => ({ ...current, service: null, type: null, name: null }));
    };
    const pickType = (typeId) => {
        const next = types.find((entry) => String(entry.id) === typeId);
        setForm((current) => ({ ...current, typeId, unitPrice: null, priceNote: "", name: next?.name ?? "" }));
        setErrors((current) => ({ ...current, type: null, name: null }));
    };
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
            service: session && !form.serviceId ? "Chọn dịch vụ." : null,
            type: session && service && types.length && !type ? "Chọn loại dịch vụ." : null,
            name: !name ? "Nhập thủ thuật." : name.length > PROCEDURE_LIMITS.name ? `Tên thủ thuật tối đa ${formatNumber(PROCEDURE_LIMITS.name)} ký tự.` : null,
            description:
                form.description.trim().length > PROCEDURE_LIMITS.description ? `Nội dung thủ thuật tối đa ${formatNumber(PROCEDURE_LIMITS.description)} ký tự.` : null,
            unitPrice: !priced
                ? null
                : unitPrice == null
                  ? "Nhập đơn giá (nhập 0 nếu không tính tiền)."
                  : unitPrice > PROCEDURE_LIMITS.unitPrice
                    ? "Đơn giá quá lớn."
                    : null,
            quantity:
                session && !(Number.isInteger(form.quantity) && form.quantity >= 1 && form.quantity <= PROCEDURE_LIMITS.quantity)
                    ? `Số lượng từ 1 đến ${formatNumber(PROCEDURE_LIMITS.quantity)}.`
                    : null,
            priceNote: !priceChanged
                ? null
                : !form.priceNote.trim()
                  ? "Nhập lý do đổi giá."
                  : form.priceNote.trim().length > PROCEDURE_LIMITS.description
                    ? `Lý do đổi giá tối đa ${formatNumber(PROCEDURE_LIMITS.description)} ký tự.`
                    : null,
        };
        setErrors(nextErrors);
        if (Object.values(nextErrors).some(Boolean)) return;
        onSave({
            ...item,
            procedureId: session ? (isOther ? (item?.procedureId ?? null) : null) : (picked?.id ?? kept?.procedureId ?? null),
            serviceId: service ? Number(service.id) : null,
            serviceVariantId: type ? Number(type.id) : null,
            name: picked?.name ?? name,
            unit,
            description: form.description.trim(),
            quantity: session ? form.quantity : 1,
            unitPrice: priced ? unitPrice : 0,
            isExtra: session ? form.isExtra : true,
            // A procedure recorded before ("Khác") keeps the reason it was saved with
            priceNote: priceChanged ? form.priceNote.trim() : isOther ? (item?.priceNote ?? "") : "",
        });
    };

    return (
        <Modal title={item ? "Sửa thủ thuật" : "Thêm thủ thuật"} description={description} onClose={onClose} closeDisabled={busy}>
            <form noValidate onSubmit={handleSubmit} className="mt-5 flex flex-col gap-4">
                {session && (
                    <fieldset className="field">
                        <legend className="label">
                            Loại
                            <Required />
                        </legend>
                        <div className="grid grid-cols-2 gap-2">
                            {[
                                { value: false, label: "Theo phương án" },
                                { value: true, label: "Phát sinh" },
                            ].map((option) => (
                                <label
                                    key={option.label}
                                    className={`flex cursor-pointer items-center gap-2 rounded-lg border px-3 py-2.5 text-body-sm ${form.isExtra === option.value ? "border-primary bg-primary-soft font-medium text-ink" : "border-border text-body"}`}
                                >
                                    <input type="radio" name="procedure-kind" checked={form.isExtra === option.value} onChange={() => update({ isExtra: option.value }, "unitPrice")} />
                                    {option.label}
                                </label>
                            ))}
                        </div>
                    </fieldset>
                )}
                {session && (
                    <div className="field">
                        <label htmlFor={ids.service} className="label">
                            Dịch vụ
                            <Required />
                        </label>
                        <select
                            id={ids.service}
                            className="input"
                            value={form.serviceId}
                            aria-invalid={errors.service ? true : undefined}
                            aria-describedby={errors.service ? ids.serviceError : undefined}
                            onChange={(event) => pickService(event.target.value)}
                        >
                            <option value="" disabled>
                                Chọn dịch vụ
                            </option>
                            {serviceOptions.map((entry) => (
                                <option key={entry.id} value={String(entry.id)}>
                                    {entry.name}
                                    {!entry.types.length && entry.price != null ? ` · ${formatNumber(entry.price)} ₫` : ""}
                                </option>
                            ))}
                            <option value={OTHER}>Khác</option>
                        </select>
                        <FieldError id={ids.serviceError} message={errors.service} />
                    </div>
                )}
                {session && types.length > 0 && (
                    <div className="field">
                        <label htmlFor={ids.type} className="label">
                            Loại dịch vụ
                            <Required />
                        </label>
                        <select
                            id={ids.type}
                            className="input"
                            value={form.typeId}
                            aria-invalid={errors.type ? true : undefined}
                            aria-describedby={errors.type ? ids.typeError : undefined}
                            onChange={(event) => pickType(event.target.value)}
                        >
                            <option value="" disabled>
                                Chọn loại dịch vụ
                            </option>
                            {types.map((entry) => (
                                <option key={entry.id} value={String(entry.id)}>
                                    {entry.name}
                                    {entry.price != null ? ` · ${formatNumber(entry.price)} ₫` : ""}
                                </option>
                            ))}
                        </select>
                        <FieldError id={ids.typeError} message={errors.type} />
                    </div>
                )}
                <div className="field">
                    <label htmlFor={ids.name} className="label">
                        Tên thủ thuật
                        <Required />
                    </label>
                    {session ? (
                        <input
                            id={ids.name}
                            className="input"
                            maxLength={PROCEDURE_LIMITS.name}
                            value={form.name}
                            aria-invalid={errors.name ? true : undefined}
                            aria-describedby={errors.name ? ids.nameError : undefined}
                            onChange={(event) => update({ name: event.target.value }, "name")}
                        />
                    ) : (
                    <SuggestInput
                        id={ids.name}
                        options={options}
                        maxLength={PROCEDURE_LIMITS.name}
                        placeholder={loading ? "Đang tải danh mục thủ thuật…" : "Gõ để tìm hoặc nhập tên, ví dụ: trám"}
                        value={form.name}
                        aria-invalid={errors.name ? true : undefined}
                        aria-describedby={errors.name ? ids.nameError : undefined}
                        onChange={(next) => update({ name: next, unitPrice: findProcedureByName(procedures, next) ? null : form.unitPrice }, "name")}
                    />
                    )}
                    <FieldError id={ids.nameError} message={errors.name} />
                    {!session && !errors.name && !loading && form.name.trim() && !picked && !kept && (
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

                {session && (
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
                )}

                {priced && (
                    <div className="field">
                        <label htmlFor={ids.unitPrice} className="label">
                            Đơn giá (₫)
                            <Required />
                        </label>
                        <input
                            id={ids.unitPrice}
                            className={!editablePrice ? "input input-readonly num" : "input num"}
                            inputMode="numeric"
                            placeholder="Ví dụ: 320.000"
                            readOnly={!editablePrice}
                            value={unitPrice == null ? "" : formatNumber(unitPrice)}
                            aria-invalid={errors.unitPrice ? true : undefined}
                            aria-describedby={errors.unitPrice ? ids.unitPriceError : listed ? ids.unitPriceHint : undefined}
                            onChange={(event) => {
                                if (!editablePrice) return;
                                const digits = event.target.value.replace(/\D/g, "").slice(0, 10);
                                update({ unitPrice: digits ? Number(digits) : null }, "unitPrice");
                            }}
                        />
                        <FieldError id={ids.unitPriceError} message={errors.unitPrice} />
                        {listed && (
                            <p id={ids.unitPriceHint} className="text-caption text-muted">
                                {session ? `Giá theo danh mục: ${formatNumber(listPrice)} ₫` : "Đơn giá theo danh mục thủ thuật, không sửa được."}
                            </p>
                        )}
                    </div>
                )}

                {priceChanged && (
                    <div className="field">
                        <label htmlFor={ids.priceNote} className="label">
                            Lý do đổi giá
                            <Required />
                        </label>
                        <input
                            id={ids.priceNote}
                            className="input"
                            maxLength={PROCEDURE_LIMITS.description}
                            value={form.priceNote}
                            aria-invalid={errors.priceNote ? true : undefined}
                            aria-describedby={errors.priceNote ? ids.priceNoteError : undefined}
                            onChange={(event) => update({ priceNote: event.target.value }, "priceNote")}
                        />
                        <FieldError id={ids.priceNoteError} message={errors.priceNote} />
                    </div>
                )}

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
