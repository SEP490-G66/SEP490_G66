import { useState } from "react";
import { toast } from "react-toastify";
import useAutosave from "@/hooks/useAutosave";
import { confirmTreatmentPlan, saveTreatmentPlan } from "@/services/examinationService";
import { servicePrice, validatePlan } from "@/utils/examination";
import { getClinicToday } from "@/utils/format";
import PlanConsentDialog from "@/components/examination/PlanConsentDialog";
import PlanServiceList from "@/components/examination/PlanServiceList";
import PlanSummaryCard from "@/components/examination/PlanSummaryCard";
import StepBlockedCard from "@/components/examination/StepBlockedCard";
import useExamDraft from "@/hooks/useExamDraft";

const NO_SERVICE_HINT = "Chưa có dịch vụ nào trong kế hoạch. Thêm dịch vụ từ danh mục để lập kế hoạch.";

// A saved plan (the one to follow): shown read-only, "Sửa kế hoạch" opens it again during a visit
const SAVED_STATUSES = ["Approved", "InProgress"];
// A plan an earlier version of the screen recorded as not agreed by the patient: only shown
const REJECTED = "Rejected";

// Step 3 "Lập kế hoạch điều trị": the services the doctor decides to treat after the examination, their sessions in
// treatment order, and the summary. The plan is talked over with the patient in the room; on save the doctor ticks the
// services the patient agreed to (PlanConsentDialog), the others are recorded as refused. A new plan starts from the booked services as a suggestion; the doctor changes it freely.
// record.plan is the plan of the visit ({ services, planId?, status? }). Changes are autosaved as a draft (and on "Lưu nháp");
// "Lưu kế hoạch điều trị" checks the plan (validatePlan), saves it as the plan to follow and goes to the treatment step
// (onComplete). A saved plan is changed with "Sửa kế hoạch": "Lưu thay đổi" saves a new version.
// record.planTypes: { [serviceId]: [{ id, name, price }] } the service's types; record.planPrices: { [serviceId]: price }
// of the services without types; record.planNames: { [serviceId]: name }; record.planCatalog / planCatalogFailed: the
// services that can be added. Without a diagnosis (and no plan yet) the step only points back (onToDiagnosis).
// draft: the visit header's save hook (useExamDraft); this step has its own "Lưu nháp" next to its save button.
const TreatmentPlanTab = ({ queueId, record, busy = false, onPlanChange, onComplete, onToDiagnosis, draft }) => {
    const [editing, setEditing] = useState(null);
    // A saved plan is never autosaved: a change to it becomes a new version only on "Lưu thay đổi"
    const { value: plan, setValue: setPlan, statusText, saving: draftSaving, saveNow } = useAutosave(
        (current) =>
            editing || SAVED_STATUSES.includes(current.status) || current.status === REJECTED
                ? Promise.resolve({ success: true, data: { savedAt: null } })
                : saveTreatmentPlan(queueId, current),
        record.plan,
        onPlanChange,
    );
    const saved = SAVED_STATUSES.includes(plan.status);
    const rejected = plan.status === REJECTED;
    const locked = plan.status === "Completed" || rejected || (saved && !editing);
    const typeOptionsOf = (service) => record.planTypes?.[service.serviceId] ?? [];
    const priceOf = (service) => servicePrice(service, typeOptionsOf(service), record.planPrices?.[service.serviceId]);
    const groupNameOf = (service) => record.planNames?.[service.serviceId] ?? service.name;
    // The type's name ("Điều trị tủy răng"), else the service's
    const titleOf = (service) => typeOptionsOf(service).find((option) => option.id === service.typeId)?.name ?? groupNameOf(service);
    // Services shown open; each one opens and closes independently of the others. A saved plan shows them all.
    const [expandedIds, setExpandedIds] = useState(() =>
        locked ? record.plan.services.map((service) => service.id) : record.plan.services[0] ? [record.plan.services[0].id] : [],
    );
    const toggleService = (id) => setExpandedIds((current) => (current.includes(id) ? current.filter((item) => item !== id) : [...current, id]));
    const [errors, setErrors] = useState(null);
    const [submitting, setSubmitting] = useState(false);
    const [asking, setAsking] = useState(false);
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

    // "Lưu nháp": what is on screen is saved now; a failed save keeps everything on screen
    const saveDraft = async () => {
        const response = await saveNow();
        if (response.success) toast.success("Đã lưu nháp.");
        else toast.error(response.message || "Chưa lưu được nháp, thử lại sau.");
    };

    // "Lưu kế hoạch điều trị" / "Lưu thay đổi". A failed save keeps everything on screen to try again.
    const savePlan = async () => {
        if (!checkPlan()) return;
        if (editing) {
            setSubmitting(true);
            const response = await saveTreatmentPlan(queueId, plan);
            setSubmitting(false);
            if (!response.success) {
                toast.error(response.message || "Chưa lưu được kế hoạch, thử lại sau.");
                return;
            }
            setEditing(null);
            setErrors(null);
            setPlan(response.data.plan);
            toast.success("Đã lưu phiên bản mới của kế hoạch điều trị.");
            return;
        }
        setAsking(true);
    };

    // The services the patient agreed to are ticked in PlanConsentDialog; the plan is saved with them only
    const savePlanWithConsent = async (acceptedServiceIds) => {
        setSubmitting(true);
        const draftSaved = await saveNow();
        if (!draftSaved.success) {
            setSubmitting(false);
            toast.error(draftSaved.message || "Chưa lưu được kế hoạch, thử lại sau.");
            return;
        }
        const response = await confirmTreatmentPlan(queueId, plan, acceptedServiceIds);
        setSubmitting(false);
        if (!response.success) {
            toast.error(response.message || "Chưa lưu được kế hoạch, thử lại sau.");
            return;
        }
        setAsking(false);
        setErrors(null);
        setPlan(response.data);
        toast.success(response.message);
        onComplete?.(response.data);
    };

    const status = !hasServices
        ? NO_SERVICE_HINT
        : rejected
          ? `Kế hoạch ${plan.code ?? ""} · chỉ xem`
          : locked
            ? `Kế hoạch ${plan.code ?? ""} đã lưu · chỉ xem`
            : editing
              ? `Đang sửa kế hoạch ${plan.code ?? ""} · chưa lưu`
              : errors?.count
                ? `${statusText} · Còn ${errors.count} thông tin chưa nhập hoặc chưa hợp lệ`
                : statusText;
    const working = busy || submitting;

    // The header's other actions save what is typed first; the status is shown next to this step's own buttons
    useExamDraft(draft, saveNow, "");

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
                    Kế hoạch này đã được ghi nhận là bệnh nhân không đồng ý{plan.rejectReason ? ` · Lý do: ${plan.rejectReason}` : ""}.
                </p>
            )}
            {saved && !editing && (
                <div role="status" className="alert alert-info flex flex-wrap items-center gap-3">
                    <span className="min-w-0 flex-1">Kế hoạch điều trị đã được lưu. Nếu có phát sinh, bấm Sửa kế hoạch để tạo phiên bản mới; buổi đã làm giữ ở bản cũ.</span>
                    <button type="button" className="btn btn-secondary h-9" disabled={busy} onClick={startEditing}>
                        Sửa kế hoạch
                    </button>
                </div>
            )}
            {editing && (
                <p role="status" className="alert alert-warning">
                    Đang sửa kế hoạch đã lưu. Bấm Lưu thay đổi để tạo phiên bản mới; bản cũ được giữ lại.
                </p>
            )}
            <div className="grid grid-cols-1 items-start gap-5 lg:grid-cols-[minmax(0,1fr)_18.75rem]">
                {/* A saved plan is shown with every field and button turned off */}
                <div className="flex min-w-0 flex-col gap-4">
                    <fieldset disabled={locked} className="m-0 min-w-0 border-0 p-0">
                        <PlanServiceList
                            services={plan.services}
                            catalog={record.planCatalog ?? []}
                            catalogFailed={Boolean(record.planCatalogFailed)}
                            typeOptionsOf={typeOptionsOf}
                            priceOf={priceOf}
                            groupNameOf={groupNameOf}
                            expandedIds={expandedIds}
                            errors={errors}
                            onToggle={toggleService}
                            onChange={changeServices}
                            onAdd={(service) => setExpandedIds((current) => [...current, service.id])}
                        />
                    </fieldset>
                    <div className="flex flex-wrap items-center justify-end gap-2">
                        <p role="status" className="mr-auto min-w-0 text-caption text-muted">
                            {status}
                        </p>
                        {locked ? (
                            saved && (
                                <button type="button" className="btn btn-primary" disabled={busy} onClick={() => onComplete?.(plan)}>
                                    Sang bước Điều trị
                                </button>
                            )
                        ) : editing ? (
                            <>
                                <button type="button" className="btn btn-secondary" disabled={working} onClick={cancelEditing}>
                                    Huỷ sửa
                                </button>
                                <button type="button" className="btn btn-primary" disabled={working || !hasServices} onClick={savePlan}>
                                    {submitting ? "Đang lưu…" : "Lưu thay đổi"}
                                </button>
                            </>
                        ) : (
                            <>
                                <button type="button" className="btn btn-secondary" disabled={working} onClick={saveDraft}>
                                    {draftSaving && !submitting ? "Đang lưu nháp…" : "Lưu nháp"}
                                </button>
                                <button type="button" className="btn btn-primary" disabled={working || !hasServices} onClick={savePlan}>
                                    {submitting ? "Đang lưu…" : "Lưu kế hoạch điều trị"}
                                </button>
                            </>
                        )}
                    </div>
                </div>
                <div className="lg:sticky lg:top-22">
                    <PlanSummaryCard services={plan.services} titleOf={titleOf} />
                </div>
            </div>
            {asking && (
                <PlanConsentDialog
                    services={plan.services}
                    titleOf={titleOf}
                    busy={submitting}
                    onClose={() => setAsking(false)}
                    onConfirm={savePlanWithConsent}
                />
            )}
        </>
    );
};

export default TreatmentPlanTab;
