import { SOON_MINUTES, minutesLeft, useClinicMinute } from "@/utils/visitTime";

// "Quá giờ 15 phút" once the time held has passed, "Còn 4 phút" just before; nothing otherwise
export const OverrunBadge = ({ slotEnd, now }) => {
    const left = minutesLeft(slotEnd, now);
    if (left === null || left > SOON_MINUTES) return null;
    return left < 0 ? <span className="badge badge-danger">Quá giờ {-left} phút</span> : <span className="badge badge-warning">Còn {left} phút</span>;
};

// The time line of the visit in the exam header: booked time, when the exam started, time left or over
const VisitTime = ({ slotStart, slotEnd, startedAt }) => {
    const now = useClinicMinute();
    if (!slotStart || !slotEnd) return null;
    const left = minutesLeft(slotEnd, now);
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
            {left > SOON_MINUTES ? (
                <span>
                    Còn <b className="num text-ink">{left}</b> phút
                </span>
            ) : (
                <OverrunBadge slotEnd={slotEnd} now={now} />
            )}
        </p>
    );
};

export default VisitTime;
