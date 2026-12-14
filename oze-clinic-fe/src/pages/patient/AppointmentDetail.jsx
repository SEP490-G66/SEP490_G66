import { useEffect, useEffectEvent, useRef, useState } from "react";
import { ChevronLeft, ChevronRight, Phone, RefreshCw } from "lucide-react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { toast } from "react-toastify";
import AppointmentNextStep from "@/components/appointment/AppointmentNextStep";
import CancelAppointmentModal from "@/components/appointment/CancelAppointmentModal";
import RescheduleAppointmentModal from "@/components/appointment/RescheduleAppointmentModal";
import DashboardSection from "@/components/dashboard/DashboardSection";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import StatusBadge from "@/components/ui/StatusBadge";
import useAsync from "@/hooks/useAsync";
import { LIVE_NOTIFICATION_EVENT } from "@/hooks/useLiveNotifications";
import { getMyAppointmentDetail } from "@/services/appointmentService";
import { cx } from "@/utils/cx";
import { formatClock, formatDate, formatTime, formatWeekday } from "@/utils/format";
import { APPOINTMENT_STATUS, CLINIC_ADDRESS, EXAMINATION_STATUS, GENERIC_ERROR_MESSAGE, NOTIFICATION_TEXT, PATIENT_APPOINTMENT_STATUS, QUEUE_STATUS } from "@/utils/messages";
import {
    IMAGING_QUEUE_BADGE,
    PATIENT_QUEUE_BADGE,
    PATIENT_QUEUE_ENABLED,
    PATIENT_QUEUE_STATE,
    formatQueueNumber,
    getPatientQueueState,
    getQueueAnnouncement,
    getQueueAnnouncementKey,
    getPeopleAheadText,
    isInClinic,
} from "@/utils/patientQueue";
import { ROUTES, getMedicalRecordDetailRoute } from "@/utils/routes";
import { serverNow } from "@/services/clinicTimeService";
import useClinicHotline from "@/hooks/useClinicHotline";

const APPOINTMENT_ID_PATTERN = /^[1-9]\d{0,17}$/;
const NOT_FOUND_TOAST_ID = "appointment-not-found";
const DEFAULT_TITLE = "Chi tiết lịch hẹn";
const EMPTY_VALUE = "—";
const BACK_LABEL = "Quay lại Lịch hẹn sắp tới";
const FINISHED_EXAMINATION_STATUSES = [EXAMINATION_STATUS.COMPLETED, EXAMINATION_STATUS.LOCKED];
const CLOSED_STATUSES = [APPOINTMENT_STATUS.CANCELLED, APPOINTMENT_STATUS.NO_SHOW];
const MOBILE_ACTION_CLASS = "col-span-2 min-h-11 md:min-h-0";
const CHANGE_ACTION_CLASS = "min-h-11 md:min-h-0";
// The patient changes a booking online only while it waits for confirmation; once confirmed only the front desk changes it
const CHANGEABLE_STATUSES = [APPOINTMENT_STATUS.PENDING];
const MODAL = { CANCEL: "cancel", RESCHEDULE: "reschedule" };

