import { useState } from "react";
import { Inbox } from "lucide-react";
import { Link } from "react-router-dom";
import { toast } from "react-toastify";
import Modal from "@/components/ui/Modal";
import PageHeader from "@/components/ui/PageHeader";
import PageLoadState from "@/components/ui/PageLoadState";
import ListFooter from "@/components/ui/ListFooter";
import useAsync from "@/hooks/useAsync";
import usePagedList from "@/hooks/usePagedList";
import { DOCTOR_DECISION, decideChangeRequest, getWaitingDoctorRequests } from "@/services/appointmentChangeRequestService";
import { cx } from "@/utils/cx";
import { formatDate, formatDateTime } from "@/utils/format";
import { getDoctorPatientRoute } from "@/utils/routes";

const TITLE_ID = "doctor-stop-requests-title";
const NOTE_ID = "stop-request-note";
const NOTE_MAX = 500;
const STAGE = { DONE: "Completed", CANCELLED: "Cancelled", IN_PROGRESS: "InProgress" };
const PLAN = { COMPLETED: "Completed", CANCELLED: "Cancelled" };

const DECISIONS = [
    { value: DOCTOR_DECISION.KEEP_SESSION, label: "Giữ buổi điều trị", hint: "Đã tư vấn, bệnh nhân đồng ý tiếp tục. Lễ tân xếp lại lịch." },
    { value: DOCTOR_DECISION.CANCEL_SESSION, label: "Huỷ buổi này", hint: "Chỉ huỷ buổi này. Các buổi khác giữ nguyên." },
    { value: DOCTOR_DECISION.STOP_PLAN, label: "Ngừng toàn bộ kế hoạch", hint: "Huỷ mọi buổi chưa làm. Các buổi đã làm giữ nguyên." },
];
const PLAN_OUTCOMES = [
    { value: PLAN.COMPLETED, label: "Hoàn thành kế hoạch", hint: "Mục tiêu điều trị đã đạt, không cần buổi này." },
    { value: PLAN.CANCELLED, label: "Ngừng điều trị", hint: "Bệnh nhân không tiếp tục phần điều trị còn lại." },
];

const STAGE_BADGES = {
    [STAGE.DONE]: { label: "Hoàn thành", badge: "badge-success" },
    [STAGE.CANCELLED]: { label: "Đã huỷ", badge: "badge-danger" },
    [STAGE.IN_PROGRESS]: { label: "Đang làm", badge: "badge-info" },
};
const PLAN_BADGES = {
    InProgress: { label: "Đang thực hiện", badge: "badge-info" },
    Approved: { label: "Đã duyệt", badge: "badge-info" },
    [PLAN.COMPLETED]: { label: "Hoàn thành", badge: "badge-success" },
    [PLAN.CANCELLED]: { label: "Đã huỷ", badge: "badge-danger" },
};

const isOpen = (status) => status !== STAGE.DONE && status !== STAGE.CANCELLED;

// The plan as it would be after the decision: which sessions are cancelled and the plan's status
const preview = (request, decision, planOutcome) => {
    const sessionId = request.treatmentPlanStageId;
    const stages = request.planStages.map((stage) => {
        const cancelled =
            (decision === DOCTOR_DECISION.CANCEL_SESSION && stage.id === sessionId) || (decision === DOCTOR_DECISION.STOP_PLAN && isOpen(stage.status) && stage.status !== STAGE.IN_PROGRESS);
        return { ...stage, status: cancelled ? STAGE.CANCELLED : stage.status, changed: cancelled };
    });
    const lastSession = decision === DOCTOR_DECISION.CANCEL_SESSION && !request.planStages.some((stage) => stage.id !== sessionId && isOpen(stage.status));
    const planStatus = decision === DOCTOR_DECISION.STOP_PLAN ? PLAN.CANCELLED : lastSession ? (planOutcome ?? request.planStatus) : request.planStatus;
    return { stages, lastSession, planStatus };
};

const Choice = ({ name, options, value, onChange, disabled }) => (
    <div className="flex flex-col gap-2">
        {options.map((option) => (
            <label key={option.value} className={cx("flex cursor-pointer gap-3 rounded-lg border px-3 py-2.5", value === option.value ? "border-primary bg-primary-softer" : "border-border")}>
                <input type="radio" name={name} className="mt-1" checked={value === option.value} disabled={disabled} onChange={() => onChange(option.value)} />
                <span>
                    <span className="block font-semibold text-ink">{option.label}</span>
                    <span className="block text-body-sm text-muted">{option.hint}</span>
                </span>
            </label>
        ))}
    </div>
);

