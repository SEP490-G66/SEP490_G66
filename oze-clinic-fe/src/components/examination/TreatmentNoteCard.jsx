import { useId } from "react";
import { PROCEDURE_LIMITS } from "@/utils/examination";
import ClinicalExamSection from "./ClinicalExamSection";

// "Kết quả điều trị": the clinical result of the session and the patient's condition after it, then the doctor's note
// (what to watch for next time). Saved with the draft. result / note: text; onChange receives the changed field.
const TreatmentNoteCard = ({ result = "", note = "", readOnly = false, onChange }) => {
    const ids = { result: useId(), note: useId() };

    return (
        <ClinicalExamSection title="Kết quả điều trị" bodyClassName="flex flex-col gap-4">
            <div className="field">
                <label htmlFor={ids.result} className="label">
                    Kết quả điều trị
                </label>
                <textarea
                    id={ids.result}
                    className="input min-h-21"
                    maxLength={PROCEDURE_LIMITS.result}
                    placeholder="Ví dụ: Đã trám kín, khớp cắn ổn; bệnh nhân hết ê buốt, không đau sau thủ thuật."
                    value={result}
                    readOnly={readOnly}
                    onChange={(event) => onChange?.({ result: event.target.value })}
                />
            </div>
            <div className="field">
                <label htmlFor={ids.note} className="label">
                    Ghi chú điều trị
                </label>
                <textarea
                    id={ids.note}
                    className="input min-h-21"
                    placeholder="Ví dụ: Theo dõi ê buốt 1 tuần; buổi sau kiểm tra lại vết trám."
                    value={note}
                    readOnly={readOnly}
                    onChange={(event) => onChange?.({ note: event.target.value })}
                />
            </div>
        </ClinicalExamSection>
    );
};

export default TreatmentNoteCard;
