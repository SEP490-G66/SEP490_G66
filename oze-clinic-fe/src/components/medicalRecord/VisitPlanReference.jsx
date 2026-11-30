import { ChevronRight, ClipboardList } from "lucide-react";
import { Link } from "react-router-dom";
import { MEDICAL_RECORD_PLAN_STATUS } from "@/utils/messages";
import { getTreatmentPlanRoute } from "@/utils/routes";

// The plan a visit belongs to, kept small inside "Nội dung điều trị đã thực hiện": name, session, status, progress and a link.
// link: { planId, name, status, made, stageNumber, done, total }
const VisitPlanReference = ({ link }) => {
    const status = MEDICAL_RECORD_PLAN_STATUS[link.status]?.label;
    const sub = [link.stageNumber ? `Buổi ${link.stageNumber}` : null, status].filter(Boolean).join(" · ");
    const percent = link.total ? Math.round((link.done / link.total) * 100) : 0;

    return (
        <div className="mt-4 rounded-xl border border-border bg-primary-soft/50 p-4">
            <div className="flex items-center gap-3">
                <span className="grid size-10 shrink-0 place-items-center rounded-lg bg-primary-soft text-primary">
                    <ClipboardList className="size-5" aria-hidden="true" />
                </span>
                <div className="min-w-0">
                    <p className="text-caption text-muted">{link.made ? "Kế hoạch được lập trong lần khám này" : "Thuộc kế hoạch điều trị"}</p>
                    <p className="font-semibold text-ink">{link.name}</p>
                    {sub && <p className="text-caption text-muted">{sub}</p>}
                </div>
            </div>
            {link.total > 0 && (
                <div className="mt-3">
                    <div className="flex items-center justify-between text-caption">
                        <span className="text-muted">Tiến độ hiện tại</span>
                        <span className="num font-semibold text-ink">
                            {link.done}/{link.total} buổi
                        </span>
                    </div>
                    <div className="mt-1.5 h-1.5 overflow-hidden rounded-full bg-border" role="progressbar" aria-valuenow={link.done} aria-valuemin={0} aria-valuemax={link.total} aria-label="Tiến độ kế hoạch">
                        <div className="h-full rounded-full bg-primary" style={{ width: `${percent}%` }} />
                    </div>
                </div>
            )}
            <div className="mt-3 flex justify-end border-t border-border pt-3">
                <Link to={getTreatmentPlanRoute(link.planId)} className="inline-flex items-center gap-1 font-semibold text-primary hover:underline">
                    Xem toàn bộ kế hoạch điều trị
                    <ChevronRight className="size-4" aria-hidden="true" />
                </Link>
            </div>
        </div>
    );
};

export default VisitPlanReference;