const DecideDialog = ({ request, onClose, onDone }) => {
    const [decision, setDecision] = useState(DOCTOR_DECISION.KEEP_SESSION);
    const [planOutcome, setPlanOutcome] = useState(null);
    const [note, setNote] = useState("");
    const [error, setError] = useState(null);
    const [busy, setBusy] = useState(false);
    const result = preview(request, decision, planOutcome);
    const planBadge = PLAN_BADGES[result.planStatus];

    const submit = async (event) => {
        event.preventDefault();
        if (result.lastSession && !planOutcome) {
            setError("Đây là buổi cuối cùng còn lại: chọn kế hoạch hoàn thành hay ngừng điều trị.");
            return;
        }
        if (!note.trim()) {
            setError("Nhập kết quả đánh giá và tư vấn.");
            document.getElementById(NOTE_ID)?.focus();
            return;
        }
        setBusy(true);
        const response = await decideChangeRequest(request.id, { decision, note, planOutcome: result.lastSession ? planOutcome : null });
        setBusy(false);
        if (!response.success) {
            setError(response.message);
            return;
        }
        toast.success(response.message);
        onDone();
    };

    return (
        <Modal title="Xử lý yêu cầu ngừng buổi điều trị" description={`${request.patientName} · ${request.planName ?? ""}`} size="lg" onClose={onClose} closeDisabled={busy}>
            <form noValidate onSubmit={submit} className="mt-5 grid gap-6 md:grid-cols-[minmax(0,1.1fr)_minmax(0,1fr)]">
                <div className="flex flex-col gap-4">
                    <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-body-sm">
                        <dt className="text-muted">Buổi</dt>
                        <dd className="font-medium text-ink">
                            Buổi {request.stageNumber}/{request.totalStages} · {request.visitTitle}
                        </dd>
                        <dt className="text-muted">Lịch hẹn</dt>
                        <dd className="font-medium text-ink">Đã huỷ{request.visitDate ? ` (${formatDate(request.visitDate)})` : ""}</dd>
                        <dt className="text-muted">Lý do bệnh nhân</dt>
                        <dd className="font-medium text-ink">{request.reason}</dd>
                    </dl>
                    <fieldset className="field">
                        <legend className="label label-required">Phương án xử lý</legend>
                        <Choice
                            name="decision"
                            options={DECISIONS}
                            value={decision}
                            disabled={busy}
                            onChange={(value) => {
                                setDecision(value);
                                setError(null);
                            }}
                        />
                    </fieldset>
                    {result.lastSession && (
                        <fieldset className="field">
                            <legend className="label label-required">Buổi cuối cùng còn lại, kế hoạch sẽ</legend>
                            <Choice
                                name="plan-outcome"
                                options={PLAN_OUTCOMES}
                                value={planOutcome}
                                disabled={busy}
                                onChange={(value) => {
                                    setPlanOutcome(value);
                                    setError(null);
                                }}
                            />
                        </fieldset>
                    )}
                    <div className="field">
                        <label htmlFor={NOTE_ID} className="label label-required">
                            Kết quả đánh giá và tư vấn
                        </label>
                        <textarea
                            id={NOTE_ID}
                            rows={3}
                            maxLength={NOTE_MAX}
                            className="input h-auto min-h-20 py-2"
                            value={note}
                            onChange={(event) => {
                                setNote(event.target.value);
                                setError(null);
                            }}
                        />
                    </div>
                    {error && (
                        <p role="alert" className="error-text">
                            {error}
                        </p>
                    )}
                </div>
                <div className="flex flex-col gap-2">
                    <p className="label">Kế hoạch sau khi xử lý</p>
                    {planBadge && (
                        <p className="text-body-sm text-muted">
                            Trạng thái kế hoạch: <span className={cx("badge", planBadge.badge)}>{planBadge.label}</span>
                        </p>
                    )}
                    <ul className="flex flex-col gap-2">
                        {result.stages.map((stage) => {
                            const badge = STAGE_BADGES[stage.status] ?? { label: "Chưa làm", badge: "badge-neutral" };
                            return (
                                <li key={stage.id} className={cx("flex items-center justify-between gap-3 rounded-lg border px-3 py-2", stage.changed ? "border-danger-solid/40" : "border-border")}>
                                    <span className={cx("text-body-sm", stage.status === STAGE.CANCELLED ? "text-muted line-through" : "font-semibold text-ink")}>
                                        Buổi {stage.stageNumber}
                                        {stage.stageName ? ` · ${stage.stageName}` : ""}
                                    </span>
                                    <span className={cx("badge shrink-0", badge.badge)}>{badge.label}</span>
                                </li>
                            );
                        })}
                    </ul>
                </div>
                <div className="modal-actions -mx-6 border-t border-border px-6 pt-4 md:col-span-2">
                    <button type="button" className="btn btn-secondary" disabled={busy} onClick={onClose}>
                        Đóng
                    </button>
                    <button type="submit" className="btn btn-primary" disabled={busy}>
                        {busy && <span className="btn-spinner" aria-hidden="true" />}
                        Xác nhận
                    </button>
                </div>
            </form>
        </Modal>
    );
};

