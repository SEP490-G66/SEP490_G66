import { useState } from "react";
import { MANUAL_IMAGE_EXTENSIONS, imagingTypeLabel } from "@/utils/imagingRequest";

const remaining = (order) => Math.max(0, order.requiredImageCount - order.images.length);
const extensionOf = (name) => name.slice(name.lastIndexOf(".")).toLowerCase();

// "Tải ảnh thủ công": when the capture software failed or gave no DICOM file OZE can read. The pictures go to one
// received request of the patient, chosen here. A .dcm OZE can read is sent back to "Tải file DICOM" (splitDicom;
// onDicomOnly(count) when nothing is left to upload by hand).
// orders: received requests of the patient; onUpload({ orderId, files }) opens the check of the pictures.
const ManualUploadStep = ({ orders, initialOrderId, splitDicom, onDicomOnly, onBack, onUpload }) => {
    const open = orders.filter((order) => remaining(order) > 0);
    const [orderId, setOrderId] = useState(initialOrderId && open.some((order) => order.id === initialOrderId) ? initialOrderId : open[0]?.id);
    const [files, setFiles] = useState([]);
    const [errors, setErrors] = useState([]);
    const [reading, setReading] = useState(false);

    const order = open.find((item) => item.id === orderId);
    const left = order ? remaining(order) : 0;
    const over = files.length > left;

    const choose = async (event) => {
        const chosen = [...event.target.files];
        event.target.value = "";
        if (!chosen.length) return;
        const next = [];
        const problems = [];
        for (const file of chosen) {
            if (!MANUAL_IMAGE_EXTENSIONS.includes(extensionOf(file.name))) problems.push(`"${file.name}" không phải ảnh JPG/PNG hoặc file .dcm.`);
            else if ([...files, ...next].some((item) => item.name === file.name && item.size === file.size))
                problems.push(`"${file.name}" đã có trong danh sách.`);
            else next.push(file);
        }

        // A DICOM file OZE can read is checked field by field from the file: nothing to type
        let keep = next;
        const dicoms = next.filter((file) => extensionOf(file.name) === ".dcm");
        if (dicoms.length) {
            setReading(true);
            const { readable, messages } = await splitDicom(dicoms);
            setReading(false);
            keep = next.filter((file) => !readable.includes(file));
            problems.push(...messages);
            if (readable.length && !files.length && !keep.length) {
                onDicomOnly(readable.length);
                return;
            }
            if (readable.length) problems.push(`${readable.length} file DICOM đọc được đã chuyển sang mục Tải file DICOM.`);
        }

        setFiles([...files, ...keep]);
        setErrors(problems);
    };

    const remove = (position) => {
        setFiles(files.filter((_, index) => index !== position));
        setErrors([]);
    };

    const shownErrors = [...errors, ...(over && order ? [`Mục IR-${order.id} chỉ còn thiếu ${left} ảnh, đang chọn ${files.length} ảnh. Bỏ bớt ảnh.`] : [])];

    return (
        <div className="flex flex-col gap-4">
            <div>
                <h3 className="font-heading text-title text-ink">Tải ảnh thủ công cho {order ? `IR-${order.id}` : ""}</h3>
                <p className="text-caption text-muted">Dùng khi máy chụp lỗi hoặc không có file DICOM đọc được.</p>
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
                <div className="flex flex-col gap-1.5">
                    <label htmlFor="manual-order" className="text-body-sm font-semibold text-ink">
                        Ảnh này thuộc chỉ định
                    </label>
                    <select id="manual-order" className="input" value={orderId ?? ""} onChange={(event) => setOrderId(Number(event.target.value))}>
                        {open.map((item) => (
                            <option key={item.id} value={item.id}>
                                {[`IR-${item.id}`, imagingTypeLabel(item.imagingType), item.targetArea, `còn thiếu ${remaining(item)} ảnh`]
                                    .filter(Boolean)
                                    .join(" · ")}
                            </option>
                        ))}
                    </select>
                </div>
            </div>

            <div className="flex flex-col items-center gap-2 rounded-lg border border-dashed border-primary px-4 py-6 text-center">
                <b className="text-ink">
                    {files.length ? `Đã chọn ${files.length} ảnh` : "Chưa chọn ảnh"}
                    {order && ` · IR-${order.id} còn thiếu ${left} ảnh`}
                </b>
                <span className="text-caption text-muted">Nhận ảnh JPG, PNG hoặc file .dcm</span>
                <label className="btn btn-secondary cursor-pointer">
                    {reading && <span className="btn-spinner" aria-hidden="true" />}
                    Chọn ảnh
                    <input type="file" accept="image/jpeg,image/png,.dcm" multiple hidden disabled={reading} onChange={choose} />
                </label>
            </div>

            {files.length > 0 && (
                <ul className="flex flex-col gap-2">
                    {files.map((file, position) => (
                        <li
                            key={`${file.name}-${file.size}`}
                            className="flex flex-wrap items-center gap-3 rounded-lg border border-border px-4 py-2.5 text-body-sm"
                        >
                            <span className="min-w-0 flex-1 truncate text-ink">{file.name}</span>
                            <button type="button" className="btn btn-link h-auto text-caption" onClick={() => remove(position)}>
                                Bỏ
                            </button>
                        </li>
                    ))}
                </ul>
            )}

            {shownErrors.length > 0 && (
                <div role="alert" className="alert alert-danger flex flex-col gap-1">
                    {shownErrors.map((error) => (
                        <span key={error}>{error}</span>
                    ))}
                </div>
            )}

            <div className="flex flex-wrap justify-between gap-3 border-t border-border pt-4">
                <button type="button" className="btn btn-secondary" onClick={onBack}>
                    Quay lại
                </button>
                <button
                    type="button"
                    className="btn btn-primary"
                    disabled={!order || !files.length || over || reading}
                    onClick={() => onUpload({ orderId: order.id, files })}
                >
                    Tải lên
                </button>
            </div>
        </div>
    );
};

export default ManualUploadStep;
