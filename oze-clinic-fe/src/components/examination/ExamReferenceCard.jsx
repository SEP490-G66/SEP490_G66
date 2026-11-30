import { useId, useState } from "react";
import { ChevronDown, ChevronRight } from "lucide-react";
import { icdName, surfacesText } from "@/utils/examination";

const Block = ({ label, children }) => (
    <div className="flex flex-col gap-1">
        <p className="text-caption text-muted">{label}</p>
        {children}
    </div>
);

// "Khám & chẩn đoán" of this visit, for reference while treating: the reason, the findings, the tooth conditions and the
// diagnoses, as recorded in step 2 (nothing is typed again here). Closed by default; opens and closes on its title.
// exam: record.exam ({ chiefComplaint, note, entries: [{ tooth, condition, surfaces }], diagnoses: [{ code, teeth, note }] }).
const ExamReferenceCard = ({ exam }) => {
    const [open, setOpen] = useState(false);
    const panelId = useId();
    const Icon = open ? ChevronDown : ChevronRight;
    const diagnoses = exam.diagnoses ?? [];
    const entries = (exam.entries ?? []).filter((entry) => !entry.replaced);
    const summary = diagnoses.length ? diagnoses.map((diagnosis) => diagnosis.code).join(", ") : "Chưa có chẩn đoán";

    return (
        <section className="card-app p-0">
            <button
                type="button"
                aria-expanded={open}
                aria-controls={panelId}
                className="flex w-full cursor-pointer items-center gap-3 px-5 py-3.5 text-left outline-none focus-visible:shadow-focus"
                onClick={() => setOpen(!open)}
            >
                <span className="flex min-w-0 flex-1 flex-wrap items-baseline gap-x-2.5 gap-y-1">
                    <span className="card-title">Khám & chẩn đoán</span>
                    {!open && <span className="num truncate text-caption text-muted">{summary}</span>}
                </span>
                <Icon className="size-5 shrink-0 text-muted" aria-hidden="true" />
            </button>
            {open && (
                <div id={panelId} className="grid gap-4 border-t border-border p-5 text-body-sm sm:grid-cols-2">
                    <Block label="Lý do khám">
                        <p className="text-ink">{exam.chiefComplaint?.trim() || "—"}</p>
                    </Block>
                    <Block label="Triệu chứng & ghi chú khám">
                        <p className="whitespace-pre-line text-ink">{exam.note?.trim() || "—"}</p>
                    </Block>
                    <Block label="Chẩn đoán">
                        {diagnoses.length ? (
                            <ul className="flex flex-col gap-1">
                                {diagnoses.map((diagnosis) => (
                                    <li key={diagnosis.id} className="text-ink">
                                        <span className="num font-semibold">{diagnosis.code}</span> {icdName(diagnosis.code)}
                                        {diagnosis.teeth?.length > 0 && <span className="num text-body"> · Răng {diagnosis.teeth.join(", ")}</span>}
                                    </li>
                                ))}
                            </ul>
                        ) : (
                            <p className="text-muted">Chưa có chẩn đoán.</p>
                        )}
                    </Block>
                    <Block label="Tình trạng răng">
                        {entries.length ? (
                            <ul className="flex flex-col gap-1">
                                {entries.map((entry) => (
                                    <li key={entry.id ?? `${entry.tooth}-${entry.condition}`} className="text-ink">
                                        <span className="num font-semibold">Răng {entry.tooth}</span> · {entry.condition}
                                        <span className="text-body"> ({surfacesText(entry.surfaces)})</span>
                                    </li>
                                ))}
                            </ul>
                        ) : (
                            <p className="text-muted">Chưa ghi nhận.</p>
                        )}
                    </Block>
                </div>
            )}
        </section>
    );
};

export default ExamReferenceCard;
