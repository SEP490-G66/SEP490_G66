import { useEffect, useState } from "react";
import { toast } from "react-toastify";
import useAutosave from "@/hooks/useAutosave";
import useExamDraft from "@/hooks/useExamDraft";
import { completeTreatmentSession, doSessionToday, isTodaySessionStarted, saveTreatmentDraft, setSessionExamFee } from "@/services/examinationService";
import { EMPTY_TREATMENT_DRAFT } from "@/utils/data/mockExamination";
import { currentTreatmentSessionId, planSessionList, todayTreatmentSessions } from "@/utils/examination";
import { formatCurrency, getClinicToday } from "@/utils/format";
import { GENERIC_ERROR_MESSAGE } from "@/utils/messages";
import NextSessionDateDialog from "@/components/examination/NextSessionDateDialog";
import SessionExamFeeOption from "@/components/examination/SessionExamFeeOption";
import StepBlockedCard from "@/components/examination/StepBlockedCard";
import TreatmentItemDeleteDialog from "@/components/examination/TreatmentItemDeleteDialog";
import TreatmentItemDialog from "@/components/examination/TreatmentItemDialog";
import TreatmentItemTable from "@/components/examination/TreatmentItemTable";
import TreatmentNoteCard from "@/components/examination/TreatmentNoteCard";
import { TreatmentProgress } from "@/components/examination/TreatmentProgress";
import TreatmentSessionCard from "@/components/examination/TreatmentSessionCard";

// Draft to start from: today's session picked (the procedures are typed by the doctor, nothing is filled in from the plan)
const initialDraftOf = ({ plan, treatment }) => ({
    ...treatment,
    sessionId: currentTreatmentSessionId(plan, treatment),
});

// A saved plan; only then can its sessions be carried out
const SAVED_STATUSES = ["Approved", "InProgress", "Completed"];

const BACK_TO_PLAN = "Quay lại Phương án điều trị";

