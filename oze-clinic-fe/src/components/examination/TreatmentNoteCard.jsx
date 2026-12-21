import { useId } from "react";
import ClinicalExamSection from "./ClinicalExamSection";

// "Ghi chú điều trị": the doctor's note on the session (what was done, what to watch for next time). Saved with the
// draft. note: text; onChange receives { note }.
const TreatmentNoteCard = ({ note = "", readOnly = false, onChange }) => {
    const id = useId();

    return (
        <ClinicalExamSection title="Ghi chú điều trị">
            <label htmlFor={id} className="sr-only">
                Ghi chú điều trị
            </label>
            <textarea maxLength={2000}
                id={id}
                className="input min-h-28"
                placeholder="Ví dụ: Đã trám kín, bệnh nhân hết ê buốt; theo dõi 1 tuần, buổi sau kiểm tra lại vết trám."
                value={note}
                readOnly={readOnly}
                onChange={(event) => onChange?.({ note: event.target.value })}
            />
        </ClinicalExamSection>
    );
};

export default TreatmentNoteCard;
