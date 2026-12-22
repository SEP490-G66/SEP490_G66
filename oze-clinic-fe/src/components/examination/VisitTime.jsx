import { SOON_MINUTES, examMinutes, useClinicMinute, visitMinutesLeft } from "@/utils/visitTime";

// left: visitMinutesLeft. "Quá giờ 15 phút" once the time held has passed, "Còn 4 phút" just before; nothing otherwise
export const OverrunBadge = ({ left }) => {
    if (left === null || left > SOON_MINUTES) return null;
    return left < 0 ? <span className="badge badge-danger">Quá giờ {-left} phút</span> : <span className="badge badge-warning">Còn {left} phút</span>;
};

// "Thời gian khám 12 phút", with "Tạm dừng" while the patient is at imaging
const ExamDuration = ({ minutes, paused }) => (
    <span className="inline-flex items-center gap-1.5">
        Thời gian khám <b className="num text-ink">{minutes}</b> phút
        {paused && <span className="badge badge-neutral">Tạm dừng</span>}
    </span>
);

// The time line of the visit in the exam header: booked time, when the exam started, examination time so far
// (counted from "Có mặt", without the time at imaging), time left or over
const VisitTime = ({ slotStart, slotEnd, startedAt, elapsedSeconds = 0, runningSince }) => {
    const now = useClinicMinute();
    const spent = startedAt ? examMinutes(elapsedSeconds, runningSince) : null;
    if (!slotStart || !slotEnd) {
        return spent === null ? null : <ExamDuration minutes={spent} paused={!runningSince} />;
    }
    const left = visitMinutesLeft({ slotStart, slotEnd, started: Boolean(startedAt), elapsedSeconds, runningSince }, now);
    const started = startedAt
        ? new Intl.DateTimeFormat("en-GB", { hour: "2-digit", minute: "2-digit", hourCycle: "h23", timeZone: "Asia/Ho_Chi_Minh" }).format(new Date(startedAt))
        : null;
    return (
        <p className="flex flex-wrap items-center gap-x-4 gap-y-1 text-body-sm text-muted">
            <span>
                Giờ hẹn <b className="num text-ink">{slotStart}–{slotEnd}</b>
            </span>
            {started && (
                <span>
                    Bắt đầu khám <b className="num text-ink">{started}</b>
                </span>
            )}
            {spent !== null && <ExamDuration minutes={spent} paused={!runningSince} />}
            {left > SOON_MINUTES ? (
                <span>
                    Còn <b className="num text-ink">{left}</b> phút
                </span>
            ) : (
                <OverrunBadge left={left} />
            )}
        </p>
    );
};

export default VisitTime;
