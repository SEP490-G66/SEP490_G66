import { useEffect, useRef, useState } from "react";
import { Pencil, X } from "lucide-react";
import { toast } from "react-toastify";
import ServiceTypeFormPopup from "@/components/popup/service/ServiceTypeFormPopup";
import FormField from "@/components/ui/FormField";
import Modal from "@/components/ui/Modal";
import ImagingServiceFields from "@/components/popup/service/ImagingServiceFields";
import { createService, getNextServiceCode, updateService } from "@/services/serviceManagementService";
import { ROOM_TYPES } from "@/utils/constants/room";
import { AREA_OPTION_SEPARATOR, IMAGING_AREA_MODES, JAWS, splitAreaOptions } from "@/utils/imagingRequest";
import { isRequiredEmpty, requiredMessage } from "@/utils/validation";

// Same limits as CreateServiceRequest in the backend; the price cap keeps typing sane (999.999.999 ₫).
const SERVICE_LIMITS = { CODE_MAX: 20, NAME_MAX: 200, DESCRIPTION_MAX: 500, PRICE_DIGITS_MAX: 9, DURATION_DIGITS_MAX: 3, RECALL_MIN: 1, RECALL_MAX: 60 };
const ALL_JAWS = [JAWS.UPPER, JAWS.LOWER];
const EMPTY_IMAGING = { imagingModality: "", imagingAreaMode: "", imagingDefaultArea: "", imagingAreaOptions: "", imagingJaws: ALL_JAWS };
const EMPTY_WEBSITE = { show: false, slug: "", order: "", imageUrl: "", details: "", benefits: [], steps: [] };
// A service is done either in a treatment room (examination, treatment and minor surgery alike) or in the imaging room
const SERVICE_ROOM_OPTIONS = [
    { value: ROOM_TYPES.GENERAL_TREATMENT, label: "Phòng khám – điều trị" },
    { value: ROOM_TYPES.XRAY, label: "Phòng chụp chiếu" },
];
// Services saved before as "no room needed" or "minor surgery room" are shown (and saved) as a treatment room
const serviceRoomType = (roomType) => (roomType === ROOM_TYPES.XRAY ? ROOM_TYPES.XRAY : ROOM_TYPES.GENERAL_TREATMENT);
const EMPTY_SERVICE_FORM = { code: "", name: "", price: "", durationMinutes: "", recallIntervalMonths: "", roomType: ROOM_TYPES.GENERAL_TREATMENT, description: "", hasVariants: false, ...EMPTY_IMAGING, website: EMPTY_WEBSITE };
const SLUG_PATTERN = /^[a-z0-9]+(-[a-z0-9]+)*$/;

// Imaging settings count only for an X-ray room service with a device
const isImagingService = (form) => form.roomType === ROOM_TYPES.XRAY && Boolean(form.imagingModality);

// Letters, digits and "-" / "_"; the backend stores the code in upper case.
const CODE_PATTERN = /^[A-Za-z0-9_-]+$/;

const priceFormatter = new Intl.NumberFormat("vi-VN");

// Keeps only digits, without leading zeros, at most maxDigits long.
const toDigits = (value, maxDigits) => value.replace(/\D/g, "").replace(/^0+(?=\d)/, "").slice(0, maxDigits);

// Price is kept as digits ("18000000") and shown with dots ("18.000.000") while typing.
const formatPriceInput = (digits) => (digits === "" ? "" : priceFormatter.format(Number(digits)));

const toNumberOrNull = (digits) => (digits === "" ? null : Number(digits));