const TEXT = {
    CHANGE_TITLE: "Đổi hoặc hủy lịch",
    CHANGE_HINT: "Bạn có thể tự đổi hoặc hủy lịch trước khi lễ tân xác nhận. Cần hỗ trợ, vui lòng gọi lễ tân.",
    CHANGE_HINT_CONFIRMED: "Lịch hẹn đã được xác nhận. Muốn đổi hoặc hủy lịch, vui lòng gọi lễ tân.",
    ARRANGED_HINT: "Lịch này do phòng khám sắp xếp. Muốn đổi hoặc hủy, hãy gửi yêu cầu ở trang Lịch hẹn sắp tới hoặc gọi lễ tân.",
    ARRANGED_LINK: "Gửi yêu cầu đổi hoặc hủy",
    CANCEL: "Hủy lịch",
    RESCHEDULE: "Đổi lịch",
    CALL_RECEPTION: "Gọi lễ tân",
    AFTER_TITLE: "Sau buổi khám",
    RESULT_TITLE: "Kết quả khám",
    RESULT_TEXT: "Chẩn đoán, đơn thuốc, hẹn tái khám",
    PAYMENT_TITLE: "Thanh toán",
    PAYMENT_TEXT: "Hóa đơn và số tiền còn lại",
    SUPPORT_TITLE: "Cần hỗ trợ?",
    SUPPORT_IN_CLINIC: "Đang ở phòng khám: hỏi trực tiếp lễ tân tại quầy.",
    SUPPORT_CLOSED: "Gọi hotline nếu bạn cần hỏi về lịch hẹn này.",
    CALL: "Gọi",
    QUEUE_NUMBER: "Số thứ tự",
    ROOM: "Phòng",
    QUEUE_STATE: "Trạng thái",
    PEOPLE_AHEAD: "Người trước bạn",
    NO_QUEUE_VALUE: "Chưa có – hỏi lễ tân",
    NO_ROOM_VALUE: "Chưa xếp phòng – bạn sẽ được báo khi gọi số",
    IMAGING_NUMBER: "Số chụp phim",
    IMAGING_NUMBER_PENDING: "Lễ tân sẽ báo khi gọi",
    IMAGING_ROOM: "Phòng chụp phim",
    IMAGING_ROOM_PENDING: "Lễ tân sẽ chỉ phòng khi gọi số",
    EXAM_NUMBER: "Số khám",
    EXAM_NUMBER_NOTE: "Dùng lại sau khi chụp",
    UPDATED_AT: (time) => `Cập nhật lúc ${time}`,
    UPDATE_FAILED: "Chưa cập nhật được",
    REFRESH_LABEL: "Cập nhật số thứ tự",
    REFRESH_SUCCESS: "Đã cập nhật số thứ tự.",
    REFRESH_FAILED: (time) => `Chưa cập nhật được. Số đang hiện là số lúc ${time}.`,
};

const POLL_INTERVAL_MS = { [APPOINTMENT_STATUS.CHECKED_IN]: 15_000, [APPOINTMENT_STATUS.IN_SERVICE]: 30_000 };

const PEOPLE_AHEAD_STATES = [PATIENT_QUEUE_STATE.WAITING, PATIENT_QUEUE_STATE.SKIPPED];

const isPlainObject = (value) => value !== null && typeof value === "object" && !Array.isArray(value);

const toDetailResource = ({ loading, error, value }) => {
    if (loading) return { loading: true, failed: false, notFound: false, detail: null };
    if (!error && value?.success === true && value.data === null) return { loading: false, failed: false, notFound: true, detail: null };
    const failed = Boolean(error) || value?.success !== true || !isPlainObject(value.data) || !isPlainObject(value.data.appointment);
    return { loading: false, failed, notFound: false, detail: failed ? null : value.data };
};

const getInfoItems = (appointment) => {
    const items = [
        { label: "Dịch vụ", value: appointment.serviceName },
        { label: "Bác sĩ", value: appointment.doctorName || "Phòng khám sắp xếp" },
        { label: "Ngày khám", value: [formatWeekday(appointment.appointmentDate), formatDate(appointment.appointmentDate)].filter(Boolean).join(", "), numeric: true },
        { label: "Giờ khám", value: formatTime(appointment.timeSlotStart), numeric: true },
        { label: "Cơ sở", value: CLINIC_ADDRESS },
    ];
    if (appointment.status === APPOINTMENT_STATUS.CANCELLED) items.push({ label: "Lý do hủy", value: appointment.cancellationReason });
    const checkInAt = isInClinic(appointment) ? formatClock(appointment.checkInAt) : "";
    if (checkInAt) items.push({ label: "Báo có mặt lúc", value: checkInAt, numeric: true });
    if (!PATIENT_QUEUE_ENABLED && isInClinic(appointment) && appointment.roomName) items.push({ label: TEXT.ROOM, value: appointment.roomName });
    return items;
};

const getResultRoute = (appointment) =>
    appointment.examinationId != null && FINISHED_EXAMINATION_STATUSES.includes(appointment.examinationStatus)
        ? getMedicalRecordDetailRoute(appointment.examinationId)
        : ROUTES.MEDICAL_RECORD;

const BigNumber = ({ value, success = false }) => (
    <span className={cx("num font-heading text-heading-2 font-bold", success ? "text-success" : "text-primary")}>{value}</span>
);

const Pending = ({ children }) => <span className="text-muted">{children}</span>;

