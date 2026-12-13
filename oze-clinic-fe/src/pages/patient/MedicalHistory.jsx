import { useState } from "react";
import { CalendarDays, CircleCheck, ClipboardList } from "lucide-react";
import { Link } from "react-router-dom";
import ExaminationHistoryTable from "@/components/medicalRecord/ExaminationHistoryTable";
import FilterBar, { FILTER_SEARCH_CLASS, FILTER_SELECT_CLASS } from "@/components/ui/FilterBar";
import FilterSelect from "@/components/ui/FilterSelect";
import ListFooter from "@/components/ui/ListFooter";
import PageHeader from "@/components/ui/PageHeader";
import PageLoadState from "@/components/ui/PageLoadState";
import SearchInput from "@/components/ui/SearchInput";
import SortSelect from "@/components/ui/SortSelect";
import useMedicalBook from "@/hooks/useMedicalBook";
import usePagedList from "@/hooks/usePagedList";
import { formatDate, getClinicToday } from "@/utils/format";
import { norm } from "@/utils/medicalRecord";
import { PAYMENT_HISTORY_STATUS } from "@/utils/messages";

const TITLE_ID = "medical-history-title";
const SORT_OPTIONS = [
    { value: "new", label: "Mới nhất" },
    { value: "old", label: "Cũ nhất" },
];
const KIND = { exam: "Khám", session: "Buổi điều trị theo kế hoạch" };
const KIND_OPTIONS = Object.entries(KIND).map(([value, label]) => ({ value, label }));
const PERIOD_OPTIONS = [
    { value: "30", label: "30 ngày gần đây" },
    { value: "90", label: "90 ngày gần đây" },
];
const DAY_MS = 86400000;

// Worst status first: one unpaid invoice makes the visit unpaid, one partial makes it partial
const paymentOf = (invoices) => {
    if (!invoices.length) return null;
    const keys = invoices.map((invoice) => Object.keys(PAYMENT_HISTORY_STATUS).find((key) => PAYMENT_HISTORY_STATUS[key] === invoice.status));
    const key = ["unpaid", "partial", "paid"].find((item) => keys.includes(item));
    return key ? PAYMENT_HISTORY_STATUS[key] : null;
};

const toRow = (visit) => {
    const link = visit.planLink;
    const session = Boolean(link?.stageNumber);
    const [year, month, day] = visit.isoDate.split("-");
    return {
        examinationId: visit.id,
        isoDate: visit.isoDate,
        sortKey: visit.sortKey,
        day,
        monthYear: `${month}/${year}`,
        code: visit.code,
        title: session ? link.stageName : visit.diag.split("; ")[0] || visit.service,
        services: visit.service,
        doneCount: visit.done.length,
        kind: session ? "session" : "exam",
        kindLabel: session ? KIND.session : KIND.exam,
        plan: link ? { id: link.planId, label: session ? `${link.name} · Buổi ${link.stageNumber}` : link.name } : null,
        doctorName: visit.doctor,
        payment: paymentOf(visit.invoices),
    };
};

const StatCard = ({ icon: Icon, tone, label, value, to }) => {
    const body = (
        <>
            <span className={`grid size-11 shrink-0 place-items-center rounded-xl ${tone}`}>
                <Icon className="size-5" aria-hidden="true" />
            </span>
            <span className="min-w-0">
                <span className="block text-sm text-muted">{label}</span>
                <span className="num block text-2xl font-bold text-primary">{value}</span>
            </span>
        </>
    );
    const className = "card-app flex items-center gap-4 p-5";
    return to ? (
        <Link to={to} className={`${className} hover:border-primary`}>
            {body}
        </Link>
    ) : (
        <div className={className}>{body}</div>
    );
};

