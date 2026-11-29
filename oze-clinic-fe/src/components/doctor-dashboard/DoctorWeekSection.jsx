import DashboardSection from "@/components/dashboard/DashboardSection";
import { shiftLabel } from "@/services/myScheduleService";
import { addDays, ddmm } from "@/utils/calendar";
import { cx } from "@/utils/cx";
import { ROUTES } from "@/utils/routes";

const TITLE_ID = "doctor-dashboard-week";
const WEEKDAYS = ["T2", "T3", "T4", "T5", "T6", "T7", "CN"];

// This week's shifts, one tile per day (Mon–Sun): the shift and room, or "Nghỉ"; today stands out.
// week: [{ date, start, end, roomName, absent }]
const DoctorWeekSection = ({ weekStart, today, week, loading, failed }) => {
    const working = week.filter((shift) => !shift.absent);
    return (
        <DashboardSection
            id={TITLE_ID}
            title="Lịch làm việc trong tuần"
            badge={!loading && !failed && <span className="num text-caption text-muted">{working.length} ca trong tuần</span>}
            busy={loading}
            link={!loading && { to: ROUTES.WORK_SCHEDULE, label: "Xem lịch làm việc" }}
        >
            {loading ? (
                <div className="skeleton h-24" aria-hidden="true" />
            ) : failed ? (
                <p className="text-body-sm text-muted">Không tải được lịch làm việc.</p>
            ) : (
                <ul aria-labelledby={TITLE_ID} className="grid grid-cols-2 gap-2 sm:grid-cols-4 lg:grid-cols-7">
                    {WEEKDAYS.map((name, index) => {
                        const date = addDays(weekStart, index);
                        const shifts = week.filter((shift) => shift.date === date);
                        const isToday = date === today;
                        return (
                            <li
                                key={date}
                                aria-current={isToday ? "date" : undefined}
                                className={cx("flex min-h-24 flex-col gap-1 rounded-lg border p-2.5", isToday ? "border-primary bg-primary-softer" : "border-border bg-canvas")}
                            >
                                <span className={cx("text-caption font-semibold", isToday ? "text-primary" : "text-muted")}>
                                    {name} <span className="num">{ddmm(date)}</span>
                                    {isToday && " · Hôm nay"}
                                </span>
                                {shifts.length ? (
                                    shifts.map((shift) => (
                                        <span key={shift.start} className={cx("text-body-sm", shift.absent ? "text-muted line-through" : "text-ink")}>
                                            <b className="font-semibold">{shiftLabel(shift)}</b>
                                            {shift.roomName && <span className="block text-caption text-muted">{shift.absent ? "Nghỉ phép" : shift.roomName}</span>}
                                        </span>
                                    ))
                                ) : (
                                    <span className="text-body-sm text-muted">Nghỉ</span>
                                )}
                            </li>
                        );
                    })}
                </ul>
            )}
        </DashboardSection>
    );
};

export default DoctorWeekSection;