const getQueueCells = (appointment, state) => {
    const queue = appointment.queue;
    const queueNumber = formatQueueNumber(queue?.queueNumber);
    if (state === PATIENT_QUEUE_STATE.NO_QUEUE) return [{ label: TEXT.QUEUE_NUMBER, value: <span className="text-warning">{TEXT.NO_QUEUE_VALUE}</span> }];
    const stateCell = { label: TEXT.QUEUE_STATE, value: <StatusBadge status={state} labels={PATIENT_QUEUE_BADGE} /> };
    if (!queueNumber) return [stateCell];
    if (state === PATIENT_QUEUE_STATE.IMAGING) {
        const imaging = queue.imaging;
        const imagingNumber = formatQueueNumber(imaging.queueNumber);
        return [
            { label: TEXT.IMAGING_NUMBER, value: imagingNumber ? <BigNumber value={imagingNumber} /> : <Pending>{TEXT.IMAGING_NUMBER_PENDING}</Pending> },
            { label: TEXT.IMAGING_ROOM, value: imaging.roomName || <Pending>{TEXT.IMAGING_ROOM_PENDING}</Pending> },
            {
                label: TEXT.QUEUE_STATE,
                value: <StatusBadge status={imaging.status === QUEUE_STATUS.CALLED ? QUEUE_STATUS.CALLED : QUEUE_STATUS.WAITING} labels={IMAGING_QUEUE_BADGE} />,
            },
            {
                label: TEXT.EXAM_NUMBER,
                value: (
                    <>
                        <span className="num">{queueNumber}</span>
                        <span className="block text-caption text-muted">{TEXT.EXAM_NUMBER_NOTE}</span>
                    </>
                ),
            },
        ];
    }
    const cells = [
        { label: TEXT.QUEUE_NUMBER, value: <BigNumber value={queueNumber} success={state === PATIENT_QUEUE_STATE.CALLED} /> },
        { label: TEXT.ROOM, value: queue.roomName || <Pending>{TEXT.NO_ROOM_VALUE}</Pending> },
        stateCell,
    ];
    const peopleAhead = PEOPLE_AHEAD_STATES.includes(state) ? getPeopleAheadText(queue.peopleAhead) : null;
    if (peopleAhead) cells.push({ label: TEXT.PEOPLE_AHEAD, value: <span className="num">{peopleAhead}</span> });
    return cells;
};

const QueueStrip = ({ appointment }) => {
    const state = PATIENT_QUEUE_ENABLED ? getPatientQueueState(appointment) : null;
    if (!state) return null;
    const cells = getQueueCells(appointment, state);
    return (
        <div className="rounded-md bg-surface-tint px-4 py-4">
            <dl className={cx("grid gap-x-6 gap-y-4", cells.length > 2 ? "grid-cols-2 lg:grid-cols-4" : "grid-cols-2")}>
                {cells.map((cell) => (
                    <div key={cell.label} className="min-w-0">
                        <dt className="text-caption text-muted">{cell.label}</dt>
                        <dd className="mt-1 text-body-md text-ink">{cell.value}</dd>
                    </div>
                ))}
            </dl>
        </div>
    );
};

const RefreshStatus = ({ updatedAt, refreshError, onRefresh }) => (
    <span className={cx("num inline-flex items-center gap-1 text-caption", refreshError ? "text-warning" : "text-muted")}>
        {refreshError ? TEXT.UPDATE_FAILED : TEXT.UPDATED_AT(updatedAt)}
        <button type="button" className="btn btn-secondary btn-icon size-8" aria-label={TEXT.REFRESH_LABEL} onClick={onRefresh}>
            <RefreshCw aria-hidden="true" className="size-4" />
        </button>
    </span>
);

const LoadingState = () => (
    <div aria-busy="true">
        <div aria-hidden="true" className="flex flex-col gap-6">
            <div className="flex flex-wrap items-center gap-3">
                <div className="skeleton h-8 w-64" />
                <div className="skeleton h-6 w-24" />
            </div>
            <div className="skeleton h-16 w-full" />
            <div className="grid items-start gap-6 lg:grid-cols-3">
                <div className="skeleton h-72 lg:col-span-2" />
                <div className="skeleton h-40" />
            </div>
        </div>
    </div>
);

const ErrorState = ({ onRetry }) => (
    <div className="card-app empty-state py-16">
        <p className="empty-state-title">Không thể tải lịch hẹn</p>
        <p className="empty-state-text">{GENERIC_ERROR_MESSAGE}</p>
        <button type="button" className="btn btn-primary mt-4" onClick={onRetry}>
            Thử lại
        </button>
    </div>
);

