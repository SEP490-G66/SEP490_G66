import { useState } from "react";
import { toast } from "react-toastify";
import ConfirmActionDialog from "@/components/billing/ConfirmActionDialog";
import useAutosave from "@/hooks/useAutosave";
import { confirmTreatmentPlan, rejectTreatmentPlan, saveTreatmentPlan } from "@/services/examinationService";
import { planSummary, servicePrice, validatePlan } from "@/utils/examination";
import { formatNumber, getClinicToday } from "@/utils/format";
import PlanServiceList from "@/components/examination/PlanServiceList";
import PlanSummaryCard from "@/components/examination/PlanSummaryCard";
import StepBlockedCard from "@/components/examination/StepBlockedCard";
import useExamDraft from "@/hooks/useExamDraft";

const NO_SERVICE_HINT = "Chưa có dịch vụ nào trong kế hoạch. Thêm dịch vụ từ danh mục để lập kế hoạch.";

// The patient agreed: the plan is shown read-only, "Sửa kế hoạch" opens it again during a visit
const AGREED_STATUSES = ["Approved", "InProgress"];
// The patient did not agree: the plan stays on the visit, read-only
const REJECTED = "Rejected";

// Step 3 "Lập kế hoạch điều trị": sessions of each service to treat, in treatment order, with the summary. The plan starts
// with the booked services; the doctor adds others from record.planCatalog ([{ serviceId, name }]) in every case.
// record.plan is the plan of the visit ({ services, planId?, status? }); every change is saved to the backend
// (treatment plan and its stages) and passed to onPlanChange. record.planTypes: { [serviceId]: [{ id, name, price }] },
// the service's variants offered as "Loại dịch vụ". The plan is checked (validatePlan) before "Hoàn thành", which asks
// the doctor to confirm the patient agreed, then proposes and approves it and goes to the treatment room (onComplete).
// Without a diagnosis (and no plan yet) the step only points back to "Khám & chẩn đoán" (onToDiagnosis).
// draft: the visit header's "Lưu nháp" and status (useExamDraft).
const TreatmentPlanTab = ({ queueId, record, busy = false, onPlanChange, onComplete, onToDiagnosis, draft }) => {
    const [editing, setEditing] = useState(null);
    // An agreed or rejected plan is never autosaved: a change to an agreed plan becomes a new version only when the
    // patient agrees ("Lưu thay đổi")
    const { value: plan, setValue: setPlan, statusText, saveNow } = useAutosave(
        (draft) =>
            editing || AGREED_STATUSES.includes(draft.status) || draft.status === REJECTED
                ? Promise.resolve({ success: true, data: { savedAt: null } })
                : saveTreatmentPlan(queueId, draft),
        record.plan,
        onPlanChange,
    );
    const agreed = AGREED_STATUSES.includes(plan.status);
    const rejected = plan.status === REJECTED;
    const locked = plan.status === "Completed" || rejected || (agreed && !editing);
    const typeOptionsOf = (service) => record.planTypes?.[service.serviceId] ?? [];
    // record.planPrices: { [serviceId]: price } of the services themselves (used when a service has no types)
    const priceOf = (service) => servicePrice(service, typeOptionsOf(service), record.planPrices?.[service.serviceId]);
    // Services shown open; each one opens and closes independently of the others. An agreed plan shows them all.
    const [expandedIds, setExpandedIds] = useState(() =>
        locked ? record.plan.services.map((service) => service.id) : record.plan.services[0] ? [record.plan.services[0].id] : [],
    );
    const toggleService = (id) => setExpandedIds((current) => (current.includes(id) ? current.filter((item) => item !== id) : [...current, id]));
    const [errors, setErrors] = useState(null);
    const [confirming, setConfirming] = useState(false);
    const [rejecting, setRejecting] = useState(false);
    const hasServices = plan.services.length > 0;

    const check = (services) => validatePlan(services, typeOptionsOf, getClinicToday());

    const changeServices = (services) => {
        setPlan({ ...plan, services });
        if (errors) setErrors(check(services));
    };

    // Shows the errors and opens the first service that has one (others stay as they are); true when the plan can be sent.
    const checkPlan = () => {
        const result = check(plan.services);
        setErrors(result);
        if (!result.count) return true;
        const firstWithError = plan.services.find((service) => result.services[service.id] || result.types[service.id] || service.sessions.some((session) => result.sessions[session.id]));
        if (firstWithError) setExpandedIds((current) => (current.includes(firstWithError.id) ? current : [...current, firstWithError.id]));
        toast.error("Kế hoạch còn thông tin chưa nhập hoặc chưa hợp lệ.");
        return false;
    };

    const startEditing = () => {
        setEditing({ before: structuredClone(plan) });
        setExpandedIds(plan.services.map((service) => service.id));
    };

    const cancelEditing = () => {
        setPlan(editing.before);
        setEditing(null);
        setErrors(null);
    };

    const askAgreement = async () => {
        if (locked) {
            onComplete?.(plan);
            return;
        }
        if (!checkPlan()) return;
        if (editing) {
            setConfirming(true);
            return;
        }
        const response = await saveNow();
        if (!response.success) {
            toast.error(response.message || "Chưa lưu được kế hoạch, thử lại sau.");
            return;
        }
        setConfirming(true);
    };

    // The dialog shows its own spinner and cannot be closed while this runs
    const agree = async () => {
        if (editing) {
            const saved = await saveTreatmentPlan(queueId, plan);
            setConfirming(false);
            if (!saved.success) {
                toast.error(saved.message);
                return;
            }
            setEditing(null);
            setErrors(null);
            setPlan(saved.data.plan);
            toast.success("Đã tạo phiên bản mới của kế hoạch điều trị.");
            return;
        }
        const response = await confirmTreatmentPlan(queueId, plan);
        setConfirming(false);
        if (!response.success) {
            toast.error(response.message);
            return;
        }
        setPlan(response.data);
        toast.success(response.message);
        onComplete?.(response.data);
    };

    // "Bệnh nhân không đồng ý": the plan is kept as rejected with the reason; the visit can then end
    const reject = async (reason) => {
        const response = await rejectTreatmentPlan(queueId, plan, reason);
        setRejecting(false);
        if (!response.success) {
            toast.error(response.message);
            return;
        }
        setErrors(null);
        setPlan(response.data);
        setExpandedIds(response.data.services.map((service) => service.id));
        toast.success(response.message);
    };

    const status = !hasServices
        ? NO_SERVICE_HINT
        : rejected
          ? `Kế hoạch ${plan.code ?? ""} bệnh nhân không đồng ý · chỉ xem`
          : locked
          ? `Kế hoạch ${plan.code ?? ""} đã được bệnh nhân đồng ý · chỉ xem`
          : editing
            ? `Đang sửa kế hoạch ${plan.code ?? ""} · chưa lưu`
            : errors?.count
            ? `${statusText} · Còn ${errors.count} thông tin chưa nhập hoặc chưa hợp lệ`
            : statusText;
    const sessionCount = plan.services.reduce((total, service) => total + service.sessions.length, 0);

    useExamDraft(draft, saveNow, status);

    if (!plan.planId && !record.exam.diagnoses.length) {
        return (
            <StepBlockedCard
                title="Chưa có chẩn đoán"
                text="Ghi nhận ít nhất 1 chẩn đoán trước khi lập kế hoạch điều trị."
                actionLabel="Về Khám & chẩn đoán"
                onAction={onToDiagnosis}
            />
        );
    }

    return (
        <>
            {rejected && (
                <p role="status" className="alert alert-warning">
                    Bệnh nhân không đồng ý kế hoạch này{plan.rejectReason ? ` · Lý do: ${plan.rejectReason}` : ""}.
                </p>
            )}
            {agreed && !editing && (
                <div role="status" className="alert alert-info flex flex-wrap items-center gap-3">
                    <span className="min-w-0 flex-1">Bệnh nhân đã đồng ý kế hoạch này. Nếu có phát sinh, bấm Sửa kế hoạch để tạo phiên bản mới; buổi đã làm giữ ở bản cũ.</span>
                    <button type="button" className="btn btn-secondary h-9" disabled={busy} onClick={startEditing}>
                        Sửa kế hoạch
                    </button>
                </div>
            )}
            {editing && (
                <p role="status" className="alert alert-warning">
                    Đang sửa kế hoạch đã được đồng ý. Bấm Lưu thay đổi khi bệnh nhân đồng ý để tạo phiên bản mới; bản cũ được giữ lại.
                </p>
            )}
            <div className="grid grid-cols-1 items-start gap-5 lg:grid-cols-[minmax(0,1fr)_18.75rem]">
                {/* An agreed plan is shown with every field and button turned off */}
                <div className="flex min-w-0 flex-col gap-4">
                    <fieldset disabled={locked} className="m-0 min-w-0 border-0 p-0">
                        <PlanServiceList
                            services={plan.services}
                            catalog={record.planCatalog ?? []}
                            typeOptionsOf={typeOptionsOf}
                            priceOf={priceOf}
                            expandedIds={expandedIds}
                            errors={errors}
                            onToggle={toggleService}
                            onChange={changeServices}
                            onAdd={(service) => setExpandedIds((current) => [...current, service.id])}
                        />
                    </fieldset>
                    {/* Saving asks the doctor to confirm the patient agreed, then the plan is followed in "Điều trị" */}
                    {!locked && (
                        <div className="flex flex-wrap justify-end gap-2">
                            {!editing && (
                                <button type="button" className="btn btn-secondary" disabled={busy || !hasServices} onClick={() => setRejecting(true)}>
                                    Bệnh nhân không đồng ý
                                </button>
                            )}
                            {editing && (
                                <button type="button" className="btn btn-secondary" disabled={busy} onClick={cancelEditing}>
                                    Huỷ sửa
                                </button>
                            )}
                            <button type="button" className="btn btn-primary" disabled={busy || !hasServices} onClick={askAgreement}>
                                {editing ? "Lưu thay đổi" : "Lưu kế hoạch"}
                            </button>
                        </div>
                    )}
                </div>
                <div className="lg:sticky lg:top-4">
                    <PlanSummaryCard services={plan.services} typeOptionsOf={typeOptionsOf} />
                </div>
            </div>
            {confirming && (
                <ConfirmActionDialog
                    title={editing ? "Bệnh nhân đồng ý kế hoạch đã sửa?" : "Bệnh nhân đồng ý kế hoạch điều trị?"}
                    description={`${record.patient.name} · ${sessionCount} buổi`}
                    body={[
                        "Đã trao đổi với bệnh nhân về ",
                        `${sessionCount} buổi điều trị`,
                        ", chi phí dự kiến ",
                        `${formatNumber(planSummary(plan.services).total)} ₫`,
                        editing ? ". Các buổi đã làm giữ ở bản cũ; các buổi còn lại và tiền đã thu chuyển sang phiên bản mới." : ".",
                    ]}
                    closeLabel="Chưa đồng ý"
                    submitLabel="Bệnh nhân đã đồng ý"
                    onClose={() => setConfirming(false)}
                    onSubmit={agree}
                />
            )}
            {rejecting && (
                <ConfirmActionDialog
                    title="Bệnh nhân không đồng ý kế hoạch?"
                    description={`${record.patient.name} · ${sessionCount} buổi`}
                    body={["Ghi nhận bệnh nhân ", "không đồng ý", " kế hoạch điều trị này."]}
                    reasonLabel="Lý do"
                    reasonPlaceholder="VD: chi phí cao, muốn suy nghĩ thêm"
                    closeLabel="Quay lại"
                    submitLabel="Xác nhận"
                    danger
                    onClose={() => setRejecting(false)}
                    onSubmit={reject}
                />
            )}
        </>
    );
};

export default TreatmentPlanTab;