// hasTypes: the price then comes from the cheapest type, so it is not asked for.
const validateService = (form, hasTypes) => {
    const errors = {};
    if (isRequiredEmpty(form.code)) errors.code = requiredMessage("mã dịch vụ");
    else if (!CODE_PATTERN.test(form.code.trim())) errors.code = "Mã chỉ gồm chữ, số, dấu - hoặc _.";
    if (isRequiredEmpty(form.name)) errors.name = requiredMessage("tên dịch vụ");
    if (isImagingService(form)) {
        if (!form.imagingAreaMode) errors.imagingAreaMode = "Chọn cách chọn vùng.";
        else if (form.imagingAreaMode === IMAGING_AREA_MODES.FIXED && isRequiredEmpty(form.imagingDefaultArea)) errors.imagingDefaultArea = requiredMessage("vùng mặc định");
        else if (form.imagingAreaMode === IMAGING_AREA_MODES.SIDES && !splitAreaOptions(form.imagingAreaOptions).length) errors.imagingAreaOptions = "Nhập ít nhất một vùng.";
        else if (form.imagingAreaMode === IMAGING_AREA_MODES.TEETH && !form.imagingJaws.length) errors.imagingAreaMode = "Chọn ít nhất một hàm.";
    }
    if (!hasTypes && form.price === "") errors.price = requiredMessage("giá tham khảo");
    if (form.durationMinutes !== "" && Number(form.durationMinutes) === 0) errors.durationMinutes = "Thời gian phải lớn hơn 0.";
    else if (Number(form.durationMinutes) > 480) errors.durationMinutes = "Thời gian tối đa 480 phút.";
    const slug = form.website.slug.trim();
    if (form.website.show && !slug) errors.websiteSlug = requiredMessage("đường dẫn");
    else if (slug && !SLUG_PATTERN.test(slug)) errors.websiteSlug = "Đường dẫn chỉ gồm chữ thường a-z, số và dấu -.";
    if ([...form.website.benefits, ...form.website.steps].some((item) => !item.title.trim())) errors.websiteContent = "Mỗi lợi ích và mỗi bước cần có tiêu đề.";
    const recall = Number(form.recallIntervalMonths);
    if (form.recallIntervalMonths !== "" && (recall < SERVICE_LIMITS.RECALL_MIN || recall > SERVICE_LIMITS.RECALL_MAX)) {
        errors.recallIntervalMonths = `Chu kỳ tái khám từ ${SERVICE_LIMITS.RECALL_MIN} đến ${SERVICE_LIMITS.RECALL_MAX} tháng.`;
    }
    return errors;
};

const normalize = (value) => value.trim().toLowerCase();

// Imaging settings as they are sent: empty unless an X-ray room service with a device.
// TEETH keeps its jaws as the options (both jaws = none, the default); SIDES its choices.
const toImagingRequest = (form) => {
    if (!isImagingService(form)) return { imagingModality: "", imagingAreaMode: "", imagingDefaultArea: "", imagingAreaOptions: "" };
    const options =
        form.imagingAreaMode === IMAGING_AREA_MODES.SIDES
            ? splitAreaOptions(form.imagingAreaOptions).join(AREA_OPTION_SEPARATOR)
            : form.imagingAreaMode === IMAGING_AREA_MODES.TEETH && form.imagingJaws.length === 1
              ? form.imagingJaws[0]
              : "";
    return { imagingModality: form.imagingModality, imagingAreaMode: form.imagingAreaMode, imagingDefaultArea: form.imagingDefaultArea.trim(), imagingAreaOptions: options };
};

// Form values as they are sent and compared: trimmed, numbers as numbers.
const toServiceRequest = (form, hasTypes) => ({
    code: form.code.trim().toUpperCase(),
    name: form.name.trim(),
    price: hasTypes ? null : Number(form.price),
    durationMinutes: toNumberOrNull(form.durationMinutes),
    recallIntervalMonths: toNumberOrNull(form.recallIntervalMonths),
    roomType: form.roomType,
    description: form.description.trim(),
    hasVariants: form.hasVariants,
    ...toImagingRequest(form),
    website: {
        show: form.website.show,
        slug: form.website.slug.trim(),
        order: form.website.order,
        imageUrl: form.website.imageUrl.trim(),
        details: form.website.details.trim(),
        benefits: form.website.benefits.map((benefit) => ({ icon: benefit.icon, title: benefit.title.trim(), description: benefit.description.trim() })),
        steps: form.website.steps.map((step) => ({ icon: step.icon, title: step.title.trim() })),
    },
});

