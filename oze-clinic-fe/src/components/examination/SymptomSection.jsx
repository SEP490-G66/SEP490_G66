import { useId } from "react";
import ClinicalExamSection from "./ClinicalExamSection";

// Examinations.ClinicalNotes (ExaminationConstants.ClinicalNotesMaxLength)
const SYMPTOMS_MAX = 2000;

// "Triệu chứng" (Figma): what the patient feels and what the doctor notices, in one free text.
// required: an examination starts with asking the patient (not needed in a visit for a planned session); the
// diagnosis and the end of the visit wait for it.
const SymptomSection = ({ value = "", required = false, onChange }) => {
    const id = useId();
    const hintId = useId();
    const missing = required && !value.trim();

    return (
        <ClinicalExamSection title={required ? <span className="label-required">Triệu chứng</span> : "Triệu chứng"}>
            <label htmlFor={id} className="sr-only">
                Triệu chứng{required ? " (bắt buộc)" : ""}
            </label>
            <textarea
                id={id}
                rows={4}
                maxLength={SYMPTOMS_MAX}
                className="input h-auto min-h-24 py-2.5"
                placeholder="Ví dụ: Ê buốt khi ăn nóng / lạnh, đau khi nhai. Ê buốt răng hàm dưới trái khoảng 1 tuần, tăng dần khi ăn đồ lạnh."
                value={value}
                required={required}
                aria-invalid={missing ? true : undefined}
                aria-describedby={missing ? hintId : undefined}
                onChange={(event) => onChange?.(event.target.value)}
            />
            {missing && (
                <p id={hintId} className="mt-1.5 text-caption text-muted">
                    Bắt buộc: hỏi bệnh nhân về triệu chứng trước khi ghi nhận chẩn đoán.
                </p>
            )}
        </ClinicalExamSection>
    );
};

export default SymptomSection;