// "Lịch sử khám": counts on top, then the finished visits with their plan session and payment, each opening its detail page.
const MedicalHistory = () => {
    const book = useMedicalBook();
    const [search, setSearch] = useState("");
    const [doctor, setDoctor] = useState("");
    const [kind, setKind] = useState("");
    const [period, setPeriod] = useState("");
    const [sort, setSort] = useState("new");

    const visits = (book.data?.visits ?? []).map(toRow);
    const doctors = [...new Set(visits.map((visit) => visit.doctorName).filter(Boolean))].map((name) => ({ value: name, label: name }));
    const keyword = norm(search.trim());
    const today = Date.parse(getClinicToday());
    const rows = visits
        .filter(
            (visit) =>
                (!keyword || norm([visit.code, visit.title, visit.services, visit.plan?.label].join(" ")).includes(keyword)) &&
                (!doctor || visit.doctorName === doctor) &&
                (!kind || visit.kind === kind) &&
                (!period || (today - Date.parse(visit.isoDate)) / DAY_MS <= Number(period)),
        )
        // By day and then time: of two visits on the same day the later one is first when newest first
        .sort((a, b) => (sort === "new" ? b.sortKey.localeCompare(a.sortKey) : a.sortKey.localeCompare(b.sortKey)));
    const list = usePagedList(rows, { resetKey: `${keyword}|${doctor}|${kind}|${period}|${sort}` });
    const filtered = Boolean(keyword || doctor || kind || period || sort !== "new");
    const latest = [...visits].sort((a, b) => b.sortKey.localeCompare(a.sortKey))[0];
    const doneCount = visits.reduce((sum, visit) => sum + visit.doneCount, 0);

    const clear = () => {
        setSearch("");
        setDoctor("");
        setKind("");
        setPeriod("");
        setSort("new");
    };

    return (
        <>
            <PageHeader id={TITLE_ID} title="Lịch sử khám" description="Các lần khám tại Oze Clinic do bác sĩ ghi nhận." />
            <PageLoadState status={book.status} onRetry={book.reload} />
            {book.data && (
                <div className="flex flex-col gap-5">
                    <div className="grid gap-4 md:grid-cols-3">
                        <StatCard icon={ClipboardList} tone="bg-primary-soft text-primary" label="Tổng số lần khám" value={visits.length} />
                        <StatCard icon={CircleCheck} tone="bg-success-soft text-success" label="Nội dung đã thực hiện" value={doneCount} />
                        <StatCard icon={CalendarDays} tone="bg-warning-soft text-warning" label="Lần khám gần nhất" value={latest ? formatDate(latest.isoDate) : "—"} />
                    </div>
                    <section className="card-app flex flex-col gap-4 p-5" aria-labelledby="medical-history-list">
                        <h2 id="medical-history-list" className="text-base font-semibold text-ink">
                            Danh sách lần khám
                        </h2>
                        <FilterBar canClear={filtered} onClear={clear}>
                            <SearchInput id="medical-history-search" label="Tìm kiếm" placeholder="Tìm dịch vụ, mã lần khám…" value={search} onChange={setSearch} className={FILTER_SEARCH_CLASS} />
                            <FilterSelect id="medical-history-doctor" label="Bác sĩ phụ trách" allLabel="Tất cả bác sĩ" options={doctors} value={doctor} onChange={setDoctor} className={FILTER_SELECT_CLASS} />
                            <FilterSelect id="medical-history-kind" label="Loại lần khám" allLabel="Mọi loại lần khám" options={KIND_OPTIONS} value={kind} onChange={setKind} className={FILTER_SELECT_CLASS} />
                            <FilterSelect id="medical-history-period" label="Thời gian" allLabel="Mọi thời gian" options={PERIOD_OPTIONS} value={period} onChange={setPeriod} className={FILTER_SELECT_CLASS} />
                            <SortSelect id="medical-history-sort" options={SORT_OPTIONS} value={sort} onChange={setSort} />
                        </FilterBar>
                        <ExaminationHistoryTable
                            visits={list.rows}
                            labelledBy="medical-history-list"
                            empty={visits.length ? "Không có lần khám phù hợp." : "Bạn chưa có lần khám nào."}
                            footer={list.total > 0 && <ListFooter list={list} label="Phân trang lịch sử khám" />}
                        />
                    </section>
                </div>
            )}
        </>
    );
};

export default MedicalHistory;
