import { useId, useState } from "react";
import { X } from "lucide-react";
import Modal from "@/components/ui/Modal";
import SuggestInput from "@/components/ui/SuggestInput";
import useAsync from "@/hooks/useAsync";
import { getActiveIcd10Codes } from "@/services/catalogService";
import { cx } from "@/utils/cx";
import { isValidToothCode } from "@/utils/examination";

// "Thêm chẩn đoán" / "Sửa chẩn đoán". diagnosis: the one being edited, or null.
// recordedTeeth: teeth with findings on the chart; a diagnosis needs at least one of them and only them.
// usedCodes: codes already in the list.
// The codes come from the clinic's ICD-10 list (admin "Mã ICD-10"), searched by code, name or group.
// onSave receives { ...diagnosis, code, name, teeth, note }.
const DiagnosisDialog = ({ diagnosis = null, recordedTeeth = [], usedCodes = [], onSave, onClose }) => {
    const codeId = useId();
    const codeHelpId = useId();
    const toothId = useId();
    const toothErrorId = useId();
    const noteId = useId();
    const [form, setForm] = useState({ code: diagnosis?.code ?? "", teeth: diagnosis?.teeth ?? [], note: diagnosis?.note ?? "" });
    const [toothDraft, setToothDraft] = useState("");
    const [errors, setErrors] = useState({});
    const update = (changes) => setForm((current) => ({ ...current, ...changes }));

    const { loading, value: catalog } = useAsync(getActiveIcd10Codes, []);
    const codes = catalog?.success ? catalog.data : [];
    const options = codes.map((item) => ({ value: item.code, label: item.name, detail: item.groupName }));

    const code = form.code.trim().toUpperCase();
    // A code turned off since the diagnosis was saved keeps its name
    const name = codes.find((item) => item.code === code)?.name ?? (diagnosis && code === diagnosis.code ? diagnosis.name : "");

    const addTooth = (value) => {
        const tooth = Number(String(value).trim());
        if (!isValidToothCode(tooth)) {
            setErrors((current) => ({ ...current, tooth: "Số răng không hợp lệ (11–48 hoặc 51–85)." }));
            return;
        }
        if (!recordedTeeth.includes(tooth)) {
            setErrors((current) => ({ ...current, tooth: `Răng ${tooth} chưa ghi nhận tình trạng. Ghi nhận trên sơ đồ răng trước.` }));
            return;
        }
        if (!form.teeth.includes(String(tooth))) update({ teeth: [...form.teeth, String(tooth)].sort((a, b) => Number(a) - Number(b)) });
        setToothDraft("");
        setErrors((current) => ({ ...current, tooth: null }));
    };

    const handleSubmit = (event) => {
        event.preventDefault();
        let codeError = null;
        if (!code) codeError = "Nhập mã ICD-10.";
        else if (!name) codeError = "Không có mã này trong danh mục ICD-10 của phòng khám.";
        else if (code !== diagnosis?.code && usedCodes.includes(code)) codeError = `Chẩn đoán ${code} đã có trong danh sách.`;
        const unrecorded = form.teeth.filter((tooth) => !recordedTeeth.includes(Number(tooth)));
        let toothError = null;
        if (form.teeth.length === 0) toothError = "Chọn ít nhất một răng liên quan.";
        else if (unrecorded.length) toothError = `Răng ${unrecorded.join(", ")} chưa ghi nhận tình trạng. Bỏ răng này hoặc ghi nhận trên sơ đồ răng trước.`;
        setErrors((current) => ({ ...current, code: codeError, tooth: toothError }));
        if (codeError || toothError) return;
        onSave({ ...diagnosis, code, name, teeth: form.teeth, note: form.note.trim() });
    };

    return (
        <Modal title={diagnosis ? "Sửa chẩn đoán" : "Thêm chẩn đoán"} onClose={onClose}>
            <form noValidate onSubmit={handleSubmit} className="mt-5 flex flex-col gap-4">
                <div className="field">
                    <label htmlFor={codeId} className="label">
                        Mã ICD-10 <span className="text-danger-solid">*</span>
                    </label>
                    <SuggestInput
                        id={codeId}
                        options={options}
                        placeholder={loading ? "Đang tải danh mục ICD-10…" : "Gõ mã hoặc tên bệnh, ví dụ: K02.1 hoặc sâu ngà"}
                        value={form.code}
                        aria-invalid={errors.code ? true : undefined}
                        aria-describedby={codeHelpId}
                        onChange={(next) => {
                            update({ code: next });
                            if (errors.code) setErrors((current) => ({ ...current, code: null }));
                        }}
                    />
                    <p id={codeHelpId} className={cx("text-caption", errors.code ? "error-text" : "text-muted")}>
                        {errors.code ?? (name ? (
                            <>
                                <b className="font-semibold text-ink">{code}</b> · {name}
                            </>
                        ) : (
                            catalog && !catalog.success ? "Không tải được danh mục ICD-10, vui lòng thử lại." : "Gõ mã hoặc tên bệnh rồi chọn trong danh mục ICD-10 của phòng khám"
                        ))}
                    </p>
                </div>

                <div className="field">
                    <label htmlFor={toothId} className="label">
                        Răng liên quan <span className="text-danger-solid">*</span>
                    </label>
                    {form.teeth.length > 0 && (
                        <ul className="flex flex-wrap gap-1.5">
                            {form.teeth.map((tooth) => (
                                <li key={tooth} className="num flex items-center gap-1 rounded-md bg-primary-soft py-0.5 pr-1 pl-2 text-caption font-semibold text-primary">
                                    {tooth}
                                    <button
                                        type="button"
                                        className="grid size-4 cursor-pointer place-items-center rounded outline-none hover:bg-primary/10 focus-visible:shadow-focus"
                                        aria-label={`Bỏ răng ${tooth}`}
                                        onClick={() => update({ teeth: form.teeth.filter((item) => item !== tooth) })}
                                    >
                                        <X className="size-3" aria-hidden="true" />
                                    </button>
                                </li>
                            ))}
                        </ul>
                    )}
                    <div className="flex gap-2">
                        <input
                            id={toothId}
                            className="input min-w-0 flex-1"
                            inputMode="numeric"
                            placeholder="Nhập số răng rồi Enter, ví dụ: 36"
                            value={toothDraft}
                            aria-invalid={errors.tooth ? true : undefined}
                            aria-describedby={errors.tooth ? toothErrorId : undefined}
                            onChange={(event) => setToothDraft(event.target.value)}
                            onKeyDown={(event) => {
                                if (event.key !== "Enter") return;
                                event.preventDefault();
                                if (toothDraft.trim()) addTooth(toothDraft);
                            }}
                        />
                        <button type="button" className="btn btn-secondary shrink-0" disabled={!toothDraft.trim()} onClick={() => addTooth(toothDraft)}>
                            Thêm răng
                        </button>
                    </div>
                    {errors.tooth && (
                        <p id={toothErrorId} className="error-text">
                            {errors.tooth}
                        </p>
                    )}
                    {recordedTeeth.length > 0 && (
                        <div className="flex flex-wrap items-center gap-1.5 text-caption text-muted">
                            Răng đã ghi nhận tình trạng:
                            {recordedTeeth.map((tooth) => (
                                <button
                                    key={tooth}
                                    type="button"
                                    aria-pressed={form.teeth.includes(String(tooth))}
                                    className="num cursor-pointer rounded-full border border-primary bg-primary-soft px-2 py-0.5 font-semibold text-primary outline-none focus-visible:shadow-focus aria-pressed:opacity-50"
                                    onClick={() => addTooth(tooth)}
                                >
                                    {tooth}
                                </button>
                            ))}
                        </div>
                    )}
                </div>

                <div className="field">
                    <label htmlFor={noteId} className="label">
                        Mô tả chi tiết
                    </label>
                    <textarea maxLength={1000}
                        id={noteId}
                        className="input"
                        placeholder="Ví dụ: Sâu ngà răng 36, 37 mặt nhai, ê buốt khi uống lạnh."
                        value={form.note}
                        onChange={(event) => update({ note: event.target.value })}
                    />
                </div>

                <div className="modal-actions -mx-6 mt-2 border-t border-border px-6 pt-4">
                    <button type="button" className="btn btn-secondary" onClick={onClose}>
                        Huỷ
                    </button>
                    <button type="submit" className="btn btn-primary">
                        {diagnosis ? "Lưu thay đổi" : "Thêm chẩn đoán"}
                    </button>
                </div>
            </form>
        </Modal>
    );
};

export default DiagnosisDialog;
