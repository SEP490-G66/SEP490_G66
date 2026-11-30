import { CalendarDays, Check, ChevronLeft, ChevronRight, ClipboardList, Wallet } from "lucide-react";
import { Link, useParams } from "react-router-dom";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import PlanProgress from "@/components/treatmentPlan/PlanProgress";
import Notice from "@/components/ui/Notice";
import PageHeader from "@/components/ui/PageHeader";
import PageLoadState from "@/components/ui/PageLoadState";
import StatusBadge from "@/components/ui/StatusBadge";
import useMedicalBook from "@/hooks/useMedicalBook";
import { cx } from "@/utils/cx";
import { formatCurrency, formatDate } from "@/utils/format";
import { bookingText, parseRecordId } from "@/utils/medicalRecord";
import { MEDICAL_RECORD_PLAN_STATUS } from "@/utils/messages";
import { ROUTES, getMedicalRecordDetailRoute, getPaymentHistoryRoute } from "@/utils/routes";

const BACK = { to: ROUTES.TREATMENT_PLANS, label: "Kế hoạch điều trị" };

const Card = ({ id, icon: Icon, title, children }) => (
    <section className="card-app flex flex-col gap-4" aria-labelledby={id}>
        <h2 id={id} className="flex items-center gap-2 text-base font-semibold text-ink">
            <Icon className="size-5 text-primary" aria-hidden="true" />
            {title}
        </h2>
        {children}
    </section>
);

const Row = ({ label, value, tone }) => (
    <div className="flex items-baseline justify-between gap-3 text-sm">
        <span className="text-muted">{label}</span>
        <span className={cx("num font-semibold whitespace-nowrap text-ink", tone)}>{value}</span>
    </div>
);

// The money line under a session that has an invoice
const paidLine = (invoice) =>
    invoice.left > 0 ? { text: `Còn phải trả ${formatCurrency(invoice.left)}`, tone: "text-warning" } : { text: "Đã thanh toán đủ", tone: "text-success" };

const Session = ({ stage }) => {
    const done = stage.status === "done";
    const next = stage.status === "next" && !stage.cancelled;
    const money = stage.invoice ? paidLine(stage.invoice) : null;
    const date = formatDate(stage.actualDate);

    return (
        <details className={cx("group border-b border-border last:border-b-0", next && "rounded-xl border border-primary/30 bg-primary-soft/60 px-3")} open={next}>
            <summary className="flex cursor-pointer list-none items-center gap-3 py-4 [&::-webkit-details-marker]:hidden">
                <span
                    className={cx(
                        "num grid size-8 shrink-0 place-items-center rounded-full text-sm font-bold",
                        done && "bg-success-soft text-success",
                        next && "bg-primary text-white",
                        !done && !next && "bg-surface-tint text-muted",
                    )}
                    aria-hidden="true"
                >
                    {done ? <Check className="size-4" /> : stage.number}
                </span>
                <span className="flex min-w-0 flex-1 flex-col gap-0.5">
                    <span className={cx("text-caption", next ? "font-semibold text-primary" : "text-muted")}>
                        {next ? "Buổi tiếp theo" : [`Buổi ${stage.number}`, date].filter(Boolean).join(" · ")}
                    </span>
                    <span className={cx("font-semibold text-ink", stage.cancelled && "line-through")}>{stage.name}</span>
                    {money && <span className={cx("text-caption", money.tone)}>{money.text}</span>}
                    {next && !money && <span className={cx("text-caption", stage.booking ? "text-muted" : "text-warning")}>{bookingText(stage)}</span>}
                </span>
                <span className={cx("text-caption whitespace-nowrap", done ? "text-success" : "text-muted")}>
                    {done ? "Hoàn thành" : stage.cancelled ? "Đã huỷ" : next ? "" : "Chưa thực hiện"}
                </span>
                <ChevronRight className="size-5 shrink-0 text-muted transition-transform group-open:rotate-90" aria-hidden="true" />
            </summary>
            <div className="mb-4 ml-11 flex flex-col gap-2 rounded-lg bg-surface-tint p-4 max-sm:ml-0">
                {stage.invoice ? (
                    <>
                        <Row label={`Hoá đơn ${stage.invoice.code}`} value={formatCurrency(stage.invoice.amount)} />
                        <Row label="Đã thanh toán" value={formatCurrency(stage.invoice.paid)} />
                        <Row label="Còn phải trả" value={formatCurrency(stage.invoice.left)} tone={stage.invoice.left > 0 ? "text-warning" : undefined} />
                    </>
                ) : (
                    stage.cost > 0 && <Row label="Chi phí dự kiến" value={formatCurrency(stage.cost)} />
                )}
                {stage.booking && <Row label="Lịch hẹn" value={bookingText(stage)} />}
                <div className="flex flex-wrap gap-x-5 gap-y-1 pt-1 text-sm">
                    {stage.visitId && (
                        <Link to={getMedicalRecordDetailRoute(stage.visitId)} className="font-semibold text-primary hover:underline">
                            Xem kết quả lần khám
                        </Link>
                    )}
                    {stage.invoice && (
                        <Link to={getPaymentHistoryRoute(stage.invoice.id)} className="font-semibold text-primary hover:underline">
                            Xem hoá đơn
                        </Link>
                    )}
                    {stage.booking && (
                        <Link to={ROUTES.APPOINTMENTS} className="font-semibold text-primary hover:underline">
                            Xem lịch hẹn
                        </Link>
                    )}
                </div>
            </div>
        </details>
    );
};

