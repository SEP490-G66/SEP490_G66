import { useState } from "react";
import AddendumList from "./AddendumList";
import ClinicalExamSection from "./ClinicalExamSection";
import VisitDetailDialog from "./VisitDetailDialog";

// "Các lần khám trước". visits: [{ id, date, doctor, summary, addenda? }]; a visit's addenda are listed under it.
// queueId: patient in the queue; "Xem chi tiết" opens the visit's diagnoses, plan, progress and prescription.
// onAddendum (optional): "Bổ sung" on the visits canAddendum(visit) allows.
const PreviousVisitsCard = ({ queueId, visits = [], canAddendum, onAddendum }) => {
    const [openVisit, setOpenVisit] = useState(null);

    return (
        <ClinicalExamSection title="Các lần khám trước" divided={false} flush>
            {visits.length === 0 ? (
                <p className="border-t border-border px-5 py-6 text-center text-muted">Bệnh nhân khám lần đầu tại phòng khám.</p>
            ) : (
                <ul>
                    {visits.map((visit) => (
                        <li key={visit.id} className="flex flex-wrap items-center gap-3 border-t border-border px-5 py-3">
                            <div className="min-w-0 flex-1">
                                <p className="text-caption font-semibold text-ink">
                                    {visit.date} · {visit.doctor}
                                </p>
                                <p className="text-caption text-muted">{visit.summary}</p>
                                {visit.addenda?.length > 0 && (
                                    <div className="mt-2">
                                        <AddendumList addenda={visit.addenda} compact />
                                    </div>
                                )}
                            </div>
                            {onAddendum && canAddendum?.(visit) && (
                                <button type="button" className="btn btn-link" onClick={() => onAddendum(visit)}>
                                    Bổ sung
                                </button>
                            )}
                            <button type="button" className="btn btn-secondary" onClick={() => setOpenVisit(visit)}>
                                Xem chi tiết
                            </button>
                        </li>
                    ))}
                </ul>
            )}
            {openVisit && <VisitDetailDialog queueId={queueId} visit={openVisit} onClose={() => setOpenVisit(null)} />}
        </ClinicalExamSection>
    );
};

export default PreviousVisitsCard;
