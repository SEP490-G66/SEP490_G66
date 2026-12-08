<<<<<<< HEAD
import { useEffect, useId, useState } from "react";
=======
import { useId, useState } from "react";
import { ChevronDown, ChevronUp, Trash2 } from "lucide-react";
>>>>>>> main
import Modal from "@/components/ui/Modal";
import useAsync from "@/hooks/useAsync";
import { getImagingServices } from "@/services/examinationService";
import { cx } from "@/utils/cx";
<<<<<<< HEAD
import { formatCurrency } from "@/utils/format";
import { getImagingServices } from "@/services/examinationService";

// "Phiếu chỉ định chụp X-quang". subtitle: "Nguyễn Văn A · sinh 1998 · BS. Trần Minh Khoa".
// defaultArea: prefilled from the selected tooth ("Răng 36"). The services are the X-ray / CT price list
// (GET api/imaging-requests/services). onSubmit receives { types (service ids), area, purpose, needPrint }.
const XrayRequestDialog = ({ subtitle, defaultArea = "", busy = false, onSubmit, onClose }) => {
    const [services, setServices] = useState(null);
    useEffect(() => {
        let active = true;
        getImagingServices().then((response) => active && setServices(response.success ? response.data : []));
        return () => {
            active = false;
        };
    }, []);
    const XRAY_TYPES = (services ?? []).map((service) => service.id);
    const serviceOf = (id) => services?.find((service) => service.id === id);
    const areaId = useId();
    const purposeId = useId();
    const typesErrorId = useId();
    const areaErrorId = useId();
    const [form, setForm] = useState({ types: [], area: defaultArea, purpose: "", needPrint: false });
=======
import { ADULT_CHART } from "@/utils/examination";
import { formatCurrency, formatDate } from "@/utils/format";
import { IMAGING_AREA_MODES, JAWS } from "@/utils/imagingRequest";
import { GENDER_LABELS } from "@/utils/messages";
import ToothIcon from "./ToothIcon";

const JAW_ROWS = [
    { jaw: JAWS.UPPER, label: "Hàm trên", halves: ADULT_CHART.upper },
    { jaw: JAWS.LOWER, label: "Hàm dưới", halves: ADULT_CHART.lower },
];

const initials = (name = "") =>
    name
        .trim()
        .split(/\s+/)
        .filter(Boolean)
        .slice(-2)
        .map((word) => word[0].toUpperCase())
        .join("");

// "Vùng / răng" written on the order: the service's own area, the sides picked, then the teeth ("Răng 46, 47").
const targetOf = (service, detail) =>
    [
        service.defaultArea,
        ...detail.regions,
        detail.teeth.length ? `Răng ${[...detail.teeth].sort((a, b) => a - b).join(", ")}` : null,
    ]
        .filter(Boolean)
        .join(" · ");

const emptyDetail = (service, defaultTooth) => ({
    teeth: service.areaMode === IMAGING_AREA_MODES.TEETH && defaultTooth && toothShown(service, defaultTooth) ? [defaultTooth] : [],
    regions: [],
    note: "",
    imageCount: 1,
});

// TEETH services list the jaws shown (UPPER / LOWER); none = both
const jawsOf = (service) => (service.areaOptions?.length ? service.areaOptions : [JAWS.UPPER, JAWS.LOWER]);
const toothShown = (service, tooth) => {
    const upper = ADULT_CHART.upper.flat().includes(tooth);
    const lower = ADULT_CHART.lower.flat().includes(tooth);
    return (upper && jawsOf(service).includes(JAWS.UPPER)) || (lower && jawsOf(service).includes(JAWS.LOWER));
};

// Dental chart of a TEETH service: only the jaws the service covers.
const TeethChart = ({ service, teeth, disabled, onToggle, onClear, onDone }) => (
    <div className="flex flex-col gap-1.5 rounded-lg border border-primary bg-surface-tint px-3 py-2">
        <div className="flex items-center gap-2">
            <span className="text-body-sm font-semibold text-ink">Sơ đồ răng</span>
            <span className="flex-1 text-caption text-muted">{teeth.length} răng đã chọn</span>
            <button type="button" className="btn btn-link h-auto text-caption" disabled={disabled} onClick={onClear}>
                Bỏ chọn
            </button>
            <button type="button" className="btn btn-primary h-7 px-3 text-caption" onClick={onDone}>
                Xác nhận
            </button>
        </div>
        {JAW_ROWS.filter((row) => jawsOf(service).includes(row.jaw)).map((row, rowIndex) => (
            <div key={row.jaw} className="flex flex-col gap-1.5">
                <div className="flex items-center justify-between text-caption leading-none text-muted">
                    <span className={cx("font-semibold text-ink", rowIndex > 0 && "invisible")}>Phải</span>
                    <span>{row.label}</span>
                    <span className={cx("font-semibold text-ink", rowIndex > 0 && "invisible")}>Trái</span>
                </div>
                <div className="flex w-full items-center gap-1 overflow-x-auto">
                    {row.halves.map((half, index) => (
                        <div key={half[0]} className="contents">
                            {index === 1 && <span aria-hidden="true" className="h-10 w-px shrink-0 self-center bg-border-strong" />}
                            <div className={cx("flex min-w-0 flex-1 gap-px", index === 0 ? "justify-end" : "justify-start")}>
                                {half.map((tooth) => {
                                    const on = teeth.includes(tooth);
                                    return (
                                        <button
                                            key={tooth}
                                            type="button"
                                            aria-pressed={on}
                                            aria-label={`Răng ${tooth}`}
                                            disabled={disabled}
                                            className={cx(
                                                "num grid min-w-[18px] max-w-[40px] flex-1 justify-items-center gap-0.5 rounded px-0.5 py-0.5 text-[10px] leading-none font-semibold transition-colors",
                                                on ? "bg-primary-soft text-primary" : "text-muted hover:bg-primary-soft/60",
                                            )}
                                            onClick={() => onToggle(tooth)}
                                        >
                                            {row.jaw === JAWS.LOWER && <ToothIcon tone={on ? "selected" : "default"} />}
                                            {tooth}
                                            {row.jaw === JAWS.UPPER && <ToothIcon upper tone={on ? "selected" : "default"} />}
                                        </button>
                                    );
                                })}
                            </div>
                        </div>
                    ))}
                </div>
            </div>
        ))}
    </div>
);

// One ordered service: its area (by the service's area mode) and the doctor's request.
const OrderItem = ({ index, service, detail, open, busy, error, onOpen, onChange, onRemove }) => {
    const noteId = useId();
    const countId = useId();
    const errorId = useId();
    const toggle = (key, value) =>
        onChange({ [key]: detail[key].includes(value) ? detail[key].filter((item) => item !== value) : [...detail[key], value] });

    let area;
    if (service.areaMode === IMAGING_AREA_MODES.TEETH) {
        area = (
            <>
                <button
                    type="button"
                    className="input flex border-primary h-auto min-h-10 flex-wrap items-center gap-1.5 text-left"
                    aria-expanded={open}
                    aria-describedby={error ? errorId : undefined}
                    disabled={busy}
                    onClick={onOpen}
                >
                    {service.defaultArea && <span className="badge badge-neutral">{service.defaultArea}</span>}
                    {[...detail.teeth]
                        .sort((a, b) => a - b)
                        .map((tooth) => (
                            <span key={tooth} className="badge badge-info">
                                Răng {tooth}
                            </span>
                        ))}
                    {!service.defaultArea && !detail.teeth.length && <span className="text-placeholder">Chọn răng cần chụp</span>}
                    <span className="flex-1" />
                    {open ? <ChevronUp className="size-4 text-muted" aria-hidden="true" /> : <ChevronDown className="size-4 text-muted" aria-hidden="true" />}
                </button>
                {open && (
                    <TeethChart
                        service={service}
                        teeth={detail.teeth}
                        disabled={busy}
                        onToggle={(tooth) => toggle("teeth", tooth)}
                        onClear={() => onChange({ teeth: [] })}
                        onDone={onOpen}
                    />
                )}
            </>
        );
    } else if (service.areaMode === IMAGING_AREA_MODES.SIDES) {
        area = (
            <div className="flex flex-wrap gap-2">
                {service.defaultArea && <span className="badge badge-neutral self-center">{service.defaultArea}</span>}
                {service.areaOptions.map((option) => {
                    const on = detail.regions.includes(option);
                    return (
                        <button
                            key={option}
                            type="button"
                            aria-pressed={on}
                            disabled={busy}
                            className={cx("btn h-9 px-3", on ? "btn-primary" : "btn-secondary border-primary")}
                            onClick={() => toggle("regions", option)}
                        >
                            {option}
                        </button>
                    );
                })}
            </div>
        );
    } else {
        area = <div className="input flex border-primary h-auto min-h-10 items-center bg-surface-tint text-ink">{service.defaultArea}</div>;
    }

    return (
        <div className="overflow-hidden rounded-lg border border-primary">
            <div className="flex items-center gap-3 bg-surface-tint px-4 py-3">
                <span className="num badge badge-info">{String(index + 1).padStart(2, "0")}</span>
                <span className="flex-1 font-semibold text-primary">{service.serviceName}</span>
                <span className="num font-semibold whitespace-nowrap text-ink">{formatCurrency(service.referencePrice)}</span>
                <button
                    type="button"
                    className="btn btn-icon size-8 text-muted hover:bg-danger-soft hover:text-danger"
                    aria-label={`Bỏ dịch vụ ${service.serviceName}`}
                    disabled={busy}
                    onClick={onRemove}
                >
                    <Trash2 className="size-4" aria-hidden="true" />
                </button>
            </div>
            <div className="flex flex-col gap-3 p-4">
                <div className="field">
                    <span className="label">
                        Vùng / răng <span className="text-danger-solid">*</span>
                    </span>
                    {area}
                    {error && (
                        <p id={errorId} className="error-text">
                            {error}
                        </p>
                    )}
                </div>
                <div className="field max-w-40">
                    <label htmlFor={countId} className="label">
                        Số ảnh <span className="text-danger-solid">*</span>
                    </label>
                    <input
                        id={countId}
                        type="number"
                        min={1}
                        max={10}
                        className="input border-primary"
                        value={detail.imageCount}
                        disabled={busy}
                        onChange={(event) => onChange({ imageCount: Math.min(10, Math.max(1, Number(event.target.value) || 1)) })}
                    />
                </div>
                <div className="field">
                    <label htmlFor={noteId} className="label">
                        Yêu cầu chụp
                    </label>
                    <textarea
                        id={noteId}
                        className="input border-primary"
                        rows={2}
                        placeholder="Nhập mục đích hoặc yêu cầu chụp nếu có..."
                        value={detail.note}
                        disabled={busy}
                        onChange={(event) => onChange({ note: event.target.value })}
                    />
                </div>
            </div>
        </div>
    );
};

// "Phiếu chỉ định chụp X-quang": one or more imaging services (from the database, GET api/imaging-requests/services),
// each with its own area and request, and the total of their prices.
// patient: { code, name, gender, birthdate, age }; doctorName: the ordering doctor; defaultTooth: the tooth selected on
// the exam chart, put on a dental-chart service when it is added.
// onSubmit receives { items: [{ code, area, note, imageCount }], needPrint }.
const XrayRequestDialog = ({ patient = {}, doctorName, defaultTooth = null, busy = false, onSubmit, onClose }) => {
    const { value: servicesResult } = useAsync(getImagingServices, []);
    const services = servicesResult?.success ? servicesResult.data : [];
    const [selected, setSelected] = useState([]);
    const [details, setDetails] = useState({});
    const [opened, setOpened] = useState(null);
    const [needPrint, setNeedPrint] = useState(false);
>>>>>>> main
    const [errors, setErrors] = useState({});

    const chosen = selected.map((code) => services.find((service) => service.serviceCode === code)).filter(Boolean);
    const total = chosen.reduce((sum, service) => sum + Number(service.referencePrice), 0);
    const detailOf = (service) => details[service.serviceCode] ?? emptyDetail(service, defaultTooth);

    const toggleService = (service) => {
        const code = service.serviceCode;
        if (selected.includes(code)) {
            setSelected(selected.filter((item) => item !== code));
            if (opened === code) setOpened(null);
        } else {
            setSelected([...selected, code]);
            if (!details[code]) setDetails((current) => ({ ...current, [code]: emptyDetail(service, defaultTooth) }));
        }
        setErrors({});
    };

    const changeDetail = (service, changes) => {
        setDetails((current) => ({ ...current, [service.serviceCode]: { ...detailOf(service), ...changes } }));
        setErrors((current) => ({ ...current, [service.serviceCode]: null }));
    };

    const handleSubmit = (event) => {
        event.preventDefault();
        if (!chosen.length) {
            setErrors({ services: "Chọn ít nhất một loại chụp." });
            return;
        }
        const nextErrors = {};
        for (const service of chosen) {
            if (!targetOf(service, detailOf(service))) {
                nextErrors[service.serviceCode] = service.areaMode === IMAGING_AREA_MODES.TEETH ? "Chọn răng cần chụp." : "Chọn vùng cần chụp.";
            }
        }
        setErrors(nextErrors);
        if (Object.keys(nextErrors).length) return;
        onSubmit({
            items: chosen.map((service) => ({
                code: service.serviceCode,
                area: targetOf(service, detailOf(service)),
                note: detailOf(service).note.trim(),
                imageCount: detailOf(service).imageCount,
            })),
            needPrint,
        });
    };

    const subtitle = [patient.code, GENDER_LABELS[patient.gender], patient.age != null && `${patient.age} tuổi`].filter(Boolean).join(" · ");

    return (
<<<<<<< HEAD
        <Modal title="Phiếu chỉ định chụp X-quang" description={subtitle} size="lg" onClose={onClose} closeDisabled={busy}>
            <form noValidate onSubmit={handleSubmit} className="mt-5 flex flex-col gap-4">
                <fieldset aria-describedby={errors.types ? typesErrorId : undefined}>
                    <legend className="label mb-2">
                        Loại chụp <span className="text-danger-solid">*</span>
                    </legend>
                    {services == null && <p className="text-body-sm text-muted">Đang tải bảng giá chụp…</p>}
                    {services?.length === 0 && <p className="text-body-sm text-muted">Chưa có dịch vụ chụp nào đang mở.</p>}
=======
        <Modal title="Phiếu chỉ định chụp X-quang" description="Lập yêu cầu chẩn đoán hình ảnh" size="lg" onClose={onClose} closeDisabled={busy}>
            <form noValidate onSubmit={handleSubmit} className="mt-5 flex flex-col gap-5">
                <section className="rounded-lg border border-primary bg-surface-tint p-4">
                    <div className="flex items-center gap-3">
                        <span aria-hidden="true" className="grid size-12 shrink-0 place-items-center rounded-full bg-primary-soft font-semibold text-primary">
                            {initials(patient.name)}
                        </span>
                        <div className="min-w-0 flex-1">
                            <p className="text-caption text-muted">Bệnh nhân</p>
                            <p className="font-heading text-title text-ink">{patient.name}</p>
                            {subtitle && <p className="text-caption text-muted">{subtitle}</p>}
                        </div>
                        <span className="badge badge-success">Đang khám</span>
                    </div>
                    <div className="mt-3 grid grid-cols-2 gap-4 border-t border-border pt-3 text-body-sm">
                        <div>
                            <p className="text-caption text-muted">Ngày sinh</p>
                            <p className="font-semibold text-ink">{patient.birthdate ? formatDate(patient.birthdate) : "—"}</p>
                        </div>
                        <div>
                            <p className="text-caption text-muted">Bác sĩ chỉ định</p>
                            <p className="font-semibold text-ink">{doctorName ? `BS. ${doctorName.replace(/^BS\.\s*/i, "")}` : "—"}</p>
                        </div>
                    </div>
                </section>

                <fieldset>
                    <div className="mb-2 flex items-center justify-between">
                        <legend className="label">
                            Loại chụp <span className="text-danger-solid">*</span>
                        </legend>
                        <span className="text-caption text-muted">{services.length} dịch vụ</span>
                    </div>
>>>>>>> main
                    <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
                        {services.map((service) => {
                            const checked = selected.includes(service.serviceCode);
                            return (
                                <label
                                    key={service.serviceCode}
                                    className={cx(
                                        "flex cursor-pointer items-center gap-2.5 rounded-lg border px-3 py-2.5 text-body-sm transition-colors",
                                        checked ? "border-primary bg-primary-soft text-ink" : "border-primary/40 bg-surface-tint text-ink hover:border-primary hover:bg-surface-muted",
                                    )}
                                >
<<<<<<< HEAD
                                    <input type="checkbox" className="size-4 shrink-0" checked={checked} onChange={() => toggleType(type)} />
                                    <span className="min-w-0 flex-1">{serviceOf(type)?.name}</span>
                                    <span className="num shrink-0 text-muted">{formatCurrency(serviceOf(type)?.price ?? 0)}</span>
=======
                                    <input type="checkbox" className="size-4 shrink-0" checked={checked} disabled={busy} onChange={() => toggleService(service)} />
                                    <span className="flex-1">
                                        <span className={cx("block", checked && "font-medium")}>{service.serviceName}</span>
                                        <span className="num block text-caption text-muted">{formatCurrency(Number(service.referencePrice))}</span>
                                    </span>
>>>>>>> main
                                </label>
                            );
                        })}
                    </div>
                    {servicesResult && !servicesResult.success && <p className="error-text mt-1.5">{servicesResult.message}</p>}
                    {errors.services && <p className="error-text mt-1.5">{errors.services}</p>}
                </fieldset>

                <section className="flex flex-col gap-3">
                    <div className="flex items-center justify-between">
                        <h3 className="label">Chi tiết chỉ định</h3>
                        <span className="text-caption text-primary">{chosen.length} dịch vụ đã chọn</span>
                    </div>
                    {chosen.length ? (
                        chosen.map((service, index) => (
                            <OrderItem
                                key={service.serviceCode}
                                index={index}
                                service={service}
                                detail={detailOf(service)}
                                open={opened === service.serviceCode}
                                busy={busy}
                                error={errors[service.serviceCode]}
                                onOpen={() => setOpened(opened === service.serviceCode ? null : service.serviceCode)}
                                onChange={(changes) => changeDetail(service, changes)}
                                onRemove={() => toggleService(service)}
                            />
                        ))
                    ) : (
                        <p className="rounded-lg border border-dashed border-primary p-6 text-center text-body-sm text-muted">
                            Chọn dịch vụ chụp để nhập chi tiết chỉ định.
                        </p>
                    )}
                </section>

                <label className="flex cursor-pointer items-center gap-2.5 rounded-lg border border-primary bg-surface-tint px-3 py-2.5 text-body-sm text-ink">
                    <input type="checkbox" className="size-4" checked={needPrint} disabled={busy} onChange={(event) => setNeedPrint(event.target.checked)} />
                    Bệnh nhân cần in ảnh
                </label>

                {chosen.length > 0 && (
                    <section className="flex flex-col gap-3 rounded-lg border border-primary p-4">
                        <h3 className="label">Tổng hợp chi phí</h3>
                        {chosen.map((service) => (
                            <div key={service.serviceCode} className="flex items-start gap-3 text-body-sm">
                                <div className="flex-1">
                                    <p className="text-ink">{service.serviceName}</p>
                                    <p className="text-caption text-muted">{targetOf(service, detailOf(service)) || "Chưa chọn vùng"}</p>
                                </div>
                                <span className="num whitespace-nowrap text-ink">{formatCurrency(Number(service.referencePrice))}</span>
                            </div>
                        ))}
                        <div className="flex items-center gap-3 border-t border-border pt-3">
                            <div className="flex-1">
                                <p className="font-semibold text-ink">Tổng chi phí</p>
                                <p className="text-caption text-muted">{chosen.length} dịch vụ</p>
                            </div>
                            <span className="num text-title font-semibold whitespace-nowrap text-primary">{formatCurrency(total)}</span>
                        </div>
                    </section>
                )}

                <div className="modal-actions -mx-6 mt-2 items-center border-t border-border px-6 pt-4">
                    <div className="mr-auto">
                        <p className="text-caption text-muted">{chosen.length} dịch vụ</p>
                        <p className="num font-semibold text-primary">{formatCurrency(total)}</p>
                    </div>
                    <button type="button" className="btn btn-secondary" disabled={busy} onClick={onClose}>
                        Huỷ
                    </button>
                    <button type="submit" className="btn btn-primary" disabled={busy}>
                        {busy && <span className="btn-spinner" aria-hidden="true" />}
                        Gửi chỉ định
                    </button>
                </div>
            </form>
        </Modal>
    );
};

export default XrayRequestDialog;