// "Yêu cầu ngừng điều trị": patients who do not want a treatment session any more. The front desk has cancelled the
// visit; the doctor in charge keeps the session, cancels it, or stops the plan.
const DoctorStopRequestsPage = () => {
    const [version, setVersion] = useState(0);
    const [deciding, setDeciding] = useState(null);
    const state = useAsync(() => getWaitingDoctorRequests(), [version]);
    const status = state.loading ? "loading" : state.error || !state.value?.success ? "failed" : "ready";
    const rows = status === "ready" ? state.value.data : [];
    const list = usePagedList(rows);
    const reload = () => setVersion((current) => current + 1);

    return (
        <>
            <PageHeader id={TITLE_ID} title="Yêu cầu ngừng điều trị" description="Bệnh nhân không muốn làm tiếp một buổi điều trị. Lịch hẹn đã được lễ tân huỷ; bác sĩ đánh giá và quyết định." />
            <PageLoadState status={status} onRetry={reload} />
            {status === "ready" &&
                (rows.length === 0 ? (
                    <div className="flex flex-col items-center gap-2 rounded-xl border border-dashed border-border-strong bg-canvas px-6 py-14 text-center">
                        <span className="grid size-12 place-items-center rounded-full bg-surface-tint text-muted">
                            <Inbox className="size-6" aria-hidden="true" />
                        </span>
                        <p className="font-semibold text-ink">Không có yêu cầu nào chờ bạn xử lý</p>
                    </div>
                ) : (
                    <div className="flex flex-col gap-4">
                        <ul className="flex flex-col gap-3" aria-labelledby={TITLE_ID}>
                            {list.rows.map((request) => (
                                <li key={request.id} className="grid gap-4 rounded-xl border border-border bg-canvas p-4 lg:grid-cols-[minmax(0,14rem)_minmax(0,1fr)_auto] lg:items-center">
                                    <div className="min-w-0">
                                        <Link to={getDoctorPatientRoute(request.patientId)} className="font-semibold text-ink hover:text-primary">
                                            {request.patientName}
                                        </Link>
                                        <p className="num text-caption text-muted">{request.patientCode}</p>
                                    </div>
                                    <div className="min-w-0 text-body-sm">
                                        <p className="font-semibold text-ink">
                                            Buổi {request.stageNumber}/{request.totalStages} · {request.visitTitle}
                                        </p>
                                        <p className="text-muted">{request.planName}</p>
                                        <p className="mt-1 text-ink">
                                            <span className="text-muted">Lý do:</span> {request.reason}
                                        </p>
                                        {request.handledAt && <p className="text-caption text-muted">Lễ tân gửi lúc {formatDateTime(request.handledAt)}</p>}
                                    </div>
                                    <button type="button" className="btn btn-primary" onClick={() => setDeciding(request)}>
                                        Xử lý
                                    </button>
                                </li>
                            ))}
                        </ul>
                        <div className="text-body-sm text-muted">
                            <ListFooter list={list} label="Phân trang yêu cầu ngừng điều trị" />
                        </div>
                    </div>
                ))}
            {deciding && (
                <DecideDialog
                    request={deciding}
                    onClose={() => setDeciding(null)}
                    onDone={() => {
                        setDeciding(null);
                        reload();
                    }}
                />
            )}
        </>
    );
};

export default DoctorStopRequestsPage;