const getHeaderActions = (appointment, onOpen) => {
    if (CLOSED_STATUSES.includes(appointment.status)) {
        return (
            <Link to={ROUTES.BOOK_APPOINTMENT} className={`btn btn-primary ${MOBILE_ACTION_CLASS}`}>
                Đặt lịch mới
            </Link>
        );
    }
    // Only a visit the patient booked is changed online; one the clinic arranged goes through a change request (BE refuses it too)
    if (CHANGEABLE_STATUSES.includes(appointment.status) && appointment.bookedByPatient) {
        return (
            <>
                <button
                    type="button"
                    className={`btn btn-secondary text-danger hover:border-danger-solid hover:text-danger ${CHANGE_ACTION_CLASS}`}
                    onClick={() => onOpen(MODAL.CANCEL)}
                >
                    {TEXT.CANCEL}
                </button>
                <button type="button" className={`btn btn-primary ${CHANGE_ACTION_CLASS}`} onClick={() => onOpen(MODAL.RESCHEDULE)}>
                    {TEXT.RESCHEDULE}
                </button>
            </>
        );
    }
    return null;
};

const HotlineButton = ({ label = TEXT.CALL }) => {
    const hotline = useClinicHotline();
    if (!hotline) return null;
    return (
        <a href={`tel:${hotline.tel}`} className="btn btn-secondary w-full">
            <Phone aria-hidden="true" className="size-4" />
            <span className="num">
                {label} {hotline.display}
            </span>
        </a>
    );
};

// A visit the clinic arranged goes through a change request; one the patient booked is changed online until it is
// confirmed, then only the front desk changes it (the backend refuses both the same way)
const ChangePanel = ({ own, confirmed }) => (
    <DashboardSection id="appointment-change" title={TEXT.CHANGE_TITLE}>
        <p className="text-body-sm">{!own ? TEXT.ARRANGED_HINT : confirmed ? TEXT.CHANGE_HINT_CONFIRMED : TEXT.CHANGE_HINT}</p>
        {!own && (
            <Link to={ROUTES.APPOINTMENTS} className="btn btn-primary w-full">
                {TEXT.ARRANGED_LINK}
            </Link>
        )}
        <HotlineButton label={TEXT.CALL_RECEPTION} />
    </DashboardSection>
);

const LinkRow = ({ to, title, text }) => (
    <Link to={to} className="flex items-center justify-between gap-3 rounded-md border border-border px-4 py-3 hover:border-primary hover:bg-surface-tint">
        <span>
            <span className="block text-body-md font-semibold text-ink">{title}</span>
            <span className="block text-body-sm text-muted">{text}</span>
        </span>
        <ChevronRight aria-hidden="true" className="size-4 shrink-0 text-muted" />
    </Link>
);

const SidePanel = ({ appointment }) => {
    switch (appointment.status) {
        case APPOINTMENT_STATUS.PENDING:
        case APPOINTMENT_STATUS.CONFIRMED:
            return <ChangePanel own={appointment.bookedByPatient} confirmed={appointment.status === APPOINTMENT_STATUS.CONFIRMED} />;
        case APPOINTMENT_STATUS.COMPLETED:
            return (
                <DashboardSection id="appointment-after" title={TEXT.AFTER_TITLE}>
                    <LinkRow to={getResultRoute(appointment)} title={TEXT.RESULT_TITLE} text={TEXT.RESULT_TEXT} />
                    <LinkRow to={ROUTES.PAYMENT_HISTORY} title={TEXT.PAYMENT_TITLE} text={TEXT.PAYMENT_TEXT} />
                </DashboardSection>
            );
        default:
            return (
                <DashboardSection id="appointment-support" title={TEXT.SUPPORT_TITLE}>
                    <p className="text-body-sm">{isInClinic(appointment) ? TEXT.SUPPORT_IN_CLINIC : TEXT.SUPPORT_CLOSED}</p>
                    <HotlineButton />
                </DashboardSection>
            );
    }
};

