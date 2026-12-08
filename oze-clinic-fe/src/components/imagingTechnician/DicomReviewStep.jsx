import { useState } from "react";
import { cx } from "@/utils/cx";
import { formatDate } from "@/utils/format";
import { DICOM_ERRORS, DICOM_FIELD_LABELS, DICOM_SEX_LABELS, imagingTypeLabel } from "@/utils/imagingRequest";

const MARKS = { ok: "✓ Khớp", bad: "✗ Lệch" };
const MARK_CLASS = { ok: "text-success", warn: "text-warning", bad: "text-danger" };
const markOf = (check) => (check.status === "warn" ? (check.field === "patientName" ? "! Khác dấu" : "! Thiếu") : MARKS[check.status]);

// A value as the technician reads it: dates dd/mm/yyyy, sex in words, the service by its name
const shown = (check, side, order) => {
    const value = side === "file" ? check.fileValue : check.ozeValue;
    if (!value) return "Không có dữ liệu";
    if (check.field === "birthDate") return formatDate(value) || value;
    if (check.field === "sex") return DICOM_SEX_LABELS[value] ?? value;
    if (check.field === "service" && side === "file" && order && value.toUpperCase() === order.serviceCode?.toUpperCase()) return imagingTypeLabel(order.imagingType);
    return value;
};

const chipLabel = (item) =>
    item.state === "ok" ? "✓ đã nhận" : item.state === "drop" ? "đã bỏ" : item.info.error === DICOM_ERRORS.MISMATCH ? "✗ lệch" : "chưa xem";

// "Đối chiếu": the files uploaded together, one at a time. A file that matches its request can be accepted into the
// store (Kho ảnh); a file that differs can only be dropped.
// items: [{ file, info (inspect answer), state: "" | "ok" | "drop" }]; orderOf(requestId) → the queue order.
const DicomReviewStep = ({ items, index, orderOf, busy, onSelect, onAccept, onDrop }) => {
    const [checked, setChecked] = useState(false);
    const item = items[index];
    const order = orderOf(item.info.requestId);
    const checks = item.info.checks ?? [];
    const bad = item.info.error === DICOM_ERRORS.MISMATCH || checks.some((check) => check.status === "bad");
    const warn = checks.some((check) => check.status === "warn");
    const accepted = items.filter((entry) => entry.state === "ok").length;
    const target = order ? `IR-${order.id} · ${imagingTypeLabel(order.imagingType)}` : item.info.accession;

    const message =
        item.state === "ok"
            ? ["alert-success", "Ảnh này đã nhận vào kho ảnh."]
            : item.state === "drop"
              ? ["alert-warning", "Ảnh này đã bỏ, không nhận vào kho."]
              : bad
                ? ["alert-danger", `File lệch so với IR-${item.info.requestId}, không nhận vào kho được. Bỏ file này.`]
                : warn
                  ? ["alert-warning", "Có trường cần kiểm tra lại (khác dấu hoặc file không có dữ liệu). Đối chiếu kỹ trước khi xác nhận."]
                  : ["alert-success", `File khớp IR-${item.info.requestId}.`];

    const select = (next) => {
        setChecked(false);
        onSelect(next);
    };

    return (
        <div className="flex flex-col gap-4">
            <div>
                <h3 className="font-heading text-title text-ink">{items.length > 1 ? `Đối chiếu ảnh ${index + 1}/${items.length}` : "Đối chiếu file với mục chụp"}</h3>
                <p className="num text-caption text-muted">
                    {accepted}/{items.length} ảnh đã nhận vào kho
                </p>
            </div>

            {items.length > 1 && (
                <div className="flex flex-wrap gap-2" role="group" aria-label="Các file đã tải lên">
                    {items.map((entry, position) => (
                        <button
                            key={`${entry.file.name}-${position}`}
                            type="button"
                            aria-pressed={position === index}
                            className={cx("btn h-8 px-3 text-caption", position === index ? "btn-primary" : "btn-secondary")}
                            onClick={() => select(position)}
                        >
                            Ảnh {position + 1} · {entry.info.accession} · {chipLabel(entry)}
                        </button>
                    ))}
                </div>
            )}

            <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_minmax(0,320px)]">
                <div className="overflow-x-auto">
                    <table className="w-full text-body-sm">
                        <thead>
                            <tr className="border-b border-border text-left text-caption text-muted">
                                <th className="py-2 pr-3 font-semibold">Thông tin</th>
                                <th className="py-2 pr-3 font-semibold">Trên phiếu OZE</th>
                                <th className="py-2 pr-3 font-semibold">Trong file DICOM</th>
                                <th className="py-2" aria-label="Kết quả" />
                            </tr>
                        </thead>
                        <tbody>
                            <tr>
                                <td colSpan={4} className="py-2 font-semibold text-ink">
                                    File {index + 1}: {item.file.name} → {target}
                                </td>
                            </tr>
                            {checks.map((check) => (
                                <tr key={check.field} className="border-t border-border">
                                    <td className="py-2 pr-3 font-semibold text-ink">{DICOM_FIELD_LABELS[check.field] ?? check.field}</td>
                                    <td className="py-2 pr-3 text-ink">{shown(check, "oze", order)}</td>
                                    <td className="py-2 pr-3 text-ink">{shown(check, "file", order)}</td>
                                    <td className={cx("py-2 font-semibold whitespace-nowrap", MARK_CLASS[check.status])}>{markOf(check)}</td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </div>
                <figure className="flex flex-col gap-2">
                    <div className="grid min-h-48 place-items-center overflow-hidden rounded-lg bg-black">
                        {item.info.previewDataUrl ? (
                            <img src={item.info.previewDataUrl} alt={`Ảnh trong ${item.file.name}`} className="max-h-80 w-full object-contain" />
                        ) : (
                            <span className="text-caption text-white/70">Không xem trước được ảnh</span>
                        )}
                    </div>
                    <figcaption className="text-caption text-muted">
                        <span className="block font-semibold text-ink">→ {target}</span>
                        <span className="block">{item.file.name}</span>
                        {item.info.sopInstanceUid && <span className="num block">SOP UID …{item.info.sopInstanceUid.slice(-8)}</span>}
                    </figcaption>
                </figure>
            </div>

            <p role="status" className={cx("alert", message[0])}>
                {message[1]}
            </p>

            {!item.state && !bad && (
                <label className="flex cursor-pointer items-center gap-2.5 text-body-sm text-ink">
                    <input type="checkbox" className="size-4" checked={checked} disabled={busy} onChange={(event) => setChecked(event.target.checked)} />
                    Đã kiểm tra, file đúng bệnh nhân và đúng mục chụp này.
                </label>
            )}

            {!item.state && (
                <div className="flex flex-wrap justify-end gap-3 border-t border-border pt-4">
                    <button type="button" className="btn btn-secondary" disabled={busy} onClick={() => { setChecked(false); onDrop(); }}>
                        Bỏ file
                    </button>
                    {!bad && (
                        <button type="button" className="btn btn-primary" disabled={busy || !checked} onClick={() => { setChecked(false); onAccept(); }}>
                            {busy && <span className="btn-spinner" aria-hidden="true" />}
                            Chấp nhận vào kho
                        </button>
                    )}
                </div>
            )}
        </div>
    );
};

export default DicomReviewStep;