// basePrice: the service's own price (shown only when it has no types).
const toServiceForm = (service) => ({
    code: service.code,
    name: service.name,
    price: String(service.basePrice),
    durationMinutes: service.durationMinutes ? String(service.durationMinutes) : "",
    recallIntervalMonths: service.recallIntervalMonths ? String(service.recallIntervalMonths) : "",
    roomType: serviceRoomType(service.roomType),
    description: service.description ?? "",
    hasVariants: service.hasVariants,
    imagingModality: service.imagingModality ?? "",
    imagingAreaMode: service.imagingAreaMode ?? "",
    imagingDefaultArea: service.imagingDefaultArea ?? "",
    imagingAreaOptions: service.imagingAreaMode === IMAGING_AREA_MODES.SIDES ? (service.imagingAreaOptions ?? "") : "",
    imagingJaws: service.imagingAreaMode === IMAGING_AREA_MODES.TEETH && splitAreaOptions(service.imagingAreaOptions).length ? splitAreaOptions(service.imagingAreaOptions) : ALL_JAWS,
    website: service.website ?? EMPTY_WEBSITE,
});

// Placeholder of the price field when the price comes from the types, e.g. "Từ 150.000 ₫ (theo loại rẻ nhất)".
const derivedPriceText = (price) =>
    price === null ? "Theo loại rẻ nhất" : `Từ ${priceFormatter.format(price)} ₫ (theo loại rẻ nhất)`;

