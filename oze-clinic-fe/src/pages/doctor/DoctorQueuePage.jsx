import { useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { toast } from "react-toastify";
import ConfirmExamDialog from "@/components/examination/ConfirmExamDialog";
import PriorityReasonButton from "@/components/examination/PriorityReasonButton";
import MinorSurgeryPanel from "@/components/examination/MinorSurgeryPanel";
import QueueCurrentBanner from "@/components/examination/QueueCurrentBanner";
import MyShiftBar from "@/components/staff/MyShiftBar";
import DataTable from "@/components/ui/DataTable";
import FilterBar, { FILTER_SEARCH_CLASS, FILTER_SELECT_CLASS } from "@/components/ui/FilterBar";
import FilterSelect from "@/components/ui/FilterSelect";
import ListFooter from "@/components/ui/ListFooter";
import PageHeader from "@/components/ui/PageHeader";
import SearchInput from "@/components/ui/SearchInput";
import StatusBadge from "@/components/ui/StatusBadge";
import usePagedList from "@/hooks/usePagedList";
import {
    attendPatient,
    callPatient,
    completeMinorSurgery,
    getExamWorkspace,
    markAbsent,
    saveMinorSurgeryProcedures,
    startExamination,
    startMinorSurgery,
} from "@/services/examinationService";
import { cx } from "@/utils/cx";
import { EXAM_QUEUE_STATUS, GENERIC_ERROR_MESSAGE, QUEUE_ERROR_CODE, QUEUE_STATUS, callOutOfOrderQuestion } from "@/utils/messages";
import { ROUTES, getDoctorPatientRoute } from "@/utils/routes";

const PAGE_SIZE = 8;
const TITLE_ID = "doctor-queue-title";
const DONE = "DONE";

const ROW_STATUS = { ...EXAM_QUEUE_STATUS, [DONE]: { label: "Hoàn thành", badge: "badge-success" } };

const STATUS_OPTIONS = [
    { value: QUEUE_STATUS.WAITING, label: EXAM_QUEUE_STATUS[QUEUE_STATUS.WAITING].label },
    { value: QUEUE_STATUS.SKIPPED, label: EXAM_QUEUE_STATUS[QUEUE_STATUS.SKIPPED].label },
    { value: QUEUE_STATUS.CALLED, label: EXAM_QUEUE_STATUS[QUEUE_STATUS.CALLED].label },
    { value: QUEUE_STATUS.ATTENDED, label: EXAM_QUEUE_STATUS[QUEUE_STATUS.ATTENDED].label },
    { value: QUEUE_STATUS.IN_EXAMINATION, label: EXAM_QUEUE_STATUS[QUEUE_STATUS.IN_EXAMINATION].label },
    { value: QUEUE_STATUS.PAUSED, label: EXAM_QUEUE_STATUS[QUEUE_STATUS.PAUSED].label },
    { value: DONE, label: ROW_STATUS[DONE].label },
];

// Called, present or being served: one patient at a time (the backend refuses another call)
const IN_ROOM = [QUEUE_STATUS.IN_EXAMINATION, QUEUE_STATUS.ATTENDED, QUEUE_STATUS.CALLED];
const WAITING = [QUEUE_STATUS.WAITING, QUEUE_STATUS.SKIPPED];

const SMALL_BUTTON = "h-9 px-3 max-md:h-11";

const normalize = (value) => String(value ?? "").normalize("NFC").trim().toLocaleLowerCase("vi");

// Patients still in the queue, those away at imaging, then those already seen this shift
const toRows = (workspace) => [
    ...workspace.queue,
    ...(workspace.atImaging ?? []),
    ...workspace.done.map((item) => ({
        id: `done-${item.id}`,
        queueNumber: item.queueNumber,
        patientName: item.patientName,
        status: DONE,
        surgery: item.surgery,
        finishedAt: item.finishedAt,
        calledAheadOf: item.calledAheadOf,
    })),
];

const matches = (row, keyword) => !keyword || [row.patientName, row.patientCode, String(row.queueNumber)].some((field) => normalize(field).includes(keyword));

// Second line under the name: code and why the patient is where they are
const detailOf = (row) =>
    [
        row.patientCode,
        row.surgery && "Tiểu phẫu",
        // "Chuyển từ Phòng khám · BS. Lê Thu Hà · Nhổ răng 38" for a patient referred to this room
        // The priority reason opens from the "!" next to the level, so it is not repeated here
        row.note !== row.priorityReason && row.note,
        row.status === DONE && row.finishedAt && `Xong lúc ${row.finishedAt}`,
        row.skipCount > 0 && `Đã báo vắng ${row.skipCount} lần`,
    ]
        .filter(Boolean)
        .join(" · ");

// "Hàng chờ" of the doctor's room for the current shift: who is in, who is waiting, who is done. Examination rows and, for
// the doctor of the minor surgery room, patients sent there after their examination (row.surgery).
// Each row goes Gọi -> Có mặt / Vắng mặt -> Bắt đầu -> Hoàn thành. One patient is in the room at a time, so "Gọi" waits
// until the one called / present / served is finished. "Bắt đầu khám" also opens the examination page.
const DoctorQueuePage = () => {
    const navigate = useNavigate();
    const [workspace, setWorkspace] = useState(null);
    const [loadFailed, setLoadFailed] = useState(false);
    const [version, setVersion] = useState(0);
    const [search, setSearch] = useState("");
    const [status, setStatus] = useState("");
    const [busy, setBusy] = useState(false);
    const [absent, setAbsent] = useState(null);
    // "Gọi" on a number while others wait ahead of it: { row, question } until the doctor confirms or cancels
    const [outOfOrder, setOutOfOrder] = useState(null);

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

    const rows = workspace ? toRows(workspace) : [];
    const keyword = normalize(search);
    const visible = rows.filter((row) => (!status || row.status === status) && matches(row, keyword));
    const list = usePagedList(visible, { pageSize: PAGE_SIZE, resetKey: `${keyword}|${status}` });

    const inRoom = IN_ROOM.map((value) => rows.find((row) => row.status === value)).find(Boolean) ?? null;
    const waitingCount = rows.filter((row) => WAITING.includes(row.status)).length;
    const shift = workspace?.shift;

    // Runs a queue action and shows the new queue; true when it worked. onOutOfOrder: what to do when the API asks to
    // confirm a call out of order (others wait ahead)
    const run = async (action, id, onOutOfOrder) => {
        setBusy(true);
        const response = await action(id);
        setBusy(false);
        if (!response.success) {
            if (onOutOfOrder && response.code === QUEUE_ERROR_CODE.CALL_OUT_OF_ORDER) onOutOfOrder(response);
            else toast.error(response.message ?? GENERIC_ERROR_MESSAGE);
            return false;
        }
        if (response.message) toast.success(response.message);
        if (response.data?.queue) setWorkspace(response.data);
        return true;
    };

    const openExam = () => navigate(ROUTES.DOCTOR_EXAMINATION);
    // "Bắt đầu": an examination opens the examination page; a minor surgery is recorded on this page
    const start = async (row) => {
        if (row.surgery) {
            await run(startMinorSurgery, row.id);
            return;
        }
        if (await run(startExamination, row.id)) openExam();
    };
    const confirmAbsent = async () => {
        if (await run(markAbsent, absent.id)) setAbsent(null);
    };
    const callRow = (row) => run(callPatient, row.id, (response) => setOutOfOrder({ row, question: callOutOfOrderQuestion(response.message) }));
    const confirmOutOfOrder = async () => {
        if (await run((id) => callPatient(id, { force: true }), outOfOrder.row.id)) setOutOfOrder(null);
    };
    const saveProcedures = (procedures) => run((id) => saveMinorSurgeryProcedures(id, procedures), inRoom.id);
    const finishSurgery = () => run(completeMinorSurgery, inRoom.id);

    const startLabel = (row) => (row.surgery ? "Bắt đầu tiểu phẫu" : row.returning ? "Tiếp tục khám" : "Bắt đầu khám");

    const actionsOf = (row) => {
        if (row.status === DONE || row.status === QUEUE_STATUS.PAUSED) return null;
        const recordLink = row.patientId && (
            <Link to={getDoctorPatientRoute(row.patientId)} className={cx("btn btn-secondary", SMALL_BUTTON)}>
                Xem hồ sơ
            </Link>
        );
        if (row.status === QUEUE_STATUS.IN_EXAMINATION) {
            return (
                <>
                    {recordLink}
                    {!row.surgery && (
                        <button type="button" className={cx("btn btn-primary", SMALL_BUTTON)} onClick={openExam}>
                            Mở lượt khám
                        </button>
                    )}
                </>
            );
        }
        if (row.status === QUEUE_STATUS.ATTENDED) {
            return (
                <>
                    {recordLink}
                    <button type="button" className={cx("btn btn-primary", SMALL_BUTTON)} disabled={busy} onClick={() => start(row)}>
                        {startLabel(row)}
                    </button>
                </>
            );
        }
        if (row.status === QUEUE_STATUS.CALLED) {
            return (
                <>
                    {recordLink}
                    <button type="button" className={cx("btn btn-primary", SMALL_BUTTON)} disabled={busy} onClick={() => run(attendPatient, row.id)}>
                        Có mặt
                    </button>
                    <button type="button" className={cx("btn btn-secondary", SMALL_BUTTON)} disabled={busy} onClick={() => setAbsent(row)}>
                        Vắng mặt
                    </button>
                </>
            );
        }
        return (
            <button
                type="button"
                className={cx("btn btn-secondary", SMALL_BUTTON)}
                disabled={busy || Boolean(inRoom)}
                title={inRoom ? "Đang có bệnh nhân trong phòng" : undefined}
                onClick={() => callRow(row)}
            >
                {row.status === QUEUE_STATUS.SKIPPED ? "Gọi lại" : "Gọi"}
            </button>
        );
    };

    const columns = [
        {
            key: "queueNumber",
            label: "STT",
            render: (row) => (
                <span
                    className={cx(
                        "num grid size-9 place-items-center rounded-md font-semibold",
                        row.status === QUEUE_STATUS.IN_EXAMINATION ? "bg-primary text-on-primary" : "bg-surface-muted text-ink",
                    )}
                >
                    {row.queueNumber}
                </span>
            ),
        },
        {
            key: "patientName",
            label: "Tên bệnh nhân",
            primary: true,
            className: "min-w-52",
            render: (row) => (
                <div className="min-w-0">
                    <p className="flex flex-wrap items-center gap-2 font-semibold text-ink">
                        {row.patientName}
                        {row.priority && (
                            <span className="inline-flex items-center gap-1">
                                <span className={cx("badge", row.priorityLevel >= 2 ? "badge-danger" : "badge-warning")}>{row.priorityLevel >= 2 ? "Khẩn cấp" : "Ưu tiên"}</span>
                                <PriorityReasonButton
                                    reason={row.priorityReason}
                                    level={row.priorityLevel >= 2 ? "Khẩn cấp" : "Ưu tiên"}
                                    urgent={row.priorityLevel >= 2}
                                    patientName={row.patientName}
                                />
                            </span>
                        )}
                    </p>
                    {detailOf(row) && <p className="text-caption text-muted">{detailOf(row)}</p>}
                </div>
            ),
        },
        { key: "services", label: "Dịch vụ đăng ký", block: true, optional: true, className: "min-w-48", render: (row) => row.services?.join(", ") },
        {
            key: "status",
            label: "Trạng thái",
            render: (row) => (
                <div className="flex flex-wrap gap-2">
                    <StatusBadge status={row.status} labels={ROW_STATUS} />
                    {row.badge && <StatusBadge status={row.badge} labels={ROW_STATUS} />}
                </div>
            ),
        },
        { key: "actions", label: "Thao tác", align: "right", actions: true, render: (row) => <div className="flex flex-wrap justify-end gap-2">{actionsOf(row)}</div> },
    ];

    const roomName = shift?.roomName ?? "Phòng khám";
    const description = shift ? [shift.start && `${shift.name} ${shift.start} – ${shift.end}`, `${waitingCount} bệnh nhân đang chờ`].filter(Boolean).join(" · ") : null;

    return (
        <>
            <MyShiftBar onChange={() => setVersion((current) => current + 1)} />
            <PageHeader id={TITLE_ID} title={`Hàng chờ · ${roomName}`} description={description} />

            <div className="flex flex-col gap-5">
                {loadFailed && (
                    <div role="alert" className="alert alert-danger flex-wrap items-center justify-between">
                        <span>{GENERIC_ERROR_MESSAGE}</span>
                        <button type="button" className="btn btn-secondary" onClick={() => setVersion((current) => current + 1)}>
                            Thử lại
                        </button>
                    </div>
                )}

                {inRoom?.status === QUEUE_STATUS.IN_EXAMINATION && !inRoom.surgery && (
                    <QueueCurrentBanner
                        title={`Đang khám số ${inRoom.queueNumber} · ${inRoom.patientName}`}
                        text="Chỉ gọi bệnh nhân tiếp theo khi hoàn thành lượt khám này."
                        action={
                            <button type="button" className="btn btn-secondary shrink-0" onClick={openExam}>
                                Mở lượt khám
                            </button>
                        }
                    />
                )}
                {inRoom?.status === QUEUE_STATUS.IN_EXAMINATION && inRoom.surgery && (
                    <>
                        <QueueCurrentBanner
                            title={`Đang tiểu phẫu số ${inRoom.queueNumber} · ${inRoom.patientName}`}
                            text={inRoom.note || "Ghi các thủ thuật đã làm rồi bấm “Hoàn thành tiểu phẫu”."}
                        />
                        <MinorSurgeryPanel item={inRoom} busy={busy} onSave={saveProcedures} onComplete={finishSurgery} />
                    </>
                )}
                {inRoom?.status === QUEUE_STATUS.CALLED && (
                    <QueueCurrentBanner
                        title={`Đã gọi số ${inRoom.queueNumber} · ${inRoom.patientName}`}
                        text="Bấm “Có mặt” khi bệnh nhân vào phòng, hoặc báo vắng mặt."
                        action={
                            <button type="button" className="btn btn-primary shrink-0" disabled={busy} onClick={() => run(attendPatient, inRoom.id)}>
                                Có mặt
                            </button>
                        }
                    />
                )}
                {inRoom?.status === QUEUE_STATUS.ATTENDED && (
                    <QueueCurrentBanner
                        title={`Số ${inRoom.queueNumber} · ${inRoom.patientName} đã có mặt`}
                        text={inRoom.surgery ? "Bấm “Bắt đầu tiểu phẫu” để ghi thủ thuật." : inRoom.returning ? "Đã có kết quả chụp. Bấm “Tiếp tục khám” để khám tiếp." : "Bấm “Bắt đầu khám” để mở lượt khám."}
                        action={
                            <button type="button" className="btn btn-primary shrink-0" disabled={busy} onClick={() => start(inRoom)}>
                                {startLabel(inRoom)}
                            </button>
                        }
                    />
                )}

                <section aria-labelledby={TITLE_ID} className="card-app flex flex-col gap-4 p-0">
                    <div className="px-5 pt-5">
                        <FilterBar canClear={Boolean(search || status)} onClear={() => { setSearch(""); setStatus(""); }}>
                            <SearchInput
                                id="doctor-queue-search"
                                label="Tìm bệnh nhân trong hàng chờ"
                                placeholder="Tìm theo tên, mã bệnh nhân hoặc số thứ tự"
                                value={search}
                                onChange={setSearch}
                                className={cx(FILTER_SEARCH_CLASS, "sm:flex-1")}
                            />
                            <FilterSelect id="doctor-queue-status" label="Trạng thái" allLabel="Tất cả trạng thái" options={STATUS_OPTIONS} value={status} onChange={setStatus} className={FILTER_SELECT_CLASS} />
                        </FilterBar>
                    </div>
                    <DataTable
                        className="rounded-t-none border-x-0 border-b-0"
                        columns={columns}
                        rows={list.rows}
                        labelledBy={TITLE_ID}
                        loading={!workspace && !loadFailed}
                        rowClassName={(row) => (row.status === QUEUE_STATUS.IN_EXAMINATION ? "bg-primary-softer" : row.status === QUEUE_STATUS.PAUSED && "opacity-60")}
                        empty={rows.length === 0 ? "Hàng chờ đang trống." : "Không có bệnh nhân nào khớp với bộ lọc."}
                        footer={list.total > 0 && <ListFooter list={list} label="Phân trang hàng chờ" />}
                    />
                </section>
            </div>

            {absent && (
                <ConfirmExamDialog
                    title="Báo vắng mặt"
                    description={`Số ${absent.queueNumber} · ${absent.patientName} không vào phòng? Bệnh nhân chuyển sang “Đã bỏ qua” ở cuối hàng chờ, bạn có thể gọi lại sau. Vắng mặt quá số lần cho phép khi chưa khám thì lượt khám chuyển sang “Không đến”.`}
                    confirmLabel="Báo vắng mặt"
                    danger
                    busy={busy}
                    onConfirm={confirmAbsent}
                    onClose={() => setAbsent(null)}
                />
            )}

            {outOfOrder && (
                <ConfirmExamDialog
                    title="Gọi không theo thứ tự"
                    description={`${outOfOrder.question} (${outOfOrder.row.patientName})`}
                    confirmLabel={`Gọi số ${outOfOrder.row.queueNumber}`}
                    busy={busy}
                    onConfirm={confirmOutOfOrder}
                    onClose={() => setOutOfOrder(null)}
                />
            )}
        </>
    );
};

export default DoctorQueuePage;
