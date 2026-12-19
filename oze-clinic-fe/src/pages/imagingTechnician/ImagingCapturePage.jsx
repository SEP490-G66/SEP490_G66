import { useEffect, useMemo, useRef, useState } from "react";
import { toast } from "react-toastify";
import AppointmentTabs from "@/components/appointment/AppointmentTabs";
import ConfirmExamDialog from "@/components/examination/ConfirmExamDialog";
import CaptureSoftwarePanel from "@/components/imagingTechnician/CaptureSoftwarePanel";
import DicomReviewStep from "@/components/imagingTechnician/DicomReviewStep";
import ImageStoreStep from "@/components/imagingTechnician/ImageStoreStep";
import ImagingPatientCard from "@/components/imagingTechnician/ImagingPatientCard";
import ImagingQueuePanel from "@/components/imagingTechnician/ImagingQueuePanel";
import ImagingRequestCard from "@/components/imagingTechnician/ImagingRequestCard";
import ImagingSteps from "@/components/imagingTechnician/ImagingSteps";
import ManualReviewStep from "@/components/imagingTechnician/ManualReviewStep";
import ManualUploadStep from "@/components/imagingTechnician/ManualUploadStep";
import { usePageTitle } from "@/hooks/usePatientRecordNav";
import { loadPicture, releasePictures } from "@/services/imagingPictures";
import {
    acceptDicomFile,
    callImagingPatient,
    completeImagingRequest,
    deleteImagingImage,
    getConsoleDevices,
    getImagingQueue,
    getImagingServiceList,
    inspectDicomFiles,
    markImagingAbsent,
    markImagingPresent,
    receiveImagingRequests,
    uploadManualImages,
} from "@/services/imagingTechnicianService";
import { DICOM_ERRORS, IMAGING_QUEUE_STATUSES, IMAGING_REQUEST_STATUSES, dicomErrorText, imagingTypeLabel } from "@/utils/imagingRequest";
import { formatClock } from "@/utils/format";
import { QUEUE_ERROR_CODE, callOutOfOrderQuestion } from "@/utils/messages";

const REFRESH_MS = 20_000;
const TABS = [
    { key: "oze", label: "OZE Clinic" },
    { key: "device", label: "Phần mềm máy chụp" },
];
// "Ảnh chụp" is the upload and the store in one screen: files chosen there go through "Đối chiếu" (DICOM) or the manual
// check, and come back to it once kept
const STEP = {
    RECEIVE: 1,
    ENTER: 2,
    PHOTOS: 3,
    REVIEW: 4,
    MANUAL: "manual",
    MANUAL_REVIEW: "manual-review",
};
// Where the manual screens sit on the stepper
const SHOWN_STEP = {
    [STEP.MANUAL]: STEP.PHOTOS,
    [STEP.MANUAL_REVIEW]: STEP.REVIEW,
};

