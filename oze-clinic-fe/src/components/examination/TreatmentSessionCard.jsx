import { formatDate } from "@/utils/format";
import ClinicalExamSection from "./ClinicalExamSection";

const Fact = ({ label, value }) => (
    <div className="flex min-w-0 flex-col gap-0.5">
        <dt className="text-caption text-muted">{label}</dt>
        <dd className="num truncate font-semibold text-ink">{value}</dd>
    </div>
);

// "Buổi điều trị hôm nay": the plan (code, doctor), the service being treated, which session of it this is, and what the
// plan says to do in it (content, planned length, the planning note), and "Ngày thực hiện" (the day it is done, not the
// planned day). plan: { code, doctorName }; session: today's session from planSessionList; serviceTitle: the service's
// type name; doneOn: "yyyy-mm-dd" (the clinic's today, or the day the session was done).
// onEditPlan: "Xem / sửa phương án" (back to step 3); the link is hidden without it.
// children: shown last, under a divider (the plan's progress).
const TreatmentSessionCard = ({ plan, session, serviceTitle, doneOn, onEditPlan, children }) => (
    <ClinicalExamSection
        title="Buổi điều trị hôm nay"
        action={
            onEditPlan && (
                <button type="button" className="cursor-pointer rounded text-body-sm font-medium text-primary outline-none hover:underline focus-visible:shadow-focus" onClick={onEditPlan}>
                    Xem / sửa phương án
                </button>
            )
        }
        bodyClassName="flex flex-col gap-3"
    >
        <dl className="grid grid-cols-2 gap-x-6 gap-y-2 rounded-[10px] bg-surface-tint px-3.5 py-2.5 text-body-sm sm:grid-cols-5">
            <Fact label="Phương án" value={plan.code} />
            <Fact label="Bác sĩ lập" value={plan.doctorName || "—"} />
            <Fact label="Dịch vụ" value={serviceTitle} />
            <Fact label="Buổi" value={`${session.number}/${session.sessionCount}`} />
            <Fact label="Ngày thực hiện" value={formatDate(doneOn)} />
        </dl>
        <div className="flex flex-col gap-1">
            <p className="text-caption text-muted">Nội dung điều trị dự kiến</p>
            <p className="text-body-sm font-medium text-ink">{session.title || "Chưa nhập nội dung khi lập phương án."}</p>
            {session.note?.trim() && <p className="text-body-sm whitespace-pre-line text-body">{session.note}</p>}
        </div>
        {children && <div className="border-t border-border pt-3">{children}</div>}
    </ClinicalExamSection>
);

export default TreatmentSessionCard;
