import { useEffect, useState } from "react";
import { Check } from "lucide-react";
import { exportDicomOnConsole, shootOnConsole } from "@/services/imagingTechnicianService";
import { cx } from "@/utils/cx";

const STEPS = ["Bệnh nhân", "Chụp", "Xuất DICOM"];
// Same rules as the backend (ImagingConsoleConstants): the OZE patient code, the request code and the name as letters only
const PID_PATTERN = /^BN\d{6,}$/i;
const ACC_PATTERN = /^IR-\d+$/i;
const NAME_PATTERN = /^[\p{L}\p{M}\s.'-]+$/u;
const MAX = { pid: 16, name: 64, acc: 16, area: 64 };

const patientErrors = ({ pid, name }) => ({
    pid: !pid.trim()
        ? "Nhập Patient ID."
        : pid.trim().length > MAX.pid || !PID_PATTERN.test(pid.trim())
          ? "Patient ID có dạng BN và 6 chữ số, ví dụ BN000283."
          : null,
    name: !name.trim()
        ? "Nhập Patient Name."
        : name.trim().length > MAX.name
          ? `Patient Name tối đa ${MAX.name} ký tự.`
          : !NAME_PATTERN.test(name.trim())
            ? "Patient Name chỉ gồm chữ cái và khoảng trắng."
            : null,
});

const entryErrors = ({ acc, area }) => ({
    acc: !acc.trim()
        ? "Nhập mã mục chụp."
        : acc.trim().length > MAX.acc || !ACC_PATTERN.test(acc.trim())
          ? "Mã mục chụp có dạng IR- và số chỉ định, ví dụ IR-130."
          : null,
    area: area.trim().length > MAX.area ? `Vùng chụp tối đa ${MAX.area} ký tự.` : null,
});

const FieldError = ({ id, text }) =>
    text ? (
        <p id={id} className="mt-1 text-caption text-[#fca5a5]">
            {text}
        </p>
    ) : null;
const HISTORY_KEY = "oze-console-patients";
const EMPTY_PATIENT = { pid: "", name: "" };

const field =
    "h-11 w-full rounded-lg border border-[#334155] bg-[#111a2e] px-3.5 text-[#e2e8f0] placeholder:text-[#64748b] focus:border-[#0f766e] focus:outline-none";
const label = "mb-1.5 block text-body-sm font-semibold text-[#e2e8f0]";
const primary = "btn border-[#0f766e] bg-[#0f766e] text-white hover:bg-[#115e59] disabled:border-[#334155] disabled:bg-[#334155] disabled:text-[#94a3b8]";
const secondary = "btn border border-[#334155] bg-transparent text-[#e2e8f0] hover:border-[#0f766e] disabled:opacity-50";

const readHistory = () => {
    try {
        return JSON.parse(localStorage.getItem(HISTORY_KEY) || "[]");
    } catch {
        return [];
    }
};

// "Phần mềm máy chụp": the capture software of the X-ray machine, simulated next to OZE on "Chụp chiếu". The technician
// types the patient and the exam items (Accession No. = IR-{id}) as on a real machine, shoots, and exports each picture
// as a DICOM file; the file is handed to OZE (onExported) to upload on "Tải file DICOM".
// devices: [{ id, name, supportedModalities }]; services: [{ serviceCode, serviceName, modality }];
// fillFrom: the patient chosen in OZE with its received requests, for "Điền theo bệnh nhân đang chọn ở OZE".
const CaptureSoftwarePanel = ({ devices, services, fillFrom, onExported, onBackToOze }) => {
    const [step, setStep] = useState(1);
    const [deviceId, setDeviceId] = useState("");
    const [mode, setMode] = useState("new");
    const [patient, setPatient] = useState(EMPTY_PATIENT);
    const [entry, setEntry] = useState({ acc: "", kind: "", area: "" });
    // [{ acc, kind, area, shots }]
    const [items, setItems] = useState([]);
    const [itemIndex, setItemIndex] = useState(0);
    const [shot, setShot] = useState(null);
    const [qualityOk, setQualityOk] = useState(false);
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState(null);
    // Files exported for the current item list: [{ name, text, file }]
    const [outputs, setOutputs] = useState([]);
    // Errors of an empty field show once the technician tried to go on; a wrong format shows as soon as it is typed
    const [triedPatient, setTriedPatient] = useState(false);
    const [triedEntry, setTriedEntry] = useState(false);

    const kindOf = (code) => services.find((service) => service.serviceCode === code);
    const deviceOf = (code) => devices.find((device) => device.supportedModalities?.includes(kindOf(code)?.modality));
    const itemText = (item) => [item.acc, kindOf(item.kind)?.serviceName, item.area].filter(Boolean).join(" · ");
    const device = deviceId || devices[0]?.id || "";
    // Only the kinds the chosen machine can shoot: a 2D machine lists the 2D kinds, a 3D machine the 3D ones
    const deviceServices = services.filter((service) =>
        devices.find((item) => item.id === device)?.supportedModalities?.includes(service.modality),
    );
    const kind = deviceServices.some((service) => service.serviceCode === entry.kind) ? entry.kind : deviceServices[0]?.serviceCode || "";
    const current = items[itemIndex];

    useEffect(() => () => shot && URL.revokeObjectURL(shot), [shot]);

    const resetShot = () => {
        setShot(null);
        setQualityOk(false);
        setError(null);
    };

    const setPatientField = (key) => (event) => setPatient((value) => ({ ...value, [key]: event.target.value }));

    const pErrors = patientErrors(patient);
    const eErrors = entryErrors(entry);
    const shown = (text, value, tried) => (text && (tried || value.trim()) ? text : null);
    const entryValid = !eErrors.acc && !eErrors.area;

    // A second item with the same Accession No. replaces the first
    const addItem = (list = items) => {
        const acc = entry.acc.trim().toUpperCase();
        if (!acc || !entryValid) return list;
        const item = { acc, kind, area: entry.area.trim(), shots: 0 };
        const at = list.findIndex((existing) => existing.acc === acc);
        const next = at >= 0 ? list.map((existing, index) => (index === at ? { ...item, shots: existing.shots } : existing)) : [...list, item];
        setItems(next);
        setEntry({ acc: "", kind, area: "" });
        setTriedEntry(false);
        return next;
    };

    const tryAddItem = () => {
        setTriedEntry(true);
        if (entryValid) addItem();
    };

    // An item half typed must be right too; with no item at all the item fields are asked for
    const tryShoot = () => {
        setTriedPatient(true);
        const typing = entry.acc.trim() || entry.area.trim();
        if (typing || !items.length) setTriedEntry(true);
        if (pErrors.pid || pErrors.name || ((typing || !items.length) && !entryValid)) return;
        toShoot();
    };

    const fill = () => {
        if (!fillFrom) return;
        setPatient({
            pid: fillFrom.patientCode ?? "",
            name: fillFrom.patientName ?? "",
        });
        const [first, ...rest] = fillFrom.orders.map((order) => ({ acc: `IR-${order.id}`, kind: order.serviceCode, area: order.targetArea ?? "", shots: 0 }));
        // The first order goes in the item fields (Mã mục chụp, Kiểu chụp, Vùng chụp), the others in the list below
        setItems(rest);
        setEntry(first ? { acc: first.acc, kind: first.kind, area: first.area } : { acc: "", kind, area: "" });
        // Show the machine that shoots that kind, so the kind list has it
        const found = first && deviceOf(first.kind);
        if (found) setDeviceId(found.id);
        setMode("new");
        // The items are new: no shot or exported file of the earlier items stays on screen
        setItemIndex(0);
        setOutputs([]);
        resetShot();
    };

    const choose = (index, list = items) => {
        setItemIndex(index);
        const found = deviceOf(list[index]?.kind);
        if (found) setDeviceId(found.id);
        resetShot();
    };

    const toShoot = () => {
        const list = addItem();
        if (!list.length) return;
        const history = readHistory().filter((item) => item.pid !== patient.pid);
        localStorage.setItem(HISTORY_KEY, JSON.stringify([{ pid: patient.pid.trim().toUpperCase(), name: patient.name.trim() }, ...history].slice(0, 20)));
        choose(Math.min(itemIndex, list.length - 1), list);
        setStep(2);
    };

    const body = (item) => ({
        patientId: patient.pid.trim().toUpperCase(),
        patientName: patient.name.trim(),
        accessionNumber: item.acc,
        serviceCode: item.kind,
        modality: kindOf(item.kind)?.modality,
        area: item.area || null,
        deviceId: device,
        sequenceNumber: item.shots + 1,
    });

    const shoot = async () => {
        resetShot();
        setBusy(true);
        const response = await shootOnConsole(body(current));
        setBusy(false);
        if (!response.success) {
            setError(response.message);
            return;
        }
        setShot(URL.createObjectURL(response.data.blob));
    };

    const exportFile = async () => {
        setError(null);
        setBusy(true);
        const response = await exportDicomOnConsole(body(current));
        setBusy(false);
        if (!response.success) {
            setError(response.message);
            return;
        }
        const name = response.data.name || `${current.acc}_${patient.pid.trim()}_${current.shots + 1}.dcm`;
        const file = new File([response.data.blob], name, { type: "application/dicom" });
        onExported(file, patient.pid.trim(), current.acc);
        setItems(items.map((item, index) => (index === itemIndex ? { ...item, shots: item.shots + 1 } : item)));
        setOutputs([{ name, text: itemText(current), file }, ...outputs]);
    };

    // Saves an exported file on this computer, to upload it later on "Tải file DICOM"
    const download = (file) => {
        const url = URL.createObjectURL(file);
        const link = document.createElement("a");
        link.href = url;
        link.download = file.name;
        link.click();
        URL.revokeObjectURL(url);
    };

    const newCase = () => {
        setPatient(EMPTY_PATIENT);
        setItems([]);
        setItemIndex(0);
        setOutputs([]);
        resetShot();
        setStep(1);
    };

    const exported = outputs.length > 0 && current && outputs[0].text === itemText(current);

    const renderPatient = () => (
        <>
            <div className="flex flex-wrap items-center justify-between gap-3 px-6 pt-5">
                <h3 className="text-title font-semibold text-[#e2e8f0]">Bệnh nhân</h3>
                <div className="flex gap-1.5" role="group" aria-label="Cách nhập bệnh nhân">
                    {[
                        ["new", "Nhập"],
                        ["old", "Chọn BN đã chụp"],
                    ].map(([key, text]) => (
                        <button
                            key={key}
                            type="button"
                            aria-pressed={mode === key}
                            onClick={() => setMode(key)}
                            className={cx(
                                "h-9 rounded-md border px-3.5 text-body-sm",
                                mode === key ? "border-[#0f766e] bg-[#0f2a2a] font-semibold text-[#5eead4]" : "border-[#334155] text-[#94a3b8]",
                            )}
                        >
                            {text}
                        </button>
                    ))}
                </div>
            </div>
            <div className="flex flex-col gap-4 px-6 py-4">
                {mode === "old" && (
                    <ul className="flex flex-col gap-1.5">
                        {readHistory().length ? (
                            readHistory().map((item) => (
                                <li key={item.pid}>
                                    <button
                                        type="button"
                                        className="flex w-full justify-between gap-2 rounded-lg border border-[#334155] px-3 py-2.5 text-left hover:border-[#0f766e]"
                                        onClick={() => {
                                            setPatient({ pid: item.pid, name: item.name });
                                            setItems([]);
                                            setMode("new");
                                        }}
                                    >
                                        <span>{[item.pid, item.name].join(" · ")}</span>
                                        <span className="text-[#94a3b8]">Chọn</span>
                                    </button>
                                </li>
                            ))
                        ) : (
                            <li className="text-[#94a3b8]">Chưa có bệnh nhân nào.</li>
                        )}
                    </ul>
                )}
                <div className="grid gap-4 sm:grid-cols-2">
                    <div>
                        <label htmlFor="sim-pid" className={label}>
                            Patient ID (mã BN)
                        </label>
                        <input
                            id="sim-pid"
                            className={field}
                            maxLength={MAX.pid}
                            value={patient.pid}
                            aria-invalid={Boolean(shown(pErrors.pid, patient.pid, triedPatient))}
                            aria-describedby="sim-pid-error"
                            onChange={setPatientField("pid")}
                        />
                        <FieldError id="sim-pid-error" text={shown(pErrors.pid, patient.pid, triedPatient)} />
                    </div>
                    <div>
                        <label htmlFor="sim-name" className={label}>
                            Patient Name
                        </label>
                        <input
                            id="sim-name"
                            className={field}
                            maxLength={MAX.name}
                            value={patient.name}
                            aria-invalid={Boolean(shown(pErrors.name, patient.name, triedPatient))}
                            aria-describedby="sim-name-error"
                            onChange={setPatientField("name")}
                        />
                        <FieldError id="sim-name-error" text={shown(pErrors.name, patient.name, triedPatient)} />
                    </div>
                </div>
                <div className="flex flex-col gap-3 rounded-lg border border-[#334155] p-3.5">
                    <b className="text-[#e2e8f0]">Mục chụp</b>
                    {/* items-end: the fields stay on one line when a label wraps */}
                    <div className="grid items-start gap-4 sm:grid-cols-3">
                        <div>
                            <label htmlFor="sim-acc" className={label}>
                                Mã mục chụp
                            </label>
                            <input
                                id="sim-acc"
                                className={field}
                                maxLength={MAX.acc}
                                value={entry.acc}
                                aria-invalid={Boolean(shown(eErrors.acc, entry.acc, triedEntry))}
                                aria-describedby="sim-acc-error"
                                onChange={(event) => setEntry({ ...entry, acc: event.target.value })}
                            />
                            <FieldError id="sim-acc-error" text={shown(eErrors.acc, entry.acc, triedEntry)} />
                        </div>
                        <div>
                            <label htmlFor="sim-kind" className={label}>
                                Kiểu chụp
                            </label>
                            <select id="sim-kind" className={field} value={kind} onChange={(event) => setEntry({ ...entry, kind: event.target.value })}>
                                {deviceServices.map((service) => (
                                    <option key={service.serviceCode} value={service.serviceCode}>
                                        {service.serviceName}
                                    </option>
                                ))}
                            </select>
                        </div>
                        <div>
                            <label htmlFor="sim-area" className={label}>
                                Vùng chụp
                            </label>
                            <input
                                id="sim-area"
                                className={field}
                                maxLength={MAX.area}
                                value={entry.area}
                                aria-invalid={Boolean(eErrors.area)}
                                aria-describedby="sim-area-error"
                                onChange={(event) => setEntry({ ...entry, area: event.target.value })}
                            />
                            <FieldError id="sim-area-error" text={eErrors.area} />
                        </div>
                    </div>
                    <div>
                        <button type="button" className={secondary} onClick={tryAddItem}>
                            Thêm mục
                        </button>
                    </div>
                    {items.length > 0 && (
                        <ul className="flex flex-col gap-1.5">
                            {items.map((item, index) => (
                                <li key={item.acc} className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-[#334155] px-3 py-2">
                                    <span>{itemText(item)}</span>
                                    <span className="text-[#94a3b8]">{deviceOf(item.kind)?.name}</span>
                                    <button
                                        type="button"
                                        className={cx(secondary, "h-8")}
                                        onClick={() => setItems(items.filter((_, position) => position !== index))}
                                    >
                                        Xoá
                                    </button>
                                </li>
                            ))}
                        </ul>
                    )}
                </div>
            </div>
            <div className="flex flex-wrap justify-between gap-3 border-t border-[#24324d] px-6 py-3.5">
                <button type="button" className={secondary} disabled={!fillFrom} onClick={fill}>
                    Điền theo bệnh nhân đang chọn ở OZE
                </button>
                <button type="button" className={primary} onClick={tryShoot}>
                    Tiếp: Chụp
                </button>
            </div>
        </>
    );

    const renderShoot = () => (
        <>
            <div className="flex flex-wrap items-center justify-between gap-3 px-6 pt-5">
                <h3 className="text-title font-semibold text-[#e2e8f0]">Chụp</h3>
                <span className="rounded-lg border border-[#0f766e] bg-[#111a2e] px-3.5 py-2 font-semibold">
                    {[patient.pid, patient.name].join(" · ")}
                </span>
            </div>
            <div className="flex flex-col gap-4 px-6 py-4">
                <div>
                    <label htmlFor="sim-item" className={label}>
                        Mục chụp
                    </label>
                    <select id="sim-item" className={field} value={itemIndex} onChange={(event) => choose(Number(event.target.value))}>
                        {items.map((item, index) => (
                            <option key={item.acc} value={index}>
                                {itemText(item)}
                            </option>
                        ))}
                    </select>
                </div>
                <div className="grid gap-4 sm:grid-cols-3">
                    {[
                        ["sim-kv", "kV", "70"],
                        ["sim-ma", "mA", "10"],
                        ["sim-sec", "Thời gian (s)", "14"],
                    ].map(([id, text, value]) => (
                        <div key={id}>
                            <label htmlFor={id} className={label}>
                                {text}
                            </label>
                            <input id={id} className={field} defaultValue={value} />
                        </div>
                    ))}
                </div>
                <div className="grid min-h-80 place-items-center overflow-hidden rounded-lg bg-black text-[#94a3b8]">
                    {shot ? <img src={shot} alt={`Ảnh chụp ${current?.acc}`} className="max-h-[460px] w-full object-contain" /> : <em>Chưa có ảnh</em>}
                </div>
                {shot && (
                    <label className="flex cursor-pointer items-center gap-2.5 rounded-lg border border-[#334155] px-3.5 py-3">
                        <input
                            type="checkbox"
                            className="size-4 accent-[#0f766e]"
                            checked={qualityOk}
                            onChange={(event) => setQualityOk(event.target.checked)}
                        />
                        Ảnh đạt chất lượng kỹ thuật.
                    </label>
                )}
                {error && (
                    <p role="alert" className="font-semibold text-[#fca5a5]">
                        {error}
                    </p>
                )}
            </div>
            <div className="flex flex-wrap justify-between gap-3 border-t border-[#24324d] px-6 py-3.5">
                <button type="button" className={secondary} onClick={() => setStep(1)}>
                    Quay lại
                </button>
                <div className="flex gap-3">
                    <button type="button" className={secondary} disabled={busy} onClick={shoot}>
                        {busy && <span className="btn-spinner" aria-hidden="true" />}
                        Chụp
                    </button>
                    <button
                        type="button"
                        className={primary}
                        disabled={!shot || !qualityOk}
                        onClick={() => {
                            setError(null);
                            setStep(3);
                        }}
                    >
                        Tiếp: Xuất DICOM
                    </button>
                </div>
            </div>
        </>
    );

    const renderExport = () => (
        <>
            <div className="px-6 pt-5">
                <h3 className="text-title font-semibold text-[#e2e8f0]">Xuất DICOM</h3>
            </div>
            <div className="flex flex-col gap-3 px-6 py-4">
                {outputs.map((output) => (
                    <div
                        key={output.name}
                        className="flex flex-wrap items-center justify-between gap-2.5 rounded-lg border border-[#0f766e] bg-[#111a2e] px-3.5 py-3 font-semibold text-[#5eead4]"
                    >
                        <span>
                            {output.name} · {output.text}
                        </span>
                        <button type="button" className={secondary} onClick={() => download(output.file)}>
                            Tải về máy
                        </button>
                    </div>
                ))}
                {error && (
                    <p role="alert" className="font-semibold text-[#fca5a5]">
                        {error}
                    </p>
                )}
            </div>
            <div className="flex flex-wrap justify-between gap-3 border-t border-[#24324d] px-6 py-3.5">
                <button type="button" className={secondary} onClick={() => setStep(2)}>
                    Quay lại
                </button>
                <div className="flex flex-wrap gap-3">
                    {exported ? (
                        <>
                            <button
                                type="button"
                                className={secondary}
                                onClick={() => {
                                    resetShot();
                                    setStep(2);
                                }}
                            >
                                Chụp ảnh tiếp
                            </button>
                            <button type="button" className={secondary} onClick={newCase}>
                                Ca mới
                            </button>
                        </>
                    ) : (
                        <button type="button" className={primary} disabled={busy} onClick={exportFile}>
                            {busy && <span className="btn-spinner" aria-hidden="true" />}
                            Xuất file .dcm
                        </button>
                    )}
                    {(exported || error) && (
                        <button type="button" className={primary} onClick={onBackToOze}>
                            Về OZE Clinic
                        </button>
                    )}
                </div>
            </div>
        </>
    );

    return (
        <div className="flex flex-col gap-4">
            <ol aria-label="Các bước trên máy chụp" className="flex flex-wrap gap-1.5">
                {STEPS.map((text, index) => {
                    const number = index + 1;
                    const on = number === step;
                    const done = number < step;
                    return (
                        <li
                            key={text}
                            aria-current={on ? "step" : undefined}
                            className={cx(
                                "flex items-center gap-2 rounded-full border bg-[#111a2e] py-1.5 pr-4 pl-1.5 text-body-sm",
                                on
                                    ? "border-[#0f766e] font-semibold text-[#5eead4]"
                                    : done
                                      ? "border-[#24324d] text-[#86efac]"
                                      : "border-[#24324d] text-[#94a3b8]",
                            )}
                        >
                            <span
                                className={cx(
                                    "grid size-6 place-items-center rounded-full text-caption font-bold",
                                    on ? "bg-[#0f766e] text-white" : done ? "bg-[#14532d] text-[#86efac]" : "bg-[#1e293b]",
                                )}
                            >
                                {done ? <Check className="size-3.5" aria-hidden="true" /> : number}
                            </span>
                            {text}
                        </li>
                    );
                })}
            </ol>

            <section aria-label="OZE Imaging" className="rounded-xl border border-[#24324d] bg-[#0b1220] text-[#e2e8f0]">
                <div className="flex flex-wrap items-center justify-between gap-3 border-b border-[#24324d] px-6 py-3.5">
                    <h2 className="font-semibold text-[#e2e8f0]">OZE Imaging</h2>
                    <div className="flex flex-wrap items-center gap-4">
                        <select
                            aria-label="Máy chụp"
                            className={cx(field, "w-auto min-w-64 font-bold")}
                            value={device}
                            onChange={(event) => setDeviceId(event.target.value)}
                        >
                            {devices.map((item) => (
                                <option key={item.id} value={item.id}>
                                    {item.id} · {item.name}
                                </option>
                            ))}
                        </select>
                    </div>
                </div>
                {step === 1 && renderPatient()}
                {step === 2 && renderShoot()}
                {step === 3 && renderExport()}
            </section>
        </div>
    );
};

export default CaptureSoftwarePanel;