// The queue API returns one row per request: group them by patient, oldest first. A patient with a received request
// is being imaged. queueStatus, skipCount and calledAt are the same on every row of the visit (imaging queue of the patient).
const groupQueue = (rows) => {
    const groups = new Map();
    for (const row of rows) {
        const key = String(row.patientId || `order-${row.id}`);
        if (!groups.has(key)) {
            groups.set(key, {
                id: key,
                patientId: row.patientId,
                appointmentId: row.appointmentId,
                queueStatus: row.queueStatus,
                skipCount: row.skipCount ?? 0,
                // 0 Thường, 1 Ưu tiên, 2 Khẩn cấp (a retake is Ưu tiên; the receptionist may change it) and why
                priority: Number(row.priority) || 0,
                priorityReason: row.priorityReason ?? "",
                queueNumber: row.queueNumber ?? null,
                calledAt: row.calledAt,
                calledAheadOf: row.calledAheadOf ?? null,
                patientName: row.patientName,
                patientCode: row.patientCode,
                dateOfBirth: row.dateOfBirth,
                gender: row.gender,
                doctorName: row.doctorName,
                createdAt: row.createdAt,
                orders: [],
            });
        }
        groups.get(key).orders.push({ ...row, images: row.images ?? [] });
    }
    return [...groups.values()]
        .map((group) => ({
            ...group,
            orders: group.orders.sort((a, b) => Number(b.isRetake) - Number(a.isRetake) || (a.createdAt ?? "").localeCompare(b.createdAt ?? "") || a.id - b.id),
            status: group.orders.some((order) => order.receivedAt) ? IMAGING_REQUEST_STATUSES.IN_PROGRESS : IMAGING_REQUEST_STATUSES.PENDING,
            retake: group.orders.some((order) => order.isRetake),
        }))
        // Same order as every queue: the higher priority first, then a patient called and not there after the others,
        // then a retake the doctor asked for, then the queue number (then the time the order was sent)
        .sort(
            (a, b) =>
                b.priority - a.priority ||
                a.skipCount - b.skipCount ||
                Number(b.retake) - Number(a.retake) ||
                (a.queueNumber ?? Infinity) - (b.queueNumber ?? Infinity) ||
                (a.createdAt ?? "").localeCompare(b.createdAt ?? ""),
        );
};

const remaining = (order) => Math.max(0, order.requiredImageCount - order.images.length);

