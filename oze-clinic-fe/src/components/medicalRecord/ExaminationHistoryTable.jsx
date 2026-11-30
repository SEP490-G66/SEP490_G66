import { ChevronRight } from "lucide-react";
import { Link } from "react-router-dom";
import DataTable from "@/components/ui/DataTable";
import { getMedicalRecordDetailRoute, getTreatmentPlanRoute } from "@/utils/routes";

// "Lịch sử khám" list. visits: [{ examinationId, day, monthYear, code, title, services, kindLabel, plan: { id, label } | null,
// doctorName, payment: { label, badge } | null }]. The page composes the filters and passes the pagination as footer.
const ExaminationHistoryTable = ({ visits = [], loading = false, labelledBy, empty = "Chưa có lần khám nào.", footer }) => {
    const columns = [
        {
            key: "date",
            label: "Ngày khám",
            className: "w-28 whitespace-nowrap py-5",
            render: (visit) => (
                <div className="flex flex-col items-start gap-1.5">
                    <span className="inline-flex min-w-16 flex-col items-center rounded-lg bg-primary-soft px-2.5 py-2 text-primary">
                        <span className="num text-xl leading-none font-bold">{visit.day}</span>
                        <span className="num mt-1 text-caption text-muted">{visit.monthYear}</span>
                    </span>
                    {visit.code && <span className="num text-caption text-muted">{visit.code}</span>}
                </div>
            ),
        },
        {
            key: "content",
            className: "py-5",
            label: "Nội dung khám và điều trị",
            primary: true,
            block: true,
            render: (visit) => (
                <div className="flex min-w-0 flex-col gap-1">
                    <p className="font-semibold text-ink">{visit.title}</p>
                    {visit.services && <p className="text-caption text-muted">{visit.services}</p>}
                    <p className="text-caption text-muted">
                        {visit.kindLabel}
                        {visit.plan && (
                            <>
                                {" · "}
                                <Link to={getTreatmentPlanRoute(visit.plan.id)} className="font-semibold text-primary hover:underline">
                                    {visit.plan.label}
                                </Link>
                            </>
                        )}
                    </p>
                </div>
            ),
        },
        { key: "doctorName", label: "Bác sĩ phụ trách", className: "whitespace-nowrap py-5" },
        {
            key: "payment",
            label: "Thanh toán",
            className: "whitespace-nowrap py-5",
            render: (visit) => (visit.payment ? <span className={`badge ${visit.payment.badge}`}>{visit.payment.label}</span> : <span className="text-muted">—</span>),
        },
        {
            key: "actions",
            className: "py-5",
            align: "right",
            actions: true,
            render: (visit) => (
                <Link to={getMedicalRecordDetailRoute(visit.examinationId)} className="btn btn-secondary whitespace-nowrap" aria-label={`Chi tiết lần khám ${visit.code || visit.day}`}>
                    Chi tiết
                    <ChevronRight className="size-4" aria-hidden="true" />
                </Link>
            ),
        },
    ];

    return <DataTable columns={columns} rows={visits} rowKey="examinationId" labelledBy={labelledBy} loading={loading} empty={empty} footer={footer} />;
};

export default ExaminationHistoryTable;
