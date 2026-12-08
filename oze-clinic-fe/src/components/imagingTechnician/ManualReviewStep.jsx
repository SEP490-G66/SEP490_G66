import { useEffect, useMemo, useState } from "react";
import { cx } from "@/utils/cx";
import { formatDate } from "@/utils/format";
import { imagingTypeLabel } from "@/utils/imagingRequest";

// Lower case, no accents, đ → d, single spaces
const plain = (value) =>
    (value ?? "").normalize("NFD").replace(/[̀-ͯ]/g, "").replace(/đ/g, "d").replace(/Đ/g, "D").replace(/_/g, " ").toLowerCase().replace(/\s+/g, " ").trim();
const collapse = (value) => (value ?? "").replace(/\s+/g, " ").trim().toLowerCase();
const digits = (value) => ((value ?? "").match(/\d+/g) ?? []).sort().join(",");

// yyyy-mm-dd from "20/05/1995", "1995-05-20" or "20051995"
const toIso = (value) => {
    const text = (value ?? "").trim();
    let match = text.match(/^(\d{4})[-/.](\d{1,2})[-/.](\d{1,2})$/);
    if (match) return `${match[1]}-${match[2].padStart(2, "0")}-${match[3].padStart(2, "0")}`;
    match = text.match(/^(\d{1,2})[-/.](\d{1,2})[-/.](\d{4})$/);
    if (match) return `${match[3]}-${match[2].padStart(2, "0")}-${match[1].padStart(2, "0")}`;
    match = text.match(/^(\d{2})(\d{2})(\d{4})$/);
    return match ? `${match[3]}-${match[2]}-${match[1]}` : "";
};

// "" (not typed yet), ok, warn (name differs only by accents) or bad. Same rules as the backend.
const statusOf = (field, value) => {
    if (!value.trim()) return "";
    switch (field.key) {
        case "patientCode":
            return value.replace(/\s+/g, "").toUpperCase() === field.oze.toUpperCase() ? "ok" : "bad";
        case "birthDate":
            return toIso(value) === field.raw ? "ok" : "bad";
        case "patientName":
            return collapse(value) === collapse(field.oze) ? "ok" : plain(value) === plain(field.oze) ? "warn" : "bad";
        case "service":
            return field.accepted.some((name) => plain(name) === plain(value)) ? "ok" : "bad";
        case "area":
            return digits(field.oze) ? (digits(value) === digits(field.oze) ? "ok" : "bad") : plain(value) === plain(field.oze) ? "ok" : "bad";
        default:
            return "bad";
    }
};

const DOT_CLASS = { ok: "bg-success", warn: "bg-warning", bad: "bg-danger", "": "bg-surface-muted" };