const LoadedState = ({ detail, titleRef, updatedAt, refreshError, onRefresh, onOpen }) => {
    const { appointment } = detail;
    const showRefresh = isInClinic(appointment) && Boolean(formatQueueNumber(appointment.queue?.queueNumber)) && Boolean(updatedAt);
    const actions = getHeaderActions(appointment, onOpen);

    return (
        <>
            <header className="mb-6 flex flex-col gap-4 md:flex-row md:items-center md:justify-between">
                <div className="flex min-w-0 flex-wrap items-center gap-3">
                    <h1 ref={titleRef} tabIndex={-1} className="page-title">
                        {appointment.appointmentCode ? `Lịch hẹn ${appointment.appointmentCode}` : DEFAULT_TITLE}
                    </h1>
                    <StatusBadge status={appointment.status} labels={PATIENT_APPOINTMENT_STATUS} />
                </div>
                {actions && <div className="grid grid-cols-2 gap-3 md:flex md:shrink-0">{actions}</div>}
            </header>
            <AppointmentNextStep appointment={appointment} refreshError={refreshError} updatedAt={updatedAt} className="mb-6" />
            <div className="grid items-start gap-6 lg:grid-cols-3">
                <div className="min-w-0 lg:col-span-2">
                    <DashboardSection
                        id="appointment-info"
                        title="Thông tin lịch hẹn"
                        badge={showRefresh && <RefreshStatus updatedAt={updatedAt} refreshError={refreshError} onRefresh={onRefresh} />}
                    >
                        <QueueStrip appointment={appointment} />
                        <dl className="grid gap-x-6 gap-y-4 sm:grid-cols-2">
                            {getInfoItems(appointment).map((item) => (
                                <div key={item.label} className="min-w-0">
                                    <dt className="text-caption text-muted">{item.label}</dt>
                                    <dd className={cx("mt-1 text-body-md text-ink", item.numeric && "num")}>{item.value || EMPTY_VALUE}</dd>
                                </div>
                            ))}
                        </dl>
                    </DashboardSection>
                </div>
                <SidePanel appointment={appointment} />
            </div>
        </>
    );
};

