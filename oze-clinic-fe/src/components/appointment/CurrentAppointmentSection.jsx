import { CalendarDays, X } from "lucide-react";
import NextVisitCard from "@/components/dashboard/NextVisitCard";
import DashboardSection from "@/components/dashboard/DashboardSection";
import Notice from "@/components/ui/Notice";

const TITLE_ID = "current-appointment-title";

// "Lịch hẹn hiện tại" (Figma: Lịch hẹn sắp tới). A pending self-booked appointment can still be changed here
// (canChange): Đổi lịch / Huỷ lịch. A visit that can no longer change (checked in, being seen) shows no button.
// actions: other buttons instead (a visit the clinic arranged: "Đổi lịch / Huỷ lịch", sent to the front desk as a request).
// notice: { tone: "warning" | "success" | "neutral", content } shown under the card.
// children: shown between the card and the notice (the plan progress when the visit is a plan session).
const CurrentAppointmentSection = ({ appointment, source, canChange, notice, onReschedule, onCancel, actions: customActions, children }) => {
    const actions = customActions ?? (canChange ? (
        <div className="flex flex-wrap gap-2">
            <button type="button" className="btn btn-secondary min-h-11 md:min-h-0" onClick={onReschedule}>
                <CalendarDays className="size-4" aria-hidden="true" />
                Đổi lịch
            </button>
            <button type="button" className="btn btn-secondary min-h-11 text-danger md:min-h-0" onClick={onCancel}>
                <X className="size-4" aria-hidden="true" />
                Huỷ lịch
            </button>
        </div>
    ) : null);

    return (
        <DashboardSection id={TITLE_ID} title="Lịch hẹn hiện tại" badge={actions}>
            <NextVisitCard appointment={appointment} source={source} showDetailLink={false} showDetails={false} />
            {children}
            {notice && <Notice tone={notice.tone}>{notice.content}</Notice>}
        </DashboardSection>
    );
};

export default CurrentAppointmentSection;
