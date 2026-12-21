import { useEffect, useRef, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { toast } from "react-toastify";
import DocumentRequestDialog from "@/components/documentRequest/DocumentRequestDialog";
import CalledExamView from "@/components/examination/CalledExamView";
import EndVisitDialog from "@/components/examination/EndVisitDialog";
import ExamVisitHeader from "@/components/examination/ExamVisitHeader";
import ExtendVisitDialog from "@/components/examination/ExtendVisitDialog";
import VisitTime from "@/components/examination/VisitTime";
import NoExamView from "@/components/examination/NoExamView";
import ReferRoomDialog from "@/components/examination/ReferRoomDialog";
import XrayRequestDialog from "@/components/examination/XrayRequestDialog";
import { LIVE_NOTIFICATION_EVENT } from "@/hooks/useLiveNotifications";
import useSession from "@/hooks/useSession";
import { createDocumentRequest, getDocumentRequests } from "@/services/documentRequestService";
import {
    QUEUE_TYPE,
    attendPatient,
    endExamination,
    extendVisit,
    finalizePrescription,
    getExamRecord,
    getExamWorkspace,
    markAbsent,
    referToMinorSurgery,
    requestXray,
    saveFollowUpDate,
    saveMedicalHistory,
    startExamination,
} from "@/services/examinationService";
import { getClinicToday } from "@/utils/format";
import { GENERIC_ERROR_MESSAGE, QUEUE_STATUS } from "@/utils/messages";
import { DOCTOR_EXAM_STEP_PATHS, ROUTES, getDoctorExamStepRoute } from "@/utils/routes";
import ClinicalExamTab from "./tab/ClinicalExamTab";
import PatientRecordTab from "./tab/PatientRecordTab";
import PrescriptionTab from "./tab/PrescriptionTab";
import TreatmentPlanTab from "./tab/TreatmentPlanTab";
import TreatmentTab from "./tab/TreatmentTab";

const STEP = { HISTORY: 0, EXAM: 1, PLAN: 2, TREATMENT: 3, PRESCRIPTION: 4 };

// Page title of each step (Figma); the sidebar's "Khám & Điều trị" opens EXAM … PRESCRIPTION, the header's
// "Hồ sơ bệnh án" opens HISTORY.
const STEP_TITLES = {
    [STEP.HISTORY]: "Lập hồ sơ bệnh án",
    [STEP.EXAM]: "Khám & chẩn đoán",
    [STEP.PLAN]: "Phương án điều trị",
    [STEP.TREATMENT]: "Điều trị",
    [STEP.PRESCRIPTION]: "Kê đơn thuốc",
};

// "2026-11-02" -> "02/11/2026"

// The tabs of a visit (index = STEP). Each tab is a component in ./tab; render gets what the frame shares: the queue
// item, the record, busy, the record updaters (on*Change), goTo(step), draft (the header's save hook and autosave status).
const EXAM_TABS = {
    [STEP.HISTORY]: ({ item, record, busy, handlers, goTo }) => (
        <PatientRecordTab
            queueId={item.id}
            record={record}
            busy={busy}
            onHistoryChange={handlers.onHistoryChange}
            onNext={async (history) => {
                await saveMedicalHistory(item.id, history);
                handlers.onHistoryChange(history);
                goTo(STEP.EXAM);
            }}
        />
    ),
    [STEP.EXAM]: ({ item, record, busy, handlers, onReload, draft }) => (
        <ClinicalExamTab queueId={item.id} record={record} busy={busy} onExamChange={handlers.onExamChange} onXraySent={onReload} draft={draft} />
    ),
    [STEP.PLAN]: ({ item, record, busy, handlers, goTo, draft }) => (
        <TreatmentPlanTab
            queueId={item.id}
            record={record}
            busy={busy}
            onPlanChange={handlers.onPlanChange}
            onComplete={() => goTo(STEP.TREATMENT)}
            onToDiagnosis={() => goTo(STEP.EXAM)}
            draft={draft}
        />
    ),
    [STEP.TREATMENT]: ({ item, record, busy, handlers, goTo, draft }) => (
        <TreatmentTab
            queueId={item.id}
            record={record}
            busy={busy}
            onTreatmentChange={handlers.onTreatmentChange}
            onPlanChange={handlers.onPlanChange}
            onEditPlan={() => goTo(STEP.PLAN)}
            onComplete={() => goTo(STEP.PRESCRIPTION)}
            draft={draft}
        />
    ),
    [STEP.PRESCRIPTION]: ({ item, record, busy, handlers, draft }) => (
        <PrescriptionTab
            queueId={item.id}
            record={record}
            busy={busy}
            onPrescriptionChange={handlers.onPrescriptionChange}
            draft={draft}
        />
    ),
};

// Patient in the room: the one being examined, else the one present, else the one called. Others are called in from
// "Hàng chờ". Minor surgery rows are served on "Hàng chờ", not here.
const IN_ROOM = [QUEUE_STATUS.IN_EXAMINATION, QUEUE_STATUS.ATTENDED, QUEUE_STATUS.CALLED];
const patientInRoom = (queue) => {
    const exams = queue.filter((item) => item.queueType !== QUEUE_TYPE.MINOR_SURGERY);
    return IN_ROOM.map((status) => exams.find((item) => item.status === status)).find(Boolean) ?? null;
};

// Exam in progress (Figma): the step title, the patient header with "Kết thúc lượt khám", then the step. Steps save by
// themselves (autosave); there is no "Lưu nháp" button, so a manual save cannot race the autosave.
// The step comes from the URL (/doctor/examination/<step>, DOCTOR_EXAM_STEP_PATHS) so the sidebar opens it; none = Khám & chẩn đoán.
// Steps are open in any order; a step that needs an earlier one shows why (no diagnosis yet, no plan yet).
const InExamView = ({ shown, item, record, busy, handlers, onEnd, onReload }) => {
    const navigate = useNavigate();
    // The shown tab registers its "save now" here and reports its autosave status
    const saveRef = useRef(null);
    const [status, setStatus] = useState("");
    const draft = { saveRef, onStatus: setStatus };

    const goTo = (step) => {
        navigate(getDoctorExamStepRoute(step));
        window.scrollTo({ top: 0, behavior: "smooth" });
    };

    // "Chỉ định chuyển phòng": null | "room" (pick the room) | "imaging" (the X-ray order)
    const [refer, setRefer] = useState(null);
    const [referring, setReferring] = useState(false);
    const { userName } = useSession();

    // What is being typed in the step is saved first: the patient leaves the room
    const sendToImaging = async (request) => {
        setReferring(true);
        await saveRef.current?.();
        const response = await requestXray(item.id, request);
        setReferring(false);
        if (!response.success) {
            toast.error(response.message ?? GENERIC_ERROR_MESSAGE);
            return;
        }
        toast.success(response.message);
        setRefer(null);
        onReload();
    };

    // "Yêu cầu tài liệu": the patient uploads it from the medical book; the requests and files are listed in "Hồ sơ bệnh án"
    const [askingDocument, setAskingDocument] = useState(false);
    const [sendingDocument, setSendingDocument] = useState(false);
    const sendDocumentRequest = async (request) => {
        setSendingDocument(true);
        const response = await createDocumentRequest(item.id, request);
        setSendingDocument(false);
        if (!response.success) {
            toast.error(response.message ?? GENERIC_ERROR_MESSAGE);
            return;
        }
        toast.success(`${response.message} Theo dõi ở mục Hồ sơ bệnh án.`);
        setAskingDocument(false);
    };

    // The patient of this visit uploaded a document the doctor asked for: a small notice while the visit is open
    // (the notification is for a request; only one of this patient's is shown here)
    const queueId = item.id;
    useEffect(() => {
        const onNotification = async (event) => {
            const notification = event.detail;
            if (notification?.referenceType !== "DocumentRequest" || notification.title !== "Bệnh nhân đã nộp tài liệu") return;
            const response = await getDocumentRequests(queueId);
            const request = response.success ? response.data.requests.find((entry) => String(entry.id) === String(notification.referenceId)) : null;
            if (request) toast.info("Bệnh nhân đã gửi tài liệu.");
        };
        window.addEventListener(LIVE_NOTIFICATION_EVENT, onNotification);
        return () => window.removeEventListener(LIVE_NOTIFICATION_EVENT, onNotification);
    }, [queueId]);

    // "Gia hạn" (BR-SCH-10): only a booked visit has a time to extend
    const [extending, setExtending] = useState(false);
    const [savingExtension, setSavingExtension] = useState(false);
    const saveExtension = async (request) => {
        setSavingExtension(true);
        const response = await extendVisit(item.id, request);
        setSavingExtension(false);
        if (!response.success) {
            toast.error(response.message ?? GENERIC_ERROR_MESSAGE);
            return;
        }
        toast.success(response.message);
        setExtending(false);
        onReload();
    };

    // "Kết thúc khám & chuyển tiểu phẫu": like "Kết thúc lượt khám" (the step is saved, the prescription finalized), then
    // the patient goes to the minor surgery room's queue
    const sendToSurgery = async (request) => {
        setReferring(true);
        await saveRef.current?.();
        const finalized = await finalizePrescription(item.id, record.prescription);
        if (!finalized.success) {
            setReferring(false);
            toast.error(finalized.message ?? GENERIC_ERROR_MESSAGE);
            return;
        }
        const response = await referToMinorSurgery(item.id, request);
        setReferring(false);
        if (!response.success) {
            toast.error(response.message ?? GENERIC_ERROR_MESSAGE);
            return;
        }
        toast.success(response.message);
        navigate(ROUTES.DOCTOR_QUEUE);
    };

    return (
        <>
            <ExamVisitHeader
                name={record.patient.name}
                services={record.services}
                status={status}
                timing={
                    <VisitTime
                        slotStart={item.slotStart}
                        slotEnd={item.slotEnd}
                        startedAt={item.startedAt}
                        elapsedSeconds={item.elapsedSeconds}
                        runningSince={item.runningSince}
                    />
                }
                actions={
                    <>
                        <button type="button" className="btn btn-secondary" disabled={busy || referring} onClick={() => setRefer("room")}>
                            Chỉ định chuyển phòng
                        </button>
                        {/* "Lập hồ sơ bệnh án" has its own button next to the list of requests */}
                        {shown !== STEP.HISTORY && (
                            <button type="button" className="btn btn-secondary" disabled={busy} onClick={() => setAskingDocument(true)}>
                                Yêu cầu tài liệu
                            </button>
                        )}
                        {shown !== STEP.HISTORY && (
                            <Link to={getDoctorExamStepRoute(STEP.HISTORY)} className="btn btn-secondary">
                                Hồ sơ bệnh án
                            </Link>
                        )}
                        {item.slotEnd && (
                            <button type="button" className="btn btn-secondary" disabled={busy} onClick={() => setExtending(true)}>
                                Gia hạn
                            </button>
                        )}
                        <button type="button" className="btn btn-primary" disabled={busy} onClick={onEnd}>
                            Kết thúc lượt khám
                        </button>
                    </>
                }
            />
            {/* key: each step starts with its own draft and status */}
            <div key={shown} className="flex flex-col gap-5">
                {EXAM_TABS[shown]({ item, record, busy, handlers, goTo, onReload, draft })}
            </div>
            {extending && (
                <ExtendVisitDialog
                    appointmentId={item.id}
                    patientName={record.patient.name}
                    slot={`${item.slotStart}–${item.slotEnd}`}
                    busy={savingExtension}
                    onSubmit={saveExtension}
                    onClose={() => setExtending(false)}
                />
            )}
            {refer === "room" && (
                <ReferRoomDialog
                    patientName={record.patient.name}
                    busy={referring}
                    onImaging={() => setRefer("imaging")}
                    onSurgery={sendToSurgery}
                    onClose={() => setRefer(null)}
                />
            )}
            {askingDocument && (
                <DocumentRequestDialog
                    subtitle={record.patient.name}
                    busy={sendingDocument}
                    onSubmit={sendDocumentRequest}
                    onClose={() => setAskingDocument(false)}
                />
            )}
            {refer === "imaging" && (
                <XrayRequestDialog
                    patient={record.patient}
                    doctorName={userName}
                    busy={referring}
                    onSubmit={sendToImaging}
                    onClose={() => setRefer(null)}
                />
            )}
        </>
    );
};

const ExaminationPage = () => {
    const { "*": stepPath } = useParams();
    const requested = DOCTOR_EXAM_STEP_PATHS.indexOf(stepPath);
    const shown = requested >= 0 ? requested : STEP.EXAM;
    const [workspace, setWorkspace] = useState(null);
    const [loadFailed, setLoadFailed] = useState(false);
    const [record, setRecord] = useState(null); // { id, data, failed }
    const [busy, setBusy] = useState(false);
    const [ending, setEnding] = useState(false);
    const [version, setVersion] = useState(0);

    useEffect(() => {
        let alive = true;
        getExamWorkspace().then((response) => {
            if (!alive) return;
            setLoadFailed(!response.success);
            if (response.success) setWorkspace(response.data);
        });
        return () => {
            alive = false;
        };
    }, [version]);

    const queue = workspace?.queue ?? [];
    const selected = patientInRoom(queue);
    const selectedId = selected?.id ?? null;

    useEffect(() => {
        if (selectedId == null) return undefined;
        let cancelled = false;
        getExamRecord(selectedId).then((response) => {
            if (!cancelled) setRecord({ id: selectedId, data: response.success ? response.data : null, failed: !response.success });
        });
        return () => {
            cancelled = true;
        };
    }, [selectedId]);

    const recordReady = record?.id === selectedId && record.data;

    // Runs a queue action and shows the new queue; true when it worked
    const runAction = async (action, id) => {
        setBusy(true);
        const response = await action(id);
        setBusy(false);
        if (!response.success) {
            toast.error(response.message ?? GENERIC_ERROR_MESSAGE);
            return false;
        }
        if (response.message) toast.success(response.message);
        if (response.data?.queue) setWorkspace(response.data);
        return true;
    };

    // Keeps the page's copy of the record in sync with the drafts edited in the steps.
    const updateRecord = (key) => (value) => setRecord((current) => (current?.data ? { ...current, data: { ...current.data, [key]: value } } : current));
    const recordHandlers = {
        onHistoryChange: updateRecord("history"),
        onExamChange: updateRecord("exam"),
        onPlanChange: updateRecord("plan"),
        onTreatmentChange: updateRecord("treatment"),
        onPrescriptionChange: updateRecord("prescription"),
    };

    // "Kết thúc lượt khám": the follow-up day is saved (the front desk is notified), then the prescription is finalized
    // (the visit cannot end on a draft with medicines), then the visit ends
    const endVisit = async (followUpDate) => {
        setBusy(true);
        const current = (record.data.treatment.followUp ?? null)?.date ?? null;
        if (followUpDate !== undefined && followUpDate !== current) {
            const saved = await saveFollowUpDate(selected.id, followUpDate);
            if (!saved.success) {
                setBusy(false);
                toast.error(saved.message ?? GENERIC_ERROR_MESSAGE);
                return;
            }
            recordHandlers.onTreatmentChange({ ...record.data.treatment, followUp: followUpDate ? { date: followUpDate } : null });
        }
        const finalized = await finalizePrescription(selected.id, record.data.prescription);
        setBusy(false);
        if (!finalized.success) {
            toast.error(finalized.message ?? GENERIC_ERROR_MESSAGE);
            return;
        }
        if (await runAction(endExamination, selected.id)) setEnding(false);
    };

    const renderMain = () => {
        if (loadFailed) return <p role="alert" className="alert alert-danger">{GENERIC_ERROR_MESSAGE}</p>;
        if (!workspace) return <div className="skeleton h-64 rounded-lg" aria-hidden="true" />;
        if (!selected) {
            const waiting = queue.filter((item) => item.status === QUEUE_STATUS.WAITING || item.status === QUEUE_STATUS.SKIPPED);
            return <NoExamView waitingCount={waiting.length} />;
        }
        if (selected.status === QUEUE_STATUS.CALLED || selected.status === QUEUE_STATUS.ATTENDED) {
            return (
                <CalledExamView
                    item={selected}
                    busy={busy}
                    onAttend={() => runAction(attendPatient, selected.id)}
                    onAbsent={() => runAction(markAbsent, selected.id)}
                    onStart={() => runAction(startExamination, selected.id)}
                />
            );
        }
        if (record?.id === selectedId && record.failed) return <p role="alert" className="alert alert-danger">Không tải được hồ sơ của bệnh nhân này.</p>;
        if (!recordReady) return <div className="skeleton h-64 rounded-lg" aria-hidden="true" />;
        return (
            <InExamView
                key={selected.id}
                shown={shown}
                item={selected}
                record={record.data}
                busy={busy}
                handlers={recordHandlers}
                onEnd={() => setEnding(true)}
                onReload={() => setVersion((current) => current + 1)}
            />
        );
    };

    const data = recordReady ? record.data : null;
    // An agreed plan with a session still to do: its earliest session is the patient's next visit (no follow-up asked)
    const nextSession = (() => {
        const plan = data?.plan;
        if (!plan || (plan.status !== "Approved" && plan.status !== "InProgress")) return null;
        const pending = (plan.services ?? []).flatMap((service) =>
            service.sessions.filter((session) => session.status !== "done").map((session) => ({ service: service.name, title: session.title, date: session.date })),
        );
        if (!pending.length) return null;
        return pending.sort((a, b) => (a.date || "9999").localeCompare(b.date || "9999"))[0];
    })();

    return (
        <section className="flex min-w-0 flex-col gap-5" aria-label="Khám bệnh">
            <h1 className="page-title">{STEP_TITLES[shown]}</h1>
            {renderMain()}
            {ending && data && (
                <EndVisitDialog
                    patientName={data.patient.name}
                    queueNumber={selected.queueNumber}
                    summary={{
                        diagnoses: data.exam.diagnoses.length,
                        treatments: data.treatment.items.length,
                        medicines: data.prescription.items.length,
                    }}
                    followUp={data.treatment.followUp ?? null}
                    booked={data.followUp ?? null}
                    nextSession={nextSession}
                    today={getClinicToday()}
                    busy={busy}
                    onConfirm={endVisit}
                    onClose={() => setEnding(false)}
                />
            )}
        </section>
    );
};

export default ExaminationPage;
