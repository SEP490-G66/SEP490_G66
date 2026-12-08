import { useEffect, useState } from "react";
import { toast } from "react-toastify";
import useAutosave from "@/hooks/useAutosave";
import useExamDraft from "@/hooks/useExamDraft";
import { completeTreatmentSession, doSessionToday, isTodaySessionStarted, saveTreatmentDraft } from "@/services/examinationService";
import { currentTreatmentSessionId, planSessionList, upcomingPlanSessions } from "@/utils/examination";
import { formatCurrency, getClinicToday } from "@/utils/format";
import { GENERIC_ERROR_MESSAGE } from "@/utils/messages";
import ExamReferenceCard from "@/components/examination/ExamReferenceCard";
import FollowUpCard from "@/components/examination/FollowUpCard";
import SessionInvoiceCard from "@/components/examination/SessionInvoiceCard";
import StepBlockedCard from "@/components/examination/StepBlockedCard";
import TreatmentItemDeleteDialog from "@/components/examination/TreatmentItemDeleteDialog";
import TreatmentItemDialog from "@/components/examination/TreatmentItemDialog";
import TreatmentItemTable from "@/components/examination/TreatmentItemTable";
import TreatmentNoteCard from "@/components/examination/TreatmentNoteCard";
import TreatmentProgressCard from "@/components/examination/TreatmentProgressCard";
import TreatmentSessionCard from "@/components/examination/TreatmentSessionCard";

// Draft to start from: today's session picked (the procedures are typed by the doctor, nothing is filled in from the plan)
const initialDraftOf = ({ plan, treatment }) => ({
    ...treatment,
    sessionId: currentTreatmentSessionId(plan, treatment),
});

// A saved plan; only then can its sessions be carried out
const SAVED_STATUSES = ["Approved", "InProgress", "Completed"];

const BACK_TO_PLAN = "Quay lại Lập kế hoạch điều trị";