// Step 4 "Điều trị": today's session of the plan (plan, service, planned content, the plan's progress), the procedures
// done with the session's cost under them (its share of the plan, the extras, what is charged) and a note. On a visit
// booked for the session, whether its exam fee is collected (not by default; saved at once).
// record.treatment is the saved draft; changes are saved automatically (the session's stage is started on the first
// change, then its procedures and note saved) and passed to onTreatmentChange.
// "Hoàn thành buổi điều trị" completes the session's stage (onPlanChange gets the new plan) then onComplete (the
// prescription). It does not end the visit: "Kết thúc lượt khám" does.
// draft: the visit header's save hook and autosave status (useExamDraft).
// A session not started yet is first confirmed with "Thực hiện buổi này hôm nay": it links the session to this visit; the
// session is paid at the end of the visit, after it is done.
// A session already started in this visit (confirmed, or something saved for it) opens directly, also after a reload.
const TreatmentTab = ({ queueId, record, busy = false, onTreatmentChange, onPlanChange, onEditPlan, onComplete, draft: visitDraft }) => {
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
    const [askNextDate, setAskNextDate] = useState(null); // the service's next session, while its date is asked for
    const [confirmed, setConfirmed] = useState(() => isTodaySessionStarted(queueId, initialDraft.sessionId));
    // Phí khám of a visit booked for a plan session (null otherwise): shown ticked as soon as it is clicked, back on failure
    const [examFee, setExamFee] = useState(record.examFee ?? null);
    const [examFeeBusy, setExamFeeBusy] = useState(false);
    const changeExamFee = async (charge) => {
        const before = examFee;
        setExamFee({ ...examFee, charge });
        setExamFeeBusy(true);
        const response = await setSessionExamFee(examFee.appointmentId, charge);
        setExamFeeBusy(false);
        if (!response.success) {
            setExamFee(before);
            toast.error(response.message || GENERIC_ERROR_MESSAGE);
        }
    };
    const [confirming, setConfirming] = useState(false);

    const doToday = async () => {
        setConfirming(true);
        const response = await doSessionToday(queueId, draft.sessionId);
        setConfirming(false);
        if (!response.success) {
            toast.error(response.message ?? GENERIC_ERROR_MESSAGE);
            return;
        }
        setConfirmed(true);
    };

    // Another service of today's work: its own procedures and note (the one being done is finished or still empty)
    const switchTo = (sessionId, force = false) => {
        if (sessionId === draft.sessionId) return;
        if (!force && draft.items.length) {
            toast.error("Hoàn thành việc đang làm (hoặc xoá thủ thuật đã ghi) trước khi chuyển sang việc khác.");
            return;
        }
        setDraft({ ...structuredClone(EMPTY_TREATMENT_DRAFT), followUp: draft.followUp, sessionId });
        setConfirmed(isTodaySessionStarted(queueId, sessionId));
        setItemsError(null);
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

    // The service's session after today's (null when today's is its last): its planned date is set when today's is done
    const nextOfService = (current) => {
        const sessions = planSessionList(record.plan.services).filter((entry) => entry.service.id === current.service.id);
        return sessions.find((entry) => entry.number > current.number && entry.status !== "done") ?? null;
    };

    // A failed save keeps everything on screen to try again
    const completeSession = async () => {
        if (!draft.items.length) {
            setItemsError("Thêm ít nhất một thủ thuật đã thực hiện.");
            toast.error("Thêm ít nhất một thủ thuật đã thực hiện.");
            return;
        }
        // The service has a session after today's with no planned date yet: today's is not completed, the doctor adds the
        // date in the plan first (NextSessionDateDialog)
        const current = planSessionList(record.plan.services).find((entry) => entry.id === draft.sessionId);
        const following = current ? nextOfService(current) : null;
        if (following && !(following.date && following.date >= getClinicToday())) {
            setAskNextDate(following);
            return;
        }
        setWorking(true);
        const response = await completeTreatmentSession(queueId, draft);
        setWorking(false);
        setAskNextDate(null);
        if (!response.success) {
            toast.error(response.message ?? GENERIC_ERROR_MESSAGE);
            return;
        }
        onPlanChange(response.data);
        // Other services planned are done in the same visit: the next one opens, the prescription when none is left
        const left = todayTreatmentSessions(response.data.services ?? [], getClinicToday()).filter((entry) => entry.status !== "done");
        if (left.length) {
            toast.success(`Đã hoàn thành. Làm tiếp: ${titleOf(left[0].service)}, hoặc chuyển sang Kê đơn thuốc.`);
            switchTo(left[0].id, true);
            return;
        }
        toast.success(response.data.status === "Completed" ? "Đã hoàn thành buổi điều trị cuối của phương án." : "Đã hoàn thành buổi điều trị.");
        onComplete();
    };

    useExamDraft(visitDraft, saveNow, statusText);

    // What a procedure is picked from: the services in use (not the check-up nor imaging) with their types and prices
    const procedureServices = (record.planCatalog ?? []).map((entry) => ({
        id: entry.serviceId,
        name: entry.name,
        price: record.planPrices?.[entry.serviceId] ?? 0,
        types: record.planTypes?.[entry.serviceId] ?? [],
    }));

    return renderBody();

    function renderBody() {
    if (!record.plan.planId) {
        return (
            <StepBlockedCard
                title="Chưa lập phương án điều trị"
                text="Lập phương án điều trị cho lượt khám này trước khi ghi nhận điều trị."
                action={
                    <button type="button" className="btn btn-primary" onClick={onEditPlan}>
                        Lập phương án điều trị
                    </button>
                }
            />
        );
    }

    if (!SAVED_STATUSES.includes(record.plan.status)) {
        return (
            <StepBlockedCard
                title="Phương án điều trị chưa được lưu"
                text="Bấm Lưu phương án điều trị ở bước Phương án điều trị trước khi thực hiện buổi điều trị."
                actionLabel={BACK_TO_PLAN}
                onAction={onEditPlan}
            />
        );
    }

    const session = planSessionList(record.plan.services).find((entry) => entry.id === draft.sessionId);
    if (!session && record.plan.status === "Completed") {
        return (
            <StepBlockedCard
                title="Phương án điều trị đã hoàn thành"
                text="Tất cả buổi điều trị trong phương án đã được thực hiện. Kê đơn thuốc nếu cần, rồi kết thúc lượt khám."
                actionLabel="Xem phương án"
                onAction={onEditPlan}
            />
        );
    }
    if (!session) {
        return (
            <StepBlockedCard
                title="Không còn buổi điều trị nào trong phương án"
                text="Thêm buổi điều trị ở bước Phương án điều trị để thực hiện."
                actionLabel={BACK_TO_PLAN}
                onAction={onEditPlan}
            />
        );
    }

    if (session.status === "done") {
        return (
            <StepBlockedCard
                title={`Đã hoàn thành: ${titleOf(session.service)} · buổi ${session.number}/${session.sessionCount}`}
                text="Chuyển sang Kê đơn thuốc."
            />
        );
    }

    if (!confirmed) {
        return (
            <StepBlockedCard
                title="Thực hiện buổi điều trị hôm nay?"
                text={`Chi phí buổi điều trị${Number.isFinite(session.cost) ? ` ${formatCurrency(session.cost)}` : ""}. Bệnh nhân thanh toán khi kết thúc lượt khám, sau khi làm xong.`}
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

    return (
        <>
            <div>
                <div className="flex min-w-0 flex-col gap-5">
                    <TreatmentSessionCard
                        plan={record.plan}
                        session={session}
                        serviceTitle={titleOf(session.service)}
                        doneOn={session.actualDate || getClinicToday()}
                        onEditPlan={onEditPlan}
                    >
                        <TreatmentProgress plan={record.plan} currentSessionId={draft.sessionId} titleOf={titleOf} />
                    </TreatmentSessionCard>
                    <TreatmentItemTable
                        items={draft.items}
                        session
                        share={Number.isFinite(session.cost) ? session.cost : null}
                        totalLabel="Tổng phát sinh"
                        error={itemsError}
                        onAdd={() => setDialog({ type: "add" })}
                        onEdit={(item) => setDialog({ type: "edit", item })}
                        onRemove={(item) => setDialog({ type: "delete", item })}
                    />
                    {examFee && <SessionExamFeeOption examFee={examFee} busy={examFeeBusy} onChange={changeExamFee} />}
                    <TreatmentNoteCard note={draft.note} onChange={(changes) => setDraft({ ...draft, ...changes })} />
                    {/* Completes today's session of the plan (its actual cost goes to the cashier), then the prescription */}
                    <div className="flex justify-end">
                        <button type="button" className="btn btn-primary" disabled={disabled} onClick={completeSession}>
                            {working && <span className="btn-spinner" aria-hidden="true" />}
                            {working ? "Đang lưu…" : "Hoàn thành buổi điều trị"}
                        </button>
                    </div>
                </div>
            </div>

            {(dialog?.type === "add" || dialog?.type === "edit") && (
                <TreatmentItemDialog
                    item={dialog.item ?? null}
                    patientName={record.patient.name}
                    subtitle={`${record.patient.name} · Lượt khám ${record.encounterCode}`}
                    session
                    services={procedureServices}
                    onSave={saveItem}
                    onClose={() => setDialog(null)}
                />
            )}
            {askNextDate && (
                <NextSessionDateDialog
                    next={askNextDate}
                    onEditPlan={() => {
                        setAskNextDate(null);
                        onEditPlan();
                    }}
                    onClose={() => setAskNextDate(null)}
                />
            )}
            {dialog?.type === "delete" && <TreatmentItemDeleteDialog item={dialog.item} onConfirm={removeItem} onClose={() => setDialog(null)} />}
        </>
    );
    }
};

export default TreatmentTab;