// "Chi tiết kế hoạch": the plan and its progress, the sessions with their invoices, then the cost and the booked sessions.
const TreatmentPlanDetail = () => {
    const { planId } = useParams();
    const book = useMedicalBook();
    const id = parseRecordId(planId);
    const plan = book.data?.plans.find((item) => item.id === id) ?? null;

    if (book.status !== "ready" || !plan) {
        return (
            <>
                <PageHeader title="Chi tiết kế hoạch" back={BACK} />
                <PageLoadState status={book.status} onRetry={book.reload} />
                {book.status === "ready" && <div className="card-app empty-state py-16">Không tìm thấy kế hoạch điều trị này.</div>}
            </>
        );
    }

    const counted = plan.stages.filter((stage) => !stage.cancelled);
    const done = counted.filter((stage) => stage.status === "done").length;
    const created = formatDate(plan.createdAt);
    const firstVisit = book.data.visits.some((visit) => visit.id === plan.examinationId) ? plan.examinationId : null;
    const finance = plan.finance;
    const booked = plan.stages.filter((stage) => stage.booking);

    return (
        <>
            <div className="mb-6 flex items-center gap-3">
                <Link to={BACK.to} className="btn btn-secondary btn-icon size-8 max-md:size-11" aria-label={`Quay lại ${BACK.label}`} title={`Quay lại ${BACK.label}`}>
                    <ChevronLeft className="size-4" aria-hidden="true" />
                </Link>
                <Breadcrumb items={[{ label: BACK.label, href: BACK.to }, { label: plan.variant }]} />
            </div>

            <section className="card-app mb-5 flex flex-col gap-4">
                <div className="flex flex-wrap items-start justify-between gap-3">
                    <div className="min-w-0">
                        <h1 className="page-title">{plan.variant}</h1>
                        <p className="text-muted">{[plan.doctor, created && `Lập ngày ${created}`].filter(Boolean).join(" · ")}</p>
                    </div>
                    <StatusBadge status={plan.status} labels={MEDICAL_RECORD_PLAN_STATUS} />
                </div>
                {plan.description && <p className="text-muted">{plan.description}</p>}
                <div className="border-t border-border pt-4">
                    <PlanProgress done={done} total={counted.length} label="Tiến độ điều trị" />
                    <div className="mt-2 flex flex-wrap items-center justify-between gap-2 text-caption">
                        <span className="text-muted">
                            {done} đã hoàn thành · {counted.length - done} chưa thực hiện
                        </span>
                        {firstVisit && (
                            <Link to={getMedicalRecordDetailRoute(firstVisit)} className="font-semibold text-primary hover:underline">
                                Hồ sơ khám ban đầu
                            </Link>
                        )}
                    </div>
                </div>
            </section>

            {plan.status === "proposed" && (
                <Notice tone="warning" className="mb-5">
                    Bác sĩ đã lập kế hoạch này. Vui lòng trao đổi và xác nhận với bác sĩ tại phòng khám trước khi bắt đầu điều trị.
                </Notice>
            )}

            <div className="grid items-start gap-5 lg:grid-cols-[minmax(0,1fr)_21rem]">
                <Card id="plan-road-title" icon={ClipboardList} title="Lộ trình điều trị">
                    <div className="flex flex-col">
                        {plan.stages.map((stage) => (
                            <Session key={stage.id ?? stage.number} stage={stage} />
                        ))}
                    </div>
                </Card>

                <div className="flex min-w-0 flex-col gap-5">
                    <Card id="plan-cost-title" icon={Wallet} title="Chi phí điều trị">
                        <div>
                            <p className="text-caption text-muted">Tổng chi phí dự kiến</p>
                            <p className="num text-2xl font-bold text-ink">{formatCurrency(finance.estimated)}</p>
                        </div>
                        <div className="flex flex-col gap-2 border-t border-border pt-4">
                            <Row label="Chi phí đã phát sinh" value={formatCurrency(finance.incurred)} />
                            <Row label="Đã thanh toán" value={formatCurrency(finance.paid)} tone="text-success" />
                            {finance.notIncurred > 0 && <Row label="Chi phí chưa phát sinh" value={formatCurrency(finance.notIncurred)} />}
                        </div>
                        {finance.left > 0 && (
                            <div className="rounded-lg bg-warning-soft p-4 text-warning">
                                <p className="text-caption">Số dư chưa thanh toán</p>
                                <p className="num text-2xl font-bold">{formatCurrency(finance.left)}</p>
                                {finance.leftInvoice && <p className="text-caption">Hoá đơn {finance.leftInvoice}</p>}
                            </div>
                        )}
                        <Link to={ROUTES.PAYMENT_HISTORY} className="btn btn-secondary w-full">
                            Xem hoá đơn và thanh toán
                            <ChevronRight className="size-4" aria-hidden="true" />
                        </Link>
                    </Card>

                    <Card id="plan-booking-title" icon={CalendarDays} title="Lịch hẹn hiện tại">
                        {booked.length ? (
                            <ul className="flex flex-col gap-2">
                                {booked.map((stage) => (
                                    <li key={stage.id ?? stage.number} className="text-sm">
                                        <p className="font-semibold text-ink">
                                            Buổi {stage.number} · {stage.name}
                                        </p>
                                        <p className="text-muted">{bookingText(stage)}</p>
                                    </li>
                                ))}
                            </ul>
                        ) : (
                            <p className="text-muted">Chưa có lịch hẹn đang hoạt động.</p>
                        )}
                        <Link to={ROUTES.APPOINTMENTS} className="inline-flex items-center gap-1 text-sm font-semibold text-primary hover:underline">
                            Xem lịch hẹn
                            <ChevronRight className="size-4" aria-hidden="true" />
                        </Link>
                    </Card>
                </div>
            </div>
        </>
    );
};

export default TreatmentPlanDetail;