// Step 4 "Điều trị": today's session of the plan. Left: the session (plan, service, planned content), the visit's exam and
// diagnoses for reference, the procedures done (procedure, unit, quantity, unit price, amount) and the result with a note.
// Right: the plan's progress, the session's cost (planned, actual, difference) and, after the last session, the follow-up day.
// record.treatment is the saved draft; changes are saved automatically (the session's stage is started on the first
// change, then its procedures, result and note saved) and passed to onTreatmentChange.
// "Hoàn thành buổi điều trị" completes the session's stage (onPlanChange gets the new plan) then onComplete (the
// prescription). It does not end the visit: "Kết thúc lượt khám" does.
// draft: the visit header's "Lưu nháp" and autosave status (useExamDraft).
// A session not started yet is first confirmed with "Thực hiện buổi này hôm nay": it is paid before it is done, so an
// unpaid one sends the patient to the desk (onSentToDesk) and the patient comes back to the queue once it is paid.
const TreatmentTab = ({ queueId, record, busy = false, onTreatmentChange, onPlanChange, onEditPlan, onComplete, onSentToDesk, draft: visitDraft }) => {
    const [initialDraft] = useState(() => initialDraftOf(record));
    const {
        value: draft,
        setValue: setDraft,
        statusText,
        saveNow,
    } = useAutosave((value) => saveTreatmentDraft(queueId, value), initialDraft, onTreatmentChange);
    // Today's session is picked at once: the page gets it, so "Kết thúc lượt khám" counts it
    useEffect(() => {
        onTreatmentChange?.(initialDraft);
        // once, with the draft the step opened with
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, []);
    const [dialog, setDialog] = useState(null); // { type: "add" | "edit" | "delete", item? }
    const [working, setWorking] = useState(false); // while "Hoàn thành buổi điều trị" runs
    const [itemsError, setItemsError] = useState(null);
    const [pickerKey, setPickerKey] = useState(0);
    const [confirmed, setConfirmed] = useState(() => isTodaySessionStarted(initialDraft.sessionId));
    const [confirming, setConfirming] = useState(false);

    const doToday = async () => {
        setConfirming(true);
        const response = await doSessionToday(queueId, draft.sessionId);
        setConfirming(false);
        if (!response.success) {
            toast.error(response.message ?? GENERIC_ERROR_MESSAGE);
            return;
        }
        if (response.data.awaitingPayment) {
            toast.success(
                `Bệnh nhân ra quầy thanh toán ${formatCurrency(response.data.amount)} cho buổi điều trị này. Trả xong bệnh nhân sẽ vào lại hàng chờ.`,
            );
            onSentToDesk?.();
            return;
        }
        setConfirmed(true);
    };

    const typeOptionsOf = (service) => record.planTypes?.[service.serviceId] ?? [];
    // The service's type ("Điều trị tủy răng"), else its own name
    const titleOf = (service) =>
        typeOptionsOf(service).find((option) => option.id === service.typeId)?.name ?? record.planNames?.[service.serviceId] ?? service.name;

    const setItems = (items) => {
        setDraft({ ...draft, items });
        if (items.length) setItemsError(null);
    };

    const saveItem = (item) => {
        if (dialog.type === "add") {
            setItems([
                ...draft.items,
                {
                    ...item,
                    id: `item-${Date.now()}`,
                    createdAt: new Date().toISOString(),
                },
            ]);
            toast.success("Đã thêm thủ thuật.");
        } else {
            setItems(draft.items.map((entry) => (entry.id === item.id ? item : entry)));
            toast.success("Đã lưu thay đổi.");
        }
        setDialog(null);
    };

    const removeItem = () => {
        setItems(draft.items.filter((entry) => entry.id !== dialog.item.id));
        toast.success("Đã xoá thủ thuật.");
        setDialog(null);
    };

    // A failed save keeps everything on screen to try again
    const completeSession = async () => {
        if (!draft.items.length) {
            setItemsError("Thêm ít nhất một thủ thuật đã thực hiện.");
            toast.error("Thêm ít nhất một thủ thuật đã thực hiện.");
            return;
        }
        setWorking(true);
        const response = await completeTreatmentSession(queueId, draft);
        setWorking(false);
        if (!response.success) {
            toast.error(response.message ?? GENERIC_ERROR_MESSAGE);
            if (response.followUpFailed) {
                setDraft({ ...draft, followUp: null });
                setPickerKey((n) => n + 1);
            }
            return;
        }
        toast.success(response.data.status === "Completed" ? "Đã hoàn thành buổi điều trị cuối của kế hoạch." : "Đã hoàn thành buổi điều trị.");
        onPlanChange(response.data);
        onComplete();
    };

    useExamDraft(visitDraft, saveNow, statusText);

    if (!record.plan.planId) {
        return (
            <StepBlockedCard
                title="Chưa lập kế hoạch điều trị"
                text="Lập kế hoạch điều trị cho lượt khám này trước khi ghi nhận điều trị."
                action={
                    <button type="button" className="btn btn-primary" onClick={onEditPlan}>
                        Lập kế hoạch điều trị
                    </button>
                }
            />
        );
    }

    if (!SAVED_STATUSES.includes(record.plan.status)) {
        return (
            <StepBlockedCard
                title="Kế hoạch điều trị chưa được lưu"
                text="Bấm Lưu kế hoạch điều trị ở bước Lập kế hoạch điều trị trước khi thực hiện buổi điều trị."
                actionLabel={BACK_TO_PLAN}
                onAction={onEditPlan}
            />
        );
    }

    const session = planSessionList(record.plan.services).find((entry) => entry.id === draft.sessionId);
    if (!session && record.plan.status === "Completed") {
        return (
            <StepBlockedCard
                title="Kế hoạch điều trị đã hoàn thành"
                text="Tất cả buổi điều trị trong kế hoạch đã được thực hiện. Kê đơn thuốc nếu cần, rồi kết thúc lượt khám."
                actionLabel="Xem kế hoạch"
                onAction={onEditPlan}
            />
        );
    }
    if (!session) {
        return (
            <StepBlockedCard
                title="Không còn buổi điều trị nào trong kế hoạch"
                text="Thêm buổi điều trị ở bước Lập kế hoạch điều trị để thực hiện."
                actionLabel={BACK_TO_PLAN}
                onAction={onEditPlan}
            />
        );
    }

    if (!confirmed) {
        return (
            <StepBlockedCard
                title="Thực hiện buổi điều trị hôm nay?"
                text={`Buổi điều trị phải được thanh toán trước khi làm${Number.isFinite(session.cost) ? ` (${formatCurrency(session.cost)})` : ""}. Nếu chưa trả, bệnh nhân ra quầy thanh toán rồi vào lại hàng chờ.`}
                action={
                    <button type="button" className="btn btn-primary" disabled={busy || confirming} onClick={doToday}>
                        {confirming && <span className="btn-spinner" aria-hidden="true" />}
                        Thực hiện buổi này hôm nay
                    </button>
                }
            />
        );
    }

    const disabled = busy || working;
    const isLastSession = upcomingPlanSessions(record.plan.services, draft.sessionId).length === 0;

    return (
        <>
            <div className="grid grid-cols-1 items-start gap-5 lg:grid-cols-[minmax(0,1fr)_22rem]">
                <div className="flex min-w-0 flex-col gap-5">
                    <TreatmentSessionCard plan={record.plan} session={session} serviceTitle={titleOf(session.service)} onEditPlan={onEditPlan} />
                    <ExamReferenceCard exam={record.exam} />
                    <TreatmentItemTable
                        items={draft.items}
                        error={itemsError}
                        onAdd={() => setDialog({ type: "add" })}
                        onEdit={(item) => setDialog({ type: "edit", item })}
                        onRemove={(item) => setDialog({ type: "delete", item })}
                    />
                    <TreatmentNoteCard result={draft.result} note={draft.note} onChange={(changes) => setDraft({ ...draft, ...changes })} />
                    {/* Completes today's session of the plan (its actual cost goes to the cashier), then the prescription */}
                    <div className="flex justify-end">
                        <button type="button" className="btn btn-primary" disabled={disabled} onClick={completeSession}>
                            {working && <span className="btn-spinner" aria-hidden="true" />}
                            {working ? "Đang lưu…" : "Hoàn thành buổi điều trị"}
                        </button>
                    </div>
                </div>
                <div className="flex min-w-0 flex-col gap-5 lg:sticky lg:top-22">
                    <TreatmentProgressCard plan={record.plan} currentSessionId={draft.sessionId} titleOf={titleOf} />
                    <SessionInvoiceCard estimated={Number.isFinite(session.cost) ? session.cost : null} items={draft.items} />
                    {/* @container: in this narrow column the day strip scrolls sideways, as on a phone */}
                    {isLastSession && (
                        <div className="@container">
                            <FollowUpCard
                                key={pickerKey}
                                value={draft.followUp}
                                booked={record.followUp}
                                doctor={record.doctor}
                                today={getClinicToday()}
                                onChange={(followUp) => setDraft({ ...draft, followUp })}
                            />
                        </div>
                    )}
                </div>
            </div>

            {(dialog?.type === "add" || dialog?.type === "edit") && (
                <TreatmentItemDialog
                    item={dialog.item ?? null}
                    patientName={record.patient.name}
                    subtitle={`${record.patient.name} · Lượt khám ${record.encounterCode}`}
                    onSave={saveItem}
                    onClose={() => setDialog(null)}
                />
            )}
            {dialog?.type === "delete" && <TreatmentItemDeleteDialog item={dialog.item} onConfirm={removeItem} onClose={() => setDialog(null)} />}
        </>
    );
};

export default TreatmentTab;