// "Thêm dịch vụ" (service = null) or "Cập nhật dịch vụ" popup. onSaved(message) runs after a successful save.
// Types can be added together with a new service; an existing service manages its types in ServiceTypesPopup.
const ServiceFormPopup = ({ service, onClose, onSaved }) => {
    const editing = Boolean(service);
    const [form, setForm] = useState(() => (editing ? toServiceForm(service) : EMPTY_SERVICE_FORM));
    // Types added with a new service, saved together with it: [{ key, name, price, durationMinutes, description }].
    const [types, setTypes] = useState([]);
    // null = closed; { type: null } = add; { type } = edit a draft type.
    const [typeEditor, setTypeEditor] = useState(null);
    const [errors, setErrors] = useState({});
    const [saving, setSaving] = useState(false);
    const nextTypeKey = useRef(1);

    // A new service starts with the next free code (DV009…); the manager can still change it.
    useEffect(() => {
        if (editing) return undefined;
        let active = true;
        getNextServiceCode().then((code) => {
            if (active) setForm((current) => (current.code ? current : { ...current, code }));
        });
        return () => {
            active = false;
        };
    }, [editing]);

    // Only active types count: a service whose types are all off is booked as itself, with its own price
    const hasTypes = editing ? service.activeTypeNames.length > 0 : types.length > 0;
    const derivedPrice = editing ? service.price : hasTypes ? Math.min(...types.map((type) => type.price)) : null;

    const setField = (name, value) => {
        setForm((current) => ({ ...current, [name]: value }));
        setErrors((current) => ({ ...current, [name]: undefined }));
    };

    const fieldProps = (name) => ({
        id: `service-form-${name}`,
        name,
        "aria-invalid": Boolean(errors[name]),
        "aria-describedby": errors[name] ? `service-form-${name}-error` : undefined,
    });

    // Submit of the "Thêm / Sửa loại dịch vụ" popup in draft mode; returns field errors to keep it open.
    const saveDraftType = (request) => {
        const editingKey = typeEditor.type?.key;
        if (types.some((type) => type.key !== editingKey && normalize(type.name) === normalize(request.name))) {
            return { name: "Tên loại đã có trong danh sách." };
        }
        setTypes((current) =>
            editingKey
                ? current.map((type) => (type.key === editingKey ? { ...type, ...request } : type))
                : [...current, { key: nextTypeKey.current++, ...request }],
        );
        setErrors((current) => ({ ...current, price: undefined }));
        setTypeEditor(null);
        return undefined;
    };

    const removeType = (key) => setTypes((current) => current.filter((type) => type.key !== key));

    const handleSubmit = async (event) => {
        event.preventDefault();
        const nextErrors = validateService(form, hasTypes);
        setErrors(nextErrors);
        if (Object.keys(nextErrors).length > 0) {
            event.currentTarget.querySelector('[aria-invalid="true"]')?.focus();
            return;
        }

        const request = toServiceRequest(form, hasTypes);
        if (editing && JSON.stringify(request) === JSON.stringify(toServiceRequest(toServiceForm(service), hasTypes))) {
            toast.info("Không có thông tin nào thay đổi.");
            onClose();
            return;
        }

        setSaving(true);
        const response = editing
            ? await updateService(service, request)
            : await createService({
                  ...request,
                  types: types.map((type) => ({ ...type, key: undefined })),
              });
        setSaving(false);
        if (!response.success) {
            setErrors(response.errors ?? {});
            if (!response.errors) toast.error(response.message);
            return;
        }
        onSaved(response.message);
    };

    return (
        <Modal title={editing ? "Cập nhật dịch vụ" : "Thêm dịch vụ"} onClose={onClose} closeDisabled={saving}>
            <form noValidate onSubmit={handleSubmit} className="mt-6 flex flex-col gap-4">
                <div className="grid gap-4 sm:grid-cols-[minmax(0,1fr)_minmax(0,2fr)]">
                    <FormField id="service-form-code" label="Mã dịch vụ" required error={errors.code}>
                        <input
                            {...fieldProps("code")}
                            className="input num uppercase"
                            placeholder="DV009"
                            maxLength={SERVICE_LIMITS.CODE_MAX}
                            value={form.code}
                            onChange={(event) => setField("code", event.target.value)}
                        />
                    </FormField>
                    <FormField id="service-form-name" label="Tên dịch vụ" required error={errors.name}>
                        <input
                            {...fieldProps("name")}
                            className="input"
                            placeholder="Ví dụ: Tẩy trắng răng"
                            maxLength={SERVICE_LIMITS.NAME_MAX}
                            value={form.name}
                            onChange={(event) => setField("name", event.target.value)}
                        />
                    </FormField>
                </div>
                <div className="grid gap-4 sm:grid-cols-2">
                    <FormField id="service-form-price" label="Giá tham khảo" required={!hasTypes} error={errors.price}>
                        {hasTypes ? (
                            <input id="service-form-price" className="input" disabled placeholder={derivedPriceText(derivedPrice)} value="" />
                        ) : (
                            <input
                                {...fieldProps("price")}
                                className="input num"
                                inputMode="numeric"
                                placeholder="Ví dụ: 1.500.000"
                                value={formatPriceInput(form.price)}
                                onChange={(event) => setField("price", toDigits(event.target.value, SERVICE_LIMITS.PRICE_DIGITS_MAX))}
                            />
                        )}
                    </FormField>
                    <FormField id="service-form-durationMinutes" label="Thời gian dự kiến (phút)" error={errors.durationMinutes}>
                        <input
                            {...fieldProps("durationMinutes")}
                            className="input num"
                            inputMode="numeric"
                            placeholder="30"
                            value={form.durationMinutes}
                            onChange={(event) => setField("durationMinutes", toDigits(event.target.value, SERVICE_LIMITS.DURATION_DIGITS_MAX))}
                        />
                    </FormField>
                </div>
                <div className="flex flex-col gap-1">
                    <label className="flex items-center gap-2 text-body-md text-ink">
                        <input
                            {...fieldProps("hasVariants")}
                            type="checkbox"
                            className="size-4 accent-primary"
                            checked={form.hasVariants}
                            onChange={(event) => {
                                setField("hasVariants", event.target.checked);
                                if (!event.target.checked) setTypes([]);
                            }}
                        />
                        Dịch vụ có nhiều loại
                    </label>
                    {errors.hasVariants && (
                        <p id="service-form-hasVariants-error" className="error-text">
                            {errors.hasVariants}
                        </p>
                    )}
                </div>

                <div className="grid gap-4 sm:grid-cols-2">
                    <FormField id="service-form-roomType" label="Loại phòng yêu cầu" error={errors.roomType}>
                        <select
                            {...fieldProps("roomType")}
                            className="input"
                            value={form.roomType}
                            onChange={(event) => setField("roomType", event.target.value)}
                        >
                            {SERVICE_ROOM_OPTIONS.map((option) => (
                                <option key={option.value} value={option.value}>
                                    {option.label}
                                </option>
                            ))}
                        </select>
                    </FormField>
                    <FormField id="service-form-recallIntervalMonths" label="Chu kỳ tái khám (tháng)" error={errors.recallIntervalMonths}>
                        <input
                            {...fieldProps("recallIntervalMonths")}
                            className="input num"
                            inputMode="numeric"
                            placeholder="Không nhắc tái khám"
                            value={form.recallIntervalMonths}
                            onChange={(event) => setField("recallIntervalMonths", toDigits(event.target.value, 2))}
                        />
                    </FormField>
                </div>
                <FormField id="service-form-description" label="Mô tả">
                    <textarea
                        {...fieldProps("description")}
                        className="input"
                        rows={3}
                        placeholder="Ví dụ: Làm trắng men răng, an toàn cho men"
                        maxLength={SERVICE_LIMITS.DESCRIPTION_MAX}
                        value={form.description}
                        onChange={(event) => setField("description", event.target.value)}
                    />
                </FormField>

                {form.roomType === ROOM_TYPES.XRAY && <ImagingServiceFields idPrefix="service-form" form={form} errors={errors} onChange={setField} />}

                {!editing && form.hasVariants && (
                    <section aria-labelledby="service-form-types-title" className="flex flex-col gap-3">
                        <div className="flex items-start justify-between gap-3">
                            <div>
                                <h3 id="service-form-types-title" className="font-heading text-title text-ink">
                                    Các loại dịch vụ
                                </h3>
                            </div>
                            <button
                                type="button"
                                className="btn btn-link h-auto shrink-0 font-semibold"
                                onClick={() => setTypeEditor({ type: null })}
                            >
                                + Thêm loại
                            </button>
                        </div>
                        {types.length > 0 && (
                            <div className="table-wrap">
                                <table className="table">
                                    <thead>
                                        <tr>
                                            <th scope="col">Tên loại dịch vụ</th>
                                            <th scope="col" className="text-right">
                                                Giá tham khảo
                                            </th>
                                            <th scope="col">Thời gian dự kiến</th>
                                            <th scope="col">
                                                <span className="sr-only">Thao tác</span>
                                            </th>
                                        </tr>
                                    </thead>
                                    <tbody>
                                        {types.map((type) => (
                                            <tr key={type.key}>
                                                <td className="font-semibold text-ink">{type.name}</td>
                                                <td className="num whitespace-nowrap text-right text-ink">{priceFormatter.format(type.price)} ₫</td>
                                                <td className="num whitespace-nowrap">{type.durationMinutes ? `${type.durationMinutes} phút` : "—"}</td>
                                                <td>
                                                    <div className="flex items-center justify-end gap-1">
                                                        <button
                                                            type="button"
                                                            className="btn btn-icon size-8 hover:bg-surface-tint"
                                                            aria-label={`Sửa loại ${type.name}`}
                                                            title="Sửa loại"
                                                            onClick={() => setTypeEditor({ type })}
                                                        >
                                                            <Pencil className="size-4" aria-hidden="true" />
                                                        </button>
                                                        <button
                                                            type="button"
                                                            className="btn btn-icon size-8 text-danger hover:bg-danger-soft"
                                                            aria-label={`Xoá loại ${type.name}`}
                                                            title="Xoá loại"
                                                            onClick={() => removeType(type.key)}
                                                        >
                                                            <X className="size-4" aria-hidden="true" />
                                                        </button>
                                                    </div>
                                                </td>
                                            </tr>
                                        ))}
                                    </tbody>
                                </table>
                            </div>
                        )}
                    </section>
                )}

                <div className="modal-actions -mx-6 mt-2 border-t border-border px-6 pt-4">
                    <button type="button" className="btn btn-secondary" disabled={saving} onClick={onClose}>
                        Huỷ
                    </button>
                    <button type="submit" className="btn btn-primary" disabled={saving}>
                        {saving && <span className="btn-spinner" aria-hidden="true" />}
                        {editing ? "Lưu thay đổi" : "Lưu dịch vụ"}
                    </button>
                </div>
            </form>

            {/* Outside the form: the type popup has its own form. */}
            {typeEditor && (
                <ServiceTypeFormPopup
                    key={typeEditor.type?.key ?? "new"}
                    service={{ name: form.name.trim() }}
                    type={typeEditor.type}
                    onClose={() => setTypeEditor(null)}
                    onSubmit={saveDraftType}
                />
            )}
        </Modal>
    );
};

export default ServiceFormPopup;
