import { useState } from "react";
import { ChevronRight, ClipboardList } from "lucide-react";
import { Link } from "react-router-dom";
import PlanProgress from "@/components/treatmentPlan/PlanProgress";
import FilterBar, { FILTER_SEARCH_CLASS, FILTER_SELECT_CLASS } from "@/components/ui/FilterBar";
import FilterSelect from "@/components/ui/FilterSelect";
import ListFooter from "@/components/ui/ListFooter";
import PageHeader from "@/components/ui/PageHeader";
import PageLoadState from "@/components/ui/PageLoadState";
import SearchInput from "@/components/ui/SearchInput";
import SortSelect from "@/components/ui/SortSelect";
import StatusBadge from "@/components/ui/StatusBadge";
import useMedicalBook from "@/hooks/useMedicalBook";
import usePagedList from "@/hooks/usePagedList";
import { formatDate } from "@/utils/format";
import { bookingText, norm } from "@/utils/medicalRecord";
import { MEDICAL_RECORD_PLAN_STATUS } from "@/utils/messages";
import { getTreatmentPlanRoute } from "@/utils/routes";

const TITLE_ID = "treatment-plans-title";
const SORT_OPTIONS = [
    { value: "new", label: "Ngày lập mới nhất" },
    { value: "old", label: "Ngày lập cũ nhất" },
];
const STATUS_OPTIONS = Object.entries(MEDICAL_RECORD_PLAN_STATUS).map(([value, meta]) => ({ value, label: meta.label }));

const PlanCard = ({ plan }) => {
    const counted = plan.stages.filter((stage) => !stage.cancelled);
    const done = counted.filter((stage) => stage.status === "done").length;
    const next = plan.stages.find((stage) => stage.status === "next");
    const created = formatDate(plan.createdAt);

    return (
        <article className="card-app flex flex-col gap-4">
            <div className="flex flex-wrap items-start justify-between gap-3">
                <div className="flex min-w-0 items-start gap-3">
                    <span className="grid size-11 shrink-0 place-items-center rounded-xl bg-primary-soft text-primary">
                        <ClipboardList className="size-5" aria-hidden="true" />
                    </span>
                    <div className="min-w-0">
                        <h2 className="text-lg font-semibold text-ink">{plan.variant}</h2>
                        <p className="text-muted">{[plan.doctor, created && `Lập ngày ${created}`].filter(Boolean).join(" · ")}</p>
                    </div>
                </div>
                <StatusBadge status={plan.status} labels={MEDICAL_RECORD_PLAN_STATUS} />
            </div>
            <PlanProgress done={done} total={counted.length} label="Tiến độ điều trị" />
            <div className="flex flex-wrap items-end justify-between gap-3 border-t border-border pt-4">
                <div className="min-w-0">
                    {next && (
                        <>
                            <p className="text-caption text-muted">Buổi tiếp theo</p>
                            <p className="font-semibold text-ink">{next.name}</p>
                            <p className={next.booking ? "text-caption text-muted" : "text-caption text-warning"}>{bookingText(next)}</p>
                        </>
                    )}
                </div>
                <Link to={getTreatmentPlanRoute(plan.id)} className="btn btn-primary">
                    Xem chi tiết
                    <ChevronRight className="size-4" aria-hidden="true" />
                </Link>
            </div>
        </article>
    );
};

// "Kế hoạch điều trị": one card per plan with its progress and the next session, each opening the plan page.
const TreatmentPlans = () => {
    const book = useMedicalBook();
    const [search, setSearch] = useState("");
    const [status, setStatus] = useState("");
    const [sort, setSort] = useState("new");

    const plans = book.data?.plans ?? [];
    const keyword = norm(search.trim());
    const rows = plans
        .filter((plan) => (!keyword || norm(`${plan.variant} ${plan.doctor}`).includes(keyword)) && (!status || plan.status === status))
        .sort((a, b) => (sort === "new" ? b.createdAt.localeCompare(a.createdAt) : a.createdAt.localeCompare(b.createdAt)));
    const list = usePagedList(rows, { resetKey: `${keyword}|${status}|${sort}` });
    const filtered = Boolean(keyword || status || sort !== "new");

    const clear = () => {
        setSearch("");
        setStatus("");
        setSort("new");
    };

    return (
        <>
            <PageHeader id={TITLE_ID} title="Kế hoạch điều trị" description="Theo dõi tiến độ và các buổi điều trị của bạn." />
            <PageLoadState status={book.status} onRetry={book.reload} />
            {book.data && (
                <div className="flex max-w-4xl flex-col gap-4">
                    {plans.length > 1 && (
                        <FilterBar canClear={filtered} onClear={clear}>
                            <SearchInput id="treatment-plans-search" label="Tìm theo kế hoạch, bác sĩ" placeholder="Tìm theo kế hoạch, bác sĩ" value={search} onChange={setSearch} className={FILTER_SEARCH_CLASS} />
                            <FilterSelect id="treatment-plans-status" label="Trạng thái" allLabel="Tất cả trạng thái" options={STATUS_OPTIONS} value={status} onChange={setStatus} className={FILTER_SELECT_CLASS} />
                            <SortSelect id="treatment-plans-sort" options={SORT_OPTIONS} value={sort} onChange={setSort} />
                        </FilterBar>
                    )}
                    {list.rows.length === 0 && <div className="card-app empty-state py-16">{plans.length ? "Không có kế hoạch phù hợp." : "Bạn chưa có kế hoạch điều trị nào."}</div>}
                    {list.rows.map((plan) => (
                        <PlanCard key={plan.id} plan={plan} />
                    ))}
                    {list.total > list.rows.length && <ListFooter list={list} label="Phân trang kế hoạch điều trị" />}
                </div>
            )}
        </>
    );
};

export default TreatmentPlans;