const ImagingCapturePage = () => {
    usePageTitle("Chụp chiếu – OZE");
    const [rows, setRows] = useState([]);
    const [loading, setLoading] = useState(true);
    const [loadError, setLoadError] = useState(null);
    const [devices, setDevices] = useState([]);
    const [services, setServices] = useState([]);
    const [tab, setTab] = useState("oze");
    // DICOM files exported on "Phần mềm máy chụp": [{ file, patientCode }]
    const [exports, setExports] = useState([]);
    const [selectedId, setSelectedId] = useState(null);
    // Step chosen by the technician, per patient; without one the page picks it from the requests
    const [steps, setSteps] = useState({});
    const [verified, setVerified] = useState(false);
    // Step 3: files chosen and read by the backend ({ file, info }), and the files refused
    const [picked, setPicked] = useState([]);
    const [pickErrors, setPickErrors] = useState([]);
    const [reading, setReading] = useState(false);
    // Step 4: { items: [{ file, info, state }], index }
    const [review, setReview] = useState(null);
    // Manual upload being checked: { orderId, files }
    const [manual, setManual] = useState(null);
    const [busy, setBusy] = useState(false);
    // "Gọi vào chụp" while others wait ahead: the question shown until the technician confirms or cancels
    const [outOfOrder, setOutOfOrder] = useState(null);
    const [sentMessage, setSentMessage] = useState(null);
    // Picture the technician asked to remove, until confirmed: { order, image }
    const [removing, setRemoving] = useState(null);
    // Pictures of the store, by result id
    const [urls, setUrls] = useState({});
    const loadedIds = useRef(new Set());
    const [version, setVersion] = useState(0);
    const reload = () => setVersion((value) => value + 1);

    useEffect(() => {
        let active = true;
        const load = () =>
            getImagingQueue().then((response) => {
                if (!active) return;
                setLoading(false);
                if (response.success) {
                    setRows(response.data);
                    setLoadError(null);
                } else {
                    setLoadError(response.message || "Không tải được hàng chờ chụp.");
                }
            });
        load();
        const timer = setInterval(load, REFRESH_MS);
        return () => {
            active = false;
            clearInterval(timer);
        };
    }, [version]);

    useEffect(() => {
        getConsoleDevices().then((response) => response.success && setDevices(response.data));
        getImagingServiceList().then((response) => response.success && setServices(response.data));
    }, []);

    const items = useMemo(() => groupQueue(rows), [rows]);
    const patient = items.find((item) => item.id === selectedId) ?? items[0] ?? null;
    const orders = patient?.orders ?? [];
    const waiting = orders.filter((order) => !order.receivedAt);
    const received = orders.filter((order) => order.receivedAt);
    const orderOf = (id) => orders.find((order) => order.id === id);

    // Load the store pictures of the patient on screen
    useEffect(() => {
        const images = received.flatMap((order) => order.images).filter((image) => !loadedIds.current.has(image.resultId));
        if (!images.length) return;
        images.forEach((image) => loadedIds.current.add(image.resultId));
        Promise.all(images.map(loadPicture)).then((loaded) =>
            setUrls((current) => ({
                ...current,
                ...Object.fromEntries(loaded.filter((image) => image.url).map((image) => [image.resultId, image.url])),
            })),
        );
    }, [received]);

    useEffect(() => () => releasePictures(Object.values(urls).map((url) => ({ url }))), []); // eslint-disable-line react-hooks/exhaustive-deps

    // Pictures already kept: the technician is past the machine, on "Ảnh chụp"
    const started = received.length ? (received.some((order) => order.images.length) ? STEP.PHOTOS : STEP.ENTER) : STEP.RECEIVE;
    let step = patient ? (steps[patient.id] ?? started) : STEP.RECEIVE;
    if (!received.length || (step === STEP.RECEIVE && !waiting.length)) step = started;
    if (step === STEP.REVIEW && !review) step = STEP.PHOTOS;
    if (step === STEP.MANUAL_REVIEW && !manual) step = STEP.MANUAL;
    const goStep = (next) => patient && setSteps((current) => ({ ...current, [patient.id]: next }));

    // Switching patient drops what was chosen for the previous one
    const selectPatient = (id) => {
        setSelectedId(id);
        setVerified(false);
        setPicked([]);
        setPickErrors([]);
        setReview(null);
        setManual(null);
        setSentMessage(null);
    };

    // ---- Step 1: receive every waiting request of the patient at once
    const receive = async () => {
        setBusy(true);
        const response = await receiveImagingRequests(waiting.map((order) => order.id));
        setBusy(false);
        if (!response.success) {
            toast.error(response.message || "Không tiếp nhận được.");
            reload();
            return;
        }
        setVerified(false);
        setRows((current) => current.map((row) => response.data.find((item) => item.id === row.id) ?? row));
        goStep(STEP.ENTER);
    };

    // ---- Step 1: "Gọi vào chụp" / "Vắng mặt", like the doctor's exam queue; every order of the patient at once
    const queueAction = async (action, done) => {
        setBusy(true);
        const response = await action(orders[0].id);
        setBusy(false);
        if (!response.success && response.code === QUEUE_ERROR_CODE.CALL_OUT_OF_ORDER) {
            // Others wait ahead: the technician is asked first, nothing changed yet
            setOutOfOrder(callOutOfOrderQuestion(response.message));
            return;
        }
        setOutOfOrder(null);
        if (!response.success) {
            toast.error(response.message || "Không thực hiện được.");
        } else {
            toast.success(done);
        }
        reload();
    };
    const callIn = (force = false) =>
        queueAction((id) => callImagingPatient(id, { force }), `Đã gọi ${patient.patientName} vào phòng chụp.`);
    const markPresent = () => queueAction(markImagingPresent, `${patient.patientName} đã có mặt ở phòng chụp.`);
    const markAbsent = () => queueAction(markImagingAbsent, `Đã chuyển ${patient.patientName} xuống cuối hàng chờ chụp.`);
    // "Tiếp nhận" only once the patient is called and marked present (the backend refuses otherwise)
    const present = patient?.queueStatus === IMAGING_QUEUE_STATUSES.ATTENDED || patient?.queueStatus === IMAGING_QUEUE_STATUSES.IN_PROGRESS;
    const callable = patient?.queueStatus === IMAGING_QUEUE_STATUSES.WAITING || patient?.queueStatus === IMAGING_QUEUE_STATUSES.SKIPPED;

    // ---- Step 3: choose .dcm files; the backend reads them and names the request of each one
    const choose = async (event) => {
        const files = [...event.target.files];
        event.target.value = "";
        if (!files.length) return;
        setReading(true);
        const response = await inspectDicomFiles(patient.patientId, files);
        setReading(false);
        if (!response.success) {
            setPickErrors([response.message || "Không đọc được file."]);
            return;
        }
        addInspected(files, response.data);
    };

    // Files exported on "Phần mềm máy chụp" for this patient and one of its received requests, not picked yet
    const lastExports = exports.filter(
        (entry) =>
            entry.patientCode === patient?.patientCode &&
            received.some((order) => `IR-${order.id}`.toLowerCase() === entry.accession?.toLowerCase()) &&
            !picked.some((item) => item.file === entry.file),
    );
    const useLastExports = async () => {
        const files = lastExports.map((entry) => entry.file);
        // Each exported file is offered once: after this it is in the picked list or already in the image store
        setExports((current) => current.filter((entry) => !files.includes(entry.file)));
        setReading(true);
        const response = await inspectDicomFiles(patient.patientId, files);
        setReading(false);
        if (!response.success) {
            setPickErrors([response.message || "Không đọc được file."]);
            return;
        }
        addInspected(files, response.data);
    };

    // .dcm files picked on the manual screen: the ones OZE can read go to "Tải file DICOM", the others stay manual
    const splitDicom = async (files) => {
        const response = await inspectDicomFiles(patient.patientId, files);
        if (!response.success)
            return {
                readable: [],
                messages: [response.message || "Không đọc được file."],
            };
        const readable = files.filter((_, position) => response.data[position].error !== DICOM_ERRORS.NOT_DICOM);
        if (readable.length) {
            addInspected(
                readable,
                response.data.filter((info) => info.error !== DICOM_ERRORS.NOT_DICOM),
            );
        }
        return { readable, messages: [] };
    };

    const addInspected = (files, answers) => {
        const errors = [];
        const next = [...picked];
        answers.forEach((info, position) => {
            const file = files[position];
            if (info.error && info.error !== DICOM_ERRORS.MISMATCH) {
                errors.push(dicomErrorText(info, patient?.patientCode));
            } else if (next.some((entry) => entry.info.sopInstanceUid && entry.info.sopInstanceUid === info.sopInstanceUid)) {
                errors.push(`"${info.fileName}" đã có trong danh sách.`);
            } else {
                next.push({ file, info });
            }
        });
        setPicked(next);
        setPickErrors(errors);
    };

    const pickedFor = (order) => picked.filter((entry) => entry.info.requestId === order.id && entry.info.error !== DICOM_ERRORS.MISMATCH).length;
    const over = received.filter((order) => pickedFor(order) > remaining(order));

    const startReview = () => {
        setReview({
            items: picked.map((entry) => ({ ...entry, state: "" })),
            index: 0,
        });
        setPicked([]);
        setPickErrors([]);
        goStep(STEP.REVIEW);
    };

    // ---- Step 4: one file at a time
    const advance = (list, from) => {
        const next = list.findIndex((entry, position) => !entry.state && position !== from);
        if (next !== -1) {
            const after = list.findIndex((entry, position) => !entry.state && position > from);
            setReview({ items: list, index: after !== -1 ? after : next });
            return;
        }
        setReview(null);
        goStep(STEP.PHOTOS);
    };

    const mark = (state) => {
        const list = review.items.map((entry, position) => (position === review.index ? { ...entry, state } : entry));
        advance(list, review.index);
    };

    const accept = async () => {
        const item = review.items[review.index];
        setBusy(true);
        const response = await acceptDicomFile(item.info.requestId, item.file);
        setBusy(false);
        if (!response.success) {
            toast.error(response.message || "Không nhận được file vào kho.");
            return;
        }
        setRows((current) => current.map((row) => (row.id === item.info.requestId ? { ...row, images: [...(row.images ?? []), response.data] } : row)));
        mark("ok");
    };

    // ---- Manual upload: the technician types what the source record says; OZE keeps the pictures when they match
    const linkManual = async (details) => {
        setBusy(true);
        const response = await uploadManualImages(manual.orderId, manual.files, details);
        setBusy(false);
        if (!response.success) {
            toast.error(response.message || "Không liên kết được ảnh.");
            return;
        }
        setRows((current) => current.map((row) => (row.id === manual.orderId ? { ...row, images: [...(row.images ?? []), ...response.data] } : row)));
        setManual(null);
        goStep(STEP.PHOTOS);
    };

    // ---- "Ảnh chụp": a picture removed before the request is sent; another one can then be uploaded
    const removeImage = async () => {
        const { order, image } = removing;
        setBusy(true);
        const response = await deleteImagingImage(order.id, image.resultId);
        setBusy(false);
        setRemoving(null);
        if (!response.success) {
            toast.error(response.message || "Không xoá được ảnh.");
            reload();
            return;
        }
        setRows((current) =>
            current.map((row) => (row.id === order.id ? { ...row, images: (row.images ?? []).filter((item) => item.resultId !== image.resultId) } : row)),
        );
        setSentMessage(null);
        toast.success(`Đã xoá ${image.fileName} khỏi IR-${order.id}.`);
    };

    // ---- "Ảnh chụp": send every request that has all its pictures
    const send = async () => {
        const ready = received.filter((order) => remaining(order) === 0);
        setBusy(true);
        const sent = [];
        for (const order of ready) {
            const response = await completeImagingRequest(order.id);
            if (response.success) sent.push(order);
            else toast.error(`IR-${order.id}: ${response.message || "Không gửi được."}`);
        }
        setBusy(false);
        if (!sent.length) return;
        const left = received.filter((order) => !sent.includes(order));
        if (left.length) {
            setSentMessage(
                `Đã gửi ${sent.map((order) => `IR-${order.id}`).join(", ")}. Còn ${left
                    .map((order) => `IR-${order.id} (${order.images.length}/${order.requiredImageCount} ảnh)`)
                    .join(", ")} chưa đủ ảnh.`,
            );
            setRows((current) => current.filter((row) => !sent.some((order) => order.id === row.id)));
        } else {
            toast.success(`Đã gửi kết quả ${sent.map((order) => `IR-${order.id}`).join(", ")} cho bác sĩ chỉ định.`);
            selectPatient(null);
        }
        reload();
    };

    const deviceName = (order) => devices.find((device) => device.supportedModalities?.includes(order.modality))?.name;

    const renderReceive = () => {
        const single = waiting.length === 1 ? waiting[0] : null;
        return (
            <div className="flex flex-col gap-4">
                <h3 className="font-heading text-title text-ink">
                    {single
                        ? `Tiếp nhận IR-${single.id} · ${imagingTypeLabel(single.imagingType)}`
                        : `Tiếp nhận ${waiting.length} chỉ định của ${patient.patientName}`}
                </h3>
                <dl className="flex flex-col gap-2 text-body-sm">
                    {waiting.map((order) => (
                        <div key={order.id} className="flex flex-wrap gap-x-3">
                            <dt className="font-semibold text-ink">IR-{order.id}</dt>
                            <dd className="text-ink">
                                {[
                                    imagingTypeLabel(order.imagingType),
                                    order.targetArea,
                                    `${order.requiredImageCount} ảnh`,
                                    order.doctorName,
                                    order.clinicalIndication,
                                ]
                                    .filter(Boolean)
                                    .join(" · ")}
                                {order.retakeReason && <span className="block text-warning">Lý do chụp lại: {order.retakeReason}</span>}
                            </dd>
                        </div>
                    ))}
                </dl>
                {patient.queueStatus === IMAGING_QUEUE_STATUSES.CALLED && (
                    <p className="text-body-sm text-ink">
                        Đã gọi vào phòng chụp{patient.calledAt ? ` lúc ${formatClock(patient.calledAt)}` : ""}. Bấm Có mặt khi bệnh nhân vào phòng, không có mặt thì bấm Vắng mặt.
                    </p>
                )}
                {callable && <p className="text-body-sm text-muted">Gọi bệnh nhân vào phòng chụp, bấm Có mặt khi bệnh nhân vào, rồi tiếp nhận.</p>}
                <label className="flex cursor-pointer items-center gap-2.5 text-body-sm text-ink">
                    <input type="checkbox" className="size-4" checked={verified} disabled={busy || !present} onChange={(event) => setVerified(event.target.checked)} />
                    Đã tiếp nhận và xác minh danh tính bệnh nhân.
                </label>
                <div className="flex flex-wrap justify-end gap-3 border-t border-border pt-4">
                    {callable && (
                        <button type="button" className="btn btn-secondary" disabled={busy} onClick={() => callIn()}>
                            {patient.queueStatus === IMAGING_QUEUE_STATUSES.SKIPPED ? "Gọi lại" : "Gọi vào chụp"}
                        </button>
                    )}
                    {patient.queueStatus === IMAGING_QUEUE_STATUSES.CALLED && (
                        <>
                            <button type="button" className="btn btn-secondary" disabled={busy} onClick={markAbsent}>
                                Vắng mặt
                            </button>
                            <button type="button" className="btn btn-primary" disabled={busy} onClick={markPresent}>
                                Có mặt
                            </button>
                        </>
                    )}
                    <button type="button" className="btn btn-primary" disabled={busy || !verified || !present} onClick={receive}>
                        {busy && <span className="btn-spinner" aria-hidden="true" />}
                        Tiếp nhận
                    </button>
                </div>
            </div>
        );
    };

    const renderEnter = () => {
        const fields = [
            ["Patient ID", patient.patientCode],
            ["Patient Name", patient.patientName],
            ...received.map((order) => [
                "Mã mục chụp",
                [`IR-${order.id}`, imagingTypeLabel(order.imagingType), order.targetArea, deviceName(order)].filter(Boolean).join(" · "),
            ]),
        ];
        return (
            <div className="flex flex-col gap-4">
                <h3 className="font-heading text-title text-ink">Nhập thông tin này vào phần mềm máy chụp</h3>
                <dl className="grid gap-3 sm:grid-cols-2">
                    {fields.map(([label, value], position) => (
                        <div key={`${label}-${position}`} className="rounded-lg border border-primary px-4 py-2.5">
                            <dt className="text-caption font-bold text-ink">{label}</dt>
                            <dd className="text-body-md text-ink">{value}</dd>
                        </div>
                    ))}
                </dl>
                <div className="flex flex-wrap justify-end gap-3 border-t border-border pt-4">
                    <button type="button" className="btn btn-primary" onClick={() => goStep(STEP.PHOTOS)}>
                        Đã chụp xong, tải kết quả
                    </button>
                </div>
            </div>
        );
    };

    // "Ảnh chụp": the store of each request (remove a picture, manual upload) and the DICOM files to check and add
    const renderPhotos = () => {
        const errors = [
            ...pickErrors,
            ...over.map((order) => `IR-${order.id} chỉ còn thiếu ${remaining(order)} ảnh, đang chọn ${pickedFor(order)} file. Bỏ bớt file.`),
        ];
        const missing = received.some((order) => remaining(order) > 0);
        return (
            <div className="flex flex-col gap-4">
                <h3 className="font-heading text-title text-ink">Ảnh chụp của {patient.patientName}</h3>
                <ImageStoreStep
                    orders={received}
                    urls={urls}
                    busy={busy}
                    onDelete={(order, image) => setRemoving({ order, image })}
                    onManual={(order) => {
                        setManual({ orderId: order.id, files: [] });
                        goStep(STEP.MANUAL);
                    }}
                />
                {missing && (
                    <div className="flex flex-col items-center gap-2 rounded-lg border border-dashed border-primary px-4 py-6 text-center">
                        <b className="text-ink">{picked.length ? `Đã chọn ${picked.length} file` : "Tải file DICOM"}</b>
                        <span className="text-caption text-muted">Chỉ nhận file DICOM (.dcm), chọn được nhiều file một lần</span>
                        <div className="flex flex-wrap justify-center gap-2">
                            {lastExports.length > 0 && (
                                <button type="button" className="btn btn-secondary" disabled={reading} onClick={useLastExports}>
                                    Dùng file vừa xuất
                                </button>
                            )}
                            <label className="btn btn-secondary cursor-pointer">
                                {reading && <span className="btn-spinner" aria-hidden="true" />}
                                Chọn file .dcm
                                <input type="file" accept=".dcm,application/dicom" multiple hidden disabled={reading} onChange={choose} />
                            </label>
                        </div>
                    </div>
                )}
                {picked.length > 0 && (
                    <div className="flex flex-col gap-2">
                        <ul className="flex flex-col gap-2">
                            {picked.map((entry, position) => {
                                const order = orderOf(entry.info.requestId);
                                return (
                                    <li
                                        key={`${entry.file.name}-${position}`}
                                        className="flex flex-wrap items-center gap-3 rounded-lg border border-border px-4 py-2.5 text-body-sm"
                                    >
                                        <span className="min-w-0 flex-1 truncate text-ink">{entry.file.name}</span>
                                        <span className="text-muted">
                                            → IR-{entry.info.requestId} · {imagingTypeLabel(order?.imagingType)}
                                        </span>
                                        <button
                                            type="button"
                                            className="btn btn-link h-auto text-caption"
                                            onClick={() => {
                                                setPicked(picked.filter((_, index) => index !== position));
                                                setPickErrors([]);
                                            }}
                                        >
                                            Bỏ
                                        </button>
                                    </li>
                                );
                            })}
                        </ul>
                        <div className="flex justify-end">
                            <button type="button" className="btn btn-primary" disabled={over.length > 0 || reading} onClick={startReview}>
                                Đối chiếu {picked.length} file
                            </button>
                        </div>
                    </div>
                )}
                {errors.length > 0 && (
                    <div role="alert" className="alert alert-danger flex flex-col gap-1">
                        {errors.map((error) => (
                            <span key={error}>{error}</span>
                        ))}
                    </div>
                )}
                {sentMessage && (
                    <p role="status" className="alert alert-success">
                        {sentMessage}
                    </p>
                )}
                <div className="flex flex-wrap justify-between gap-3 border-t border-border pt-4">
                    <button type="button" className="btn btn-secondary" onClick={() => goStep(STEP.ENTER)}>
                        Quay lại
                    </button>
                    <button type="button" className="btn btn-primary" disabled={busy || picked.length > 0 || !received.some((order) => remaining(order) === 0)} onClick={send}>
                        {busy && <span className="btn-spinner" aria-hidden="true" />}
                        Gửi bác sĩ
                    </button>
                </div>
            </div>
        );
    };

    const renderStep = () => {
        if (step === STEP.MANUAL)
            return (
                <ManualUploadStep
                    orders={received}
                    initialOrderId={manual?.orderId}
                    splitDicom={splitDicom}
                    onDicomOnly={(count) => {
                        setPickErrors((current) => [...current, `${count} file DICOM đọc được, đã chuyển vào danh sách file DICOM để đối chiếu tự động.`]);
                        goStep(STEP.PHOTOS);
                    }}
                    onBack={() => {
                        setManual(null);
                        goStep(STEP.PHOTOS);
                    }}
                    onUpload={(next) => {
                        setManual(next);
                        goStep(STEP.MANUAL_REVIEW);
                    }}
                />
            );
        if (step === STEP.MANUAL_REVIEW)
            return (
                <ManualReviewStep
                    patient={patient}
                    order={orderOf(manual.orderId)}
                    files={manual.files}
                    busy={busy}
                    onCancel={() => goStep(STEP.MANUAL)}
                    onLink={linkManual}
                />
            );
        if (step === STEP.RECEIVE) return renderReceive();
        if (step === STEP.ENTER) return renderEnter();
        if (step === STEP.REVIEW)
            return (
                <DicomReviewStep
                    items={review.items}
                    index={review.index}
                    orderOf={orderOf}
                    busy={busy}
                    onSelect={(index) => setReview({ ...review, index })}
                    onAccept={accept}
                    onDrop={() => mark("drop")}
                />
            );
        return renderPhotos();
    };

    return (
        <div className="flex flex-col gap-5">
            <h1 className="sr-only">Chụp chiếu</h1>
            {loadError && (
                <p role="alert" className="alert alert-danger">
                    {loadError}
                </p>
            )}
            <div className="flex flex-col gap-5 lg:flex-row lg:items-start">
                <ImagingQueuePanel items={items} selectedId={patient?.id} onSelect={selectPatient} loading={loading} />

                <div className="flex min-w-0 flex-1 flex-col gap-4">
                    <AppointmentTabs tabs={TABS} selected={tab} onSelect={setTab} idPrefix="imaging" labelledBy={undefined} />
                    <div id="imaging-panel" role="tabpanel" aria-labelledby={`imaging-tab-${tab}`} className="flex flex-col gap-4">
                        <div hidden={tab !== "device"}>
                            {/* A new patient starts a new case on the machine: nothing typed, shot or exported for the
                                previous patient (or their requests) is left there */}
                            <CaptureSoftwarePanel
                                key={patient?.id ?? "none"}
                                devices={devices}
                                services={services}
                                fillFrom={patient && received.length ? { ...patient, orders: received } : null}
                                onExported={(file, patientCode, accession) => setExports((current) => [...current, { file, patientCode, accession }])}
                                onBackToOze={() => {
                                    setTab("oze");
                                    if (patient && received.length && (step === STEP.ENTER || step === STEP.RECEIVE)) goStep(STEP.PHOTOS);
                                }}
                            />
                        </div>
                        {tab === "oze" &&
                            (patient ? (
                                <div className="flex min-w-0 flex-1 flex-col gap-4">
                                    <ImagingPatientCard
                                        patient={{
                                            name: patient.patientName,
                                            code: patient.patientCode,
                                            gender: patient.gender,
                                            birthDate: patient.dateOfBirth,
                                        }}
                                    />
                                    <ImagingRequestCard orders={orders} onReceive={received.length ? () => goStep(STEP.RECEIVE) : undefined} />
                                    <section aria-label="Các bước chụp" className="card-app flex flex-col gap-5 px-5 py-4">
                                        <ImagingSteps current={SHOWN_STEP[step] ?? step} />
                                        {renderStep()}
                                    </section>
                                </div>
                            ) : (
                                !loading && (
                                    <div className="card-app flex min-w-0 flex-1 flex-col items-center py-16 text-center">
                                        <p className="text-title text-ink">Chưa có chỉ định chụp</p>
                                        <p className="mt-1 text-body-sm text-muted">Khi bác sĩ gửi chỉ định, bệnh nhân sẽ hiện ở hàng chờ bên trái.</p>
                                    </div>
                                )
                            ))}
                    </div>
                </div>
            </div>

            {removing && (
                <ConfirmExamDialog
                    title="Xoá ảnh"
                    description={`Xoá ${removing.image.fileName} khỏi IR-${removing.order.id}? Sau khi xoá có thể tải ảnh khác vào chỗ này.`}
                    confirmLabel="Xoá ảnh"
                    busy={busy}
                    onConfirm={removeImage}
                    onClose={() => setRemoving(null)}
                />
            )}

            {outOfOrder && patient && (
                <ConfirmExamDialog
                    title="Gọi không theo thứ tự"
                    description={`${outOfOrder} (${patient.patientName})`}
                    confirmLabel="Vẫn gọi vào chụp"
                    busy={busy}
                    onConfirm={() => callIn(true)}
                    onClose={() => setOutOfOrder(null)}
                />
            )}
        </div>
    );
};

export default ImagingCapturePage;