// "Đối chiếu ảnh tải thủ công": the technician types each detail read on the source record (paper, other software,
// the other clinic) and says where the pictures came from; the pictures are linked only when nothing differs.
// patient: { patientCode, patientName, dateOfBirth }; onLink(details) sends them with the pictures.
const ManualReviewStep = ({ patient, order, files, busy, onCancel, onLink }) => {
    const fields = useMemo(
        () =>
            [
                { key: "patientCode", label: "Mã bệnh nhân", oze: patient.patientCode ?? "" },
                { key: "patientName", label: "Họ tên", oze: patient.patientName ?? "" },
                patient.dateOfBirth && { key: "birthDate", label: "Ngày sinh", oze: formatDate(patient.dateOfBirth), raw: patient.dateOfBirth },
                {
                    key: "service",
                    label: "Loại chụp",
                    oze: imagingTypeLabel(order.imagingType),
                    accepted: [imagingTypeLabel(order.imagingType), order.imagingType, order.serviceCode].filter(Boolean),
                },
                order.targetArea && { key: "area", label: "Vùng / răng", oze: order.targetArea },
            ].filter(Boolean),
        [patient, order],
    );
    const [values, setValues] = useState({});
    const [source, setSource] = useState("");
    const [evidence, setEvidence] = useState("");
    const [checked, setChecked] = useState(false);

    // Pictures shown while checking; a .dcm OZE cannot read has none
    const previews = useMemo(() => files.map((file) => (/\.dcm$/i.test(file.name) ? null : URL.createObjectURL(file))), [files]);
    useEffect(() => () => previews.forEach((url) => url && URL.revokeObjectURL(url)), [previews]);

    const statuses = Object.fromEntries(fields.map((field) => [field.key, statusOf(field, values[field.key] ?? "")]));
    const wrong = fields.filter((field) => statuses[field.key] === "bad").map((field) => field.label);
    const warn = fields.filter((field) => statuses[field.key] === "warn").map((field) => field.label);
    const missing = fields.some((field) => !statuses[field.key]) || !source.trim() || !evidence.trim();
    const ready = !missing && !wrong.length;

    const message = wrong.length
        ? ["alert-danger", `Sai lệch: ${wrong.join(", ")}. Kiểm tra lại hồ sơ nguồn hoặc thay ảnh.`]
        : missing
          ? ["alert-warning", "Chưa đủ thông tin và căn cứ xác minh."]
          : warn.length
            ? ["alert-warning", `${warn.join(", ")} khác dấu so với phiếu. Đối chiếu kỹ trước khi xác nhận.`]
            : ["alert-success", "Thông tin KTV nhập phù hợp với phiếu."];

    // Any change asks for the confirmation again
    const edit = (setter) => (event) => {
        setter(event.target.value);
        setChecked(false);
    };

    const link = () =>
        onLink({
            source: source.trim(),
            evidence: evidence.trim(),
            patientCode: values.patientCode ?? "",
            patientName: values.patientName ?? "",
            birthDate: values.birthDate ?? "",
            service: values.service ?? "",
            area: values.area ?? "",
        });

    return (
        <div className="flex flex-col gap-4">
            <div>
                <h3 className="font-heading text-title text-ink">Đối chiếu ảnh tải thủ công</h3>
                <p className="text-caption text-muted">
                    IR-{order.id} · {files.length} ảnh tải thủ công
                </p>
            </div>

            <ul className="grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-4">
                {files.map((file, position) => (
                    <li key={`${file.name}-${file.size}`} className="flex flex-col gap-1">
                        <div className="grid aspect-4/3 place-items-center overflow-hidden rounded-lg bg-black">
                            {previews[position] ? (
                                <img src={previews[position]} alt={file.name} className="size-full object-contain" />
                            ) : (
                                <span className="text-caption text-white/70">Không xem trước được ảnh</span>
                            )}
                        </div>
                        <span className="badge badge-neutral self-start">Tải thủ công</span>
                        <span className="truncate text-caption text-muted">{file.name}</span>
                    </li>
                ))}
            </ul>

            <div className="overflow-x-auto">
                <table className="w-full text-body-sm">
                    <thead>
                        <tr className="border-b border-border text-left text-caption text-muted">
                            <th className="py-2 pr-3 font-semibold">Thông tin</th>
                            <th className="py-2 pr-3 font-semibold">Phiếu OZE</th>
                            <th className="py-2 pr-3 font-semibold">KTV nhập từ nguồn</th>
                            <th className="py-2" aria-label="Kết quả" />
                        </tr>
                    </thead>
                    <tbody>
                        {fields.map((field) => (
                            <tr key={field.key} className="border-t border-border">
                                <td className="py-2 pr-3 font-semibold text-ink">{field.label}</td>
                                <td className="py-2 pr-3 text-ink">{field.oze}</td>
                                <td className="py-2 pr-3">
                                    <input
                                        className="input"
                                        aria-label={`${field.label} KTV nhập từ nguồn`}
                                        value={values[field.key] ?? ""}
                                        disabled={busy}
                                        onChange={edit((value) => setValues((current) => ({ ...current, [field.key]: value })))}
                                    />
                                </td>
                                <td className="py-2">
                                    <span className={cx("block size-3 rounded-full", DOT_CLASS[statuses[field.key]])} aria-hidden="true" />
                                </td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            </div>

            <div className="flex flex-col gap-1.5">
                <label htmlFor="manual-source" className="text-body-sm font-semibold text-ink">
                    Nguồn ảnh / thiết bị chụp
                </label>
                <input id="manual-source" className="input" maxLength={200} value={source} disabled={busy} onChange={edit(setSource)} />
            </div>
            <div className="flex flex-col gap-1.5">
                <label htmlFor="manual-evidence" className="text-body-sm font-semibold text-ink">
                    Căn cứ xác minh
                </label>
                <textarea
                    id="manual-evidence"
                    className="input h-auto min-h-20 py-2"
                    rows={3}
                    maxLength={1000}
                    value={evidence}
                    disabled={busy}
                    onChange={edit(setEvidence)}
                />
            </div>

            <p role="status" className={cx("alert", message[0])}>
                {message[1]}
            </p>

            <label className={cx("flex items-center gap-2.5 text-body-sm text-ink", ready ? "cursor-pointer" : "opacity-60")}>
                <input type="checkbox" className="size-4" checked={checked} disabled={busy || !ready} onChange={(event) => setChecked(event.target.checked)} />
                Đã xác minh đúng bệnh nhân, đúng chỉ định của bác sĩ và chất lượng hình ảnh.
            </label>

            <div className="flex flex-wrap justify-end gap-3 border-t border-border pt-4">
                <button type="button" className="btn btn-secondary" disabled={busy} onClick={onCancel}>
                    Huỷ file, chọn lại
                </button>
                <button type="button" className="btn btn-primary" disabled={busy || !ready || !checked} onClick={link}>
                    {busy && <span className="btn-spinner" aria-hidden="true" />}
                    {files.length > 1 ? `Liên kết ${files.length} ảnh` : "Liên kết vào mục chụp"}
                </button>
            </div>
        </div>
    );
};

export default ManualReviewStep;
