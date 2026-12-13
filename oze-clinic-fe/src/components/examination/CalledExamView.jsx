import StepBlockedCard from "./StepBlockedCard";

// Exam step once a patient is called in but the exam has not started (Figma "chưa bắt đầu khám").
// Called: "Có mặt" when the patient walks in (onAttend), or "Vắng mặt" (onAbsent). Present: "Bắt đầu khám" (onStart).
// item: the queue item.
const CalledExamView = ({ item, busy = false, onAttend, onAbsent, onStart }) => {
    const present = item.status === "ATTENDED";
    return (
        <StepBlockedCard
            title="Chưa bắt đầu khám"
            text={
                present
                    ? `Số ${item.queueNumber} · ${item.patientName} đã có mặt. Bấm “Bắt đầu khám” để mở lượt khám.`
                    : `Đã gọi số ${item.queueNumber} · ${item.patientName}. Bấm “Có mặt” khi bệnh nhân vào phòng.`
            }
            action={
                present ? (
                    <button type="button" className="btn btn-primary" disabled={busy} onClick={onStart}>
                        {busy && <span className="btn-spinner" aria-hidden="true" />}
                        Bắt đầu khám
                    </button>
                ) : (
                    <div className="flex flex-wrap gap-2">
                        <button type="button" className="btn btn-primary" disabled={busy} onClick={onAttend}>
                            {busy && <span className="btn-spinner" aria-hidden="true" />}
                            Có mặt
                        </button>
                        {onAbsent && (
                            <button type="button" className="btn btn-secondary" disabled={busy} onClick={onAbsent}>
                                Vắng mặt
                            </button>
                        )}
                    </div>
                )
            }
        />
    );
};

export default CalledExamView;
