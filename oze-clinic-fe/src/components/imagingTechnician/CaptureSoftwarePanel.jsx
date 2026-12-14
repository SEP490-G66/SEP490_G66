import { useEffect, useState } from "react";
import { Check } from "lucide-react";
import { exportDicomOnConsole, shootOnConsole } from "@/services/imagingTechnicianService";
import { cx } from "@/utils/cx";
import { DICOM_SEX } from "@/utils/imagingRequest";

const STEPS = ["Bệnh nhân", "Chụp", "Xuất DICOM"];
const HISTORY_KEY = "oze-console-patients";
const EMPTY_PATIENT = { pid: "", name: "", dob: "", sex: "" };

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
    const [fault, setFault] = useState(false);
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

    const kindOf = (code) => services.find((service) => service.serviceCode === code);
    const deviceOf = (code) => devices.find((device) => device.supportedModalities?.includes(kindOf(code)?.modality));
    const itemText = (item) => [item.acc, kindOf(item.kind)?.serviceName, item.area].filter(Boolean).join(" · ");
    const device = deviceId || devices[0]?.id || "";
    const kind = entry.kind || services[0]?.serviceCode || "";
    const current = items[itemIndex];

    useEffect(() => () => shot && URL.revokeObjectURL(shot), [shot]);

    const resetShot = () => {
        setShot(null);
        setQualityOk(false);
        setError(null);
    };

    const setPatientField = (key) => (event) => setPatient((value) => ({ ...value, [key]: event.target.value }));

    // A second item with the same Accession No. replaces the first
    const addItem = (list = items) => {
        const acc = entry.acc.trim();
        if (!acc) return list;
        const item = { acc, kind, area: entry.area.trim(), shots: 0 };
        const at = list.findIndex((existing) => existing.acc === acc);
        const next = at >= 0 ? list.map((existing, index) => (index === at ? { ...item, shots: existing.shots } : existing)) : [...list, item];
        setItems(next);
        setEntry({ acc: "", kind, area: "" });
        return next;
    };

    const fill = () => {
        if (!fillFrom) return;
        setPatient({
            pid: fillFrom.patientCode ?? "",
            name: fillFrom.patientName ?? "",
            dob: fillFrom.dateOfBirth ?? "",
            sex: DICOM_SEX[fillFrom.gender] ?? "",
        });
        setItems(fillFrom.orders.map((order) => ({ acc: `IR-${order.id}`, kind: order.serviceCode, area: order.targetArea ?? "", shots: 0 })));
        setEntry({ acc: "", kind, area: "" });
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
        localStorage.setItem(HISTORY_KEY, JSON.stringify([patient, ...history].slice(0, 20)));
        choose(Math.min(itemIndex, list.length - 1), list);
        setStep(2);
    };

    const body = (item) => ({
        patientId: patient.pid.trim(),
        patientName: patient.name.trim(),
        birthDate: patient.dob.trim() || null,
        sex: patient.sex || null,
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
        // "Giả lập máy lỗi": the machine gives no file, as when the technician has to upload the pictures by hand
        if (fault) {
            setError(`Lỗi thiết bị ${device}: không xuất được file DICOM.`);
            return;
        }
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

    const patientReady = patient.pid.trim() && patient.name.trim() && patient.dob.trim() && patient.sex;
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
                                            setPatient(item);
                                            setItems([]);
                                            setMode("new");
                                        }}
                                    >
                                        <span>{[item.pid, item.name, item.dob].join(" · ")}</span>
                                        <span className="text-[#94a3b8]">Chọn</span>
                                    </button>
                                </li>
                            ))
                        ) : (
                            <li className="text-[#94a3b8]">Chưa có bệnh nhân nào.</li>
                        )}
                    </ul>
                )}
                <div className="grid gap-4 sm:grid-cols-3">
                    <div>
                        <label htmlFor="sim-pid" className={label}>
                            Patient ID (mã BN)
                        </label>
                        <input id="sim-pid" className={field} value={patient.pid} onChange={setPatientField("pid")} />
                    </div>
                    <div>
                        <label htmlFor="sim-name" className={label}>
                            Patient Name
                        </label>
                        <input id="sim-name" className={field} value={patient.name} onChange={setPatientField("name")} />
                    </div>
                    <div>
                        <label htmlFor="sim-dob" className={label}>
                            Birth Date
                        </label>
                        <input id="sim-dob" className={field} placeholder="yyyy-mm-dd" value={patient.dob} onChange={setPatientField("dob")} />
                    </div>
                    <div>
                        <label htmlFor="sim-sex" className={label}>
                            Sex
                        </label>
                        <select id="sim-sex" className={field} value={patient.sex} onChange={setPatientField("sex")}>
                            <option value="">–</option>
                            <option>F</option>
                            <option>M</option>
                            <option>O</option>
                        </select>
                    </div>
                </div>
                <div className="flex flex-col gap-3 rounded-lg border border-[#334155] p-3.5">
                    <b className="text-[#e2e8f0]">Mục chụp</b>
                    {/* items-end: the fields stay on one line when a label wraps */}
                    <div className="grid items-end gap-4 sm:grid-cols-3">
                        <div>
                            <label htmlFor="sim-acc" className={label}>
                                Accession No. (mã mục chụp)
                            </label>
                            <input id="sim-acc" className={field} value={entry.acc} onChange={(event) => setEntry({ ...entry, acc: event.target.value })} />
                        </div>
                        <div>
                            <label htmlFor="sim-kind" className={label}>
                                Kiểu chụp
                            </label>
                            <select id="sim-kind" className={field} value={kind} onChange={(event) => setEntry({ ...entry, kind: event.target.value })}>
                                {devices.map((item) => (
                                    <optgroup key={item.id} label={item.name}>
                                        {services
                                            .filter((service) => item.supportedModalities?.includes(service.modality))
                                            .map((service) => (
                                                <option key={service.serviceCode} value={service.serviceCode}>
                                                    {service.serviceName}
                                                </option>
                                            ))}
                                    </optgroup>
                                ))}
                            </select>
                        </div>
                        <div>
                            <label htmlFor="sim-area" className={label}>
                                Body Part / vùng chụp
                            </label>
                            <input id="sim-area" className={field} value={entry.area} onChange={(event) => setEntry({ ...entry, area: event.target.value })} />
                        </div>
                    </div>
                    <div>
                        <button type="button" className={secondary} disabled={!entry.acc.trim()} onClick={() => addItem()}>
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
                <button type="button" className={primary} disabled={!patientReady || !(items.length || entry.acc.trim())} onClick={toShoot}>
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
                    {[patient.pid, patient.name, patient.dob, patient.sex].join(" · ")}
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

            <section aria-label="OZE Imaging Console" className="rounded-xl border border-[#24324d] bg-[#0b1220] text-[#e2e8f0]">
                <div className="flex flex-wrap items-center justify-between gap-3 border-b border-[#24324d] px-6 py-3.5">
                    <h2 className="font-semibold text-[#e2e8f0]">OZE Imaging Console</h2>
                    <div className="flex flex-wrap items-center gap-4">
                        <label className="flex cursor-pointer items-center gap-2 text-caption text-[#94a3b8]">
                            <input type="checkbox" className="size-4 accent-[#0f766e]" checked={fault} onChange={(event) => setFault(event.target.checked)} />
                            Giả lập máy lỗi (chỉ trong demo)
                        </label>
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