const AppointmentDetail = () => {
    const { appointmentId = "" } = useParams();
    const navigate = useNavigate();
    const validId = APPOINTMENT_ID_PATTERN.test(appointmentId);
    const [retryCount, setRetryCount] = useState(0);
    const titleRef = useRef(null);
    const focusRequestRef = useRef(null);
    const redirectedRef = useRef(false);
    const asyncState = useAsync(
        () => (validId ? getMyAppointmentDetail(appointmentId).then((value) => ({ ...value, receivedAt: serverNow() })) : Promise.resolve(null)),
        [appointmentId, validId, retryCount],
    );
    const [live, setLive] = useState(null);
    const refreshingRef = useRef(false);
    const resource = toDetailResource(asyncState);
    const notFound = !validId || resource.notFound;
    const currentLive = live && live.base === asyncState.value ? live : null;
    const detail = currentLive?.detail ?? resource.detail;
    const updatedAt = formatClock(currentLive?.receivedAt ?? asyncState.value?.receivedAt);
    const refreshError = Boolean(currentLive?.error);
    const pollInterval = !notFound ? POLL_INTERVAL_MS[detail?.appointment.status] : undefined;
    const announcementKey = detail && !notFound ? `${appointmentId}#${getQueueAnnouncementKey(detail.appointment)}` : "";
    const [announcement, setAnnouncement] = useState({ key: announcementKey, text: "" });
    const [modal, setModal] = useState(null);
    const restoreFocusRef = useRef(false);

    if (announcement.key !== announcementKey) {
        const [previousId, previousKey = ""] = announcement.key.split("#");
        const queueKey = announcementKey.split("#")[1] ?? "";
        const changed = previousId === appointmentId && previousKey && queueKey;
        setAnnouncement({ key: announcementKey, text: changed ? getQueueAnnouncement(detail.appointment, previousKey) : "" });
    }

    const refresh = async (manual) => {
        if (!validId || (!manual && refreshingRef.current)) return;
        const base = asyncState.value;
        const failedAt = updatedAt;
        refreshingRef.current = true;
        const result = await getMyAppointmentDetail(appointmentId, { refresh: true })
            .catch(() => null)
            .finally(() => {
                refreshingRef.current = false;
            });
        if (result?.success === true && isPlainObject(result.data) && isPlainObject(result.data.appointment)) {
            setLive({ base, detail: result.data, receivedAt: serverNow(), error: false });
            if (manual) toast.success(TEXT.REFRESH_SUCCESS);
            return;
        }
        setLive((previous) => ({ ...(previous?.base === base ? previous : { detail: null, receivedAt: null }), base, error: true }));
        if (manual) toast.error(TEXT.REFRESH_FAILED(failedAt));
    };

    const pollNow = useEffectEvent(() => refresh(false));

    const refreshOnNotification = useEffectEvent((event) => {
        const { referenceType, referenceId } = event.detail ?? {};
        if (referenceType === "Appointment" && String(referenceId) === appointmentId) refresh(false);
    });

    useEffect(() => {
        window.addEventListener(LIVE_NOTIFICATION_EVENT, refreshOnNotification);
        return () => window.removeEventListener(LIVE_NOTIFICATION_EVENT, refreshOnNotification);
    }, []);

    useEffect(() => {
        if (!pollInterval) return undefined;
        let timer = null;
        const stop = () => {
            clearInterval(timer);
            timer = null;
        };
        const start = () => {
            stop();
            if (document.visibilityState === "visible") timer = setInterval(() => pollNow(), pollInterval);
        };
        const resume = () => {
            if (document.visibilityState !== "visible") {
                stop();
                return;
            }
            pollNow();
            start();
        };
        start();
        document.addEventListener("visibilitychange", resume);
        window.addEventListener("focus", resume);
        window.addEventListener("online", resume);
        return () => {
            stop();
            document.removeEventListener("visibilitychange", resume);
            window.removeEventListener("focus", resume);
            window.removeEventListener("online", resume);
        };
    }, [pollInterval]);

    useEffect(() => {
        if (!notFound) return;
        toast.error(NOTIFICATION_TEXT.TARGET_GONE, { toastId: NOT_FOUND_TOAST_ID });
        if (redirectedRef.current) return;
        redirectedRef.current = true;
        navigate(ROUTES.APPOINTMENTS, { replace: true });
    }, [notFound, navigate]);

    useEffect(() => {
        const request = focusRequestRef.current;
        if (!request || asyncState.loading) return;
        if (asyncState.value === request.value && asyncState.error === request.error) return;
        focusRequestRef.current = null;
        const active = document.activeElement;
        if (titleRef.current && (!active || active === document.body || !active.isConnected)) titleRef.current.focus();
    });

    const retry = () => {
        focusRequestRef.current = { value: asyncState.value, error: asyncState.error };
        setRetryCount((count) => count + 1);
    };

    useEffect(() => {
        if (!restoreFocusRef.current || modal) return;
        restoreFocusRef.current = false;
        const active = document.activeElement;
        if (titleRef.current && (!active || active === document.body || !active.isConnected)) titleRef.current.focus();
    });

    const closeModal = ({ refetch }) => {
        restoreFocusRef.current = true;
        setModal(null);
        if (refetch) retry();
    };

    const showChanged = (data) => {
        restoreFocusRef.current = true;
        setModal(null);
        setLive({ base: asyncState.value, detail: data, receivedAt: serverNow(), error: false });
    };

    const leaveNotFound = () => {
        setModal(null);
        toast.error(NOTIFICATION_TEXT.TARGET_GONE, { toastId: NOT_FOUND_TOAST_ID });
        navigate(ROUTES.APPOINTMENTS, { replace: true });
    };

    const crumb = detail?.appointment.appointmentCode || DEFAULT_TITLE;

    return (
        <>
            <div className="mb-6 flex items-center gap-3">
                <Link to={ROUTES.APPOINTMENTS} aria-label={BACK_LABEL} title={BACK_LABEL} className="btn btn-secondary btn-icon">
                    <ChevronLeft aria-hidden="true" className="size-4" />
                </Link>
                <Breadcrumb items={[{ label: "Lịch hẹn sắp tới", href: ROUTES.APPOINTMENTS }, { label: crumb }]} />
            </div>
            {resource.failed && !notFound && <ErrorState onRetry={retry} />}
            {detail && !notFound && (
                <LoadedState
                    detail={detail}
                    titleRef={titleRef}
                    updatedAt={updatedAt}
                    refreshError={refreshError}
                    onRefresh={() => refresh(true)}
                    onOpen={setModal}
                />
            )}
            {detail && !notFound && modal === MODAL.CANCEL && (
                <CancelAppointmentModal appointment={detail.appointment} onClose={closeModal} onCancelled={showChanged} onNotFound={leaveNotFound} />
            )}
            {detail && !notFound && modal === MODAL.RESCHEDULE && (
                <RescheduleAppointmentModal appointment={detail.appointment} onClose={closeModal} onRescheduled={showChanged} onNotFound={leaveNotFound} />
            )}
            {(resource.loading || notFound) && <LoadingState />}
            <p className="sr-only" aria-live="polite">
                {announcement.text}
            </p>
        </>
    );
};

export default AppointmentDetail;
