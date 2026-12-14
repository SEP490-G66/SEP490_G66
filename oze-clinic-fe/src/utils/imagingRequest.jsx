// Imaging orders as the technician sees them (api/imaging-requests, M6 in oze-clinic-be/docs/chuc-nang).

// RequestStatus of an imaging order. The technician cannot cancel one: only the doctor who ordered it can.
export const IMAGING_REQUEST_STATUSES = {
    PENDING: "Pending",
    IN_PROGRESS: "InProgress",
    COMPLETED: "Completed",
    CANCELLED: "Cancelled",
};

// Where the patient is in the imaging queue (one state for all the orders of the visit)
// Status of the patient in the imaging queue (all orders of the visit move together): Gọi -> Có mặt / Vắng mặt ->
// Tiếp nhận (IN_PROGRESS) -> Gửi bác sĩ (COMPLETED, the row leaves the queue)
export const IMAGING_QUEUE_STATUSES = { WAITING: "WAITING", SKIPPED: "SKIPPED", CALLED: "CALLED", ATTENDED: "ATTENDED", IN_PROGRESS: "IN_PROGRESS" };

export const IMAGING_REQUEST_STATUS_LABELS = {
    Pending: { label: "Chờ chụp", badge: "badge-neutral" },
    InProgress: { label: "Đang chụp", badge: "badge-info" },
    Completed: { label: "Hoàn tất", badge: "badge-success" },
    Cancelled: { label: "Đã huỷ", badge: "badge-neutral" },
};

// Vietnamese labels of the imaging types of orders made before imaging services were kept in the database.
// A newer order already carries the service name.
export const IMAGING_TYPE_LABELS = {
    "Periapical X-ray": "Phim quanh chóp",
    Panoramic: "Phim toàn cảnh (Panorama)",
    Cephalometric: "Phim sọ nghiêng",
    CBCT: "CT Cone beam (CBCT)",
    "Intraoral Photo": "Ảnh chụp trong miệng",
};

export const imagingTypeLabel = (type) => IMAGING_TYPE_LABELS[type] ?? type ?? "";

// Device modality of the old order types (ImagingCaptureConstants.ModalityByImagingType). A newer order brings its
// modality from the backend (modality of the queue row). Types with none are uploaded by hand.
export const IMAGING_TYPE_MODALITY = {
    Panoramic: "PANORAMIC",
    "Periapical X-ray": "PERIAPICAL",
    Cephalometric: "CEPHALOMETRIC",
    CBCT: "CBCT",
};

// Suggested exposure per order type, filled in for the technician (who can change it), with the usual range of
// dental X-ray units. Reference values for the demo only: a real unit uses the maker's presets for the patient
// (child / adult, small / large build). TODO(be): move these to the system settings or the device presets.
export const EXPOSURE_PRESETS = {
    Panoramic: {
        kv: { suggested: 70, min: 60, max: 90 },
        ma: { suggested: 10, min: 4, max: 15 },
        seconds: { suggested: 14, min: 10, max: 20 },
    },
    "Periapical X-ray": {
        kv: { suggested: 70, min: 60, max: 70 },
        ma: { suggested: 7, min: 4, max: 8 },
        seconds: { suggested: 0.2, min: 0.05, max: 1 },
    },
};

// Exposure preset of an order: of its type, else of its device modality
const PRESET_TYPE_BY_MODALITY = { PANORAMIC: "Panoramic", PERIAPICAL: "Periapical X-ray" };
export const exposurePreset = (imagingType, modality) => EXPOSURE_PRESETS[imagingType] ?? EXPOSURE_PRESETS[PRESET_TYPE_BY_MODALITY[modality]];

// { kv, ma, seconds } to fill in a new capture form; empty when the order has no preset
export const suggestedExposure = (imagingType, modality) => {
    const preset = exposurePreset(imagingType, modality);
    return preset
        ? { kv: preset.kv.suggested, ma: preset.ma.suggested, seconds: preset.seconds.suggested }
        : { kv: "", ma: "", seconds: "" };
};

// State of a device (GET api/imaging-devices); it only takes an order while READY.
export const DEVICE_READY = "READY";
export const DEVICE_STATE_LABELS = {
    READY: "Sẵn sàng",
    BUSY: "Đang bận",
    INITIALIZING: "Đang khởi động",
    OFFLINE: "Đã tắt",
    ERROR: "Lỗi",
};

export const deviceStateLabel = (state) => DEVICE_STATE_LABELS[state] ?? state ?? "";

// Film types a device takes (supportedModalities of GET api/imaging-devices).
export const MODALITY_LABELS = {
    PANORAMIC: "Toàn cảnh",
    PERIAPICAL: "Quanh chóp",
    BITEWING: "Cắn cánh",
    CEPHALOMETRIC: "Cephalometric",
    CBCT: "CBCT",
};

export const modalitiesText = (modalities) => (modalities ?? []).map((modality) => MODALITY_LABELS[modality] ?? modality).join(", ");

// Every device, each marked supported when it takes the order's modality: supported and ready first, then supported, then the others.
// orderModality: modality the backend gives the order; an old order without one falls back to its type.
export const devicesForImagingType = (devices, type, orderModality) => {
    const modality = orderModality ?? IMAGING_TYPE_MODALITY[type];
    const rank = (device) => (device.supported ? 2 : 0) + (device.state === DEVICE_READY ? 1 : 0);
    return (devices ?? [])
        .map((device) => ({ ...device, supported: Boolean(modality && device.supportedModalities?.includes(modality)) }))
        .sort((a, b) => rank(b) - rank(a));
};

// "Máy chụp" block of the capture screen.
export const CAPTURE_STATES = {
    READY: "ready",
    CAPTURING: "capturing",
    COMPLETED: "completed",
    FAILED: "failed",
    UNSUPPORTED: "unsupported",
    UNAVAILABLE: "unavailable",
};

export const CAPTURE_STATE_LABELS = {
    ready: { label: "Sẵn sàng", badge: "badge-success" },
    capturing: { label: "Đang chụp", badge: "badge-info" },
    completed: { label: "Hoàn tất", badge: "badge-success" },
    failed: { label: "Lỗi", badge: "badge-danger" },
    unsupported: { label: "Không hỗ trợ", badge: "badge-neutral" },
    unavailable: { label: "Không sẵn sàng", badge: "badge-warning" },
};

export const CAPTURE_IMAGE_COUNT_MAX = 10;

// "Tải ảnh thủ công"
export const MANUAL_UPLOAD_EXTENSIONS = [".dcm", ".jpg", ".jpeg", ".png"];
export const MANUAL_UPLOAD_MAX_MB = 50;

// How the doctor gives the area of an imaging service (Service.ImagingAreaMode, ImagingServiceConstants)
export const IMAGING_AREA_MODES = { TEETH: "TEETH", SIDES: "SIDES", FIXED: "FIXED" };
export const IMAGING_AREA_MODE_OPTIONS = [
    { value: IMAGING_AREA_MODES.TEETH, label: "Chọn răng trên sơ đồ" },
    { value: IMAGING_AREA_MODES.SIDES, label: "Chọn theo danh sách vùng" },
    { value: IMAGING_AREA_MODES.FIXED, label: "Vùng cố định" },
];

// Jaws of the dental chart of a TEETH service (empty = both)
export const JAWS = { UPPER: "UPPER", LOWER: "LOWER" };
export const JAW_OPTIONS = [
    { value: JAWS.UPPER, label: "Hàm trên" },
    { value: JAWS.LOWER, label: "Hàm dưới" },
];

// Device modalities an imaging service can be taken on
export const IMAGING_SERVICE_MODALITIES = ["PANORAMIC", "PERIAPICAL", "CEPHALOMETRIC", "CBCT"];

// ImagingAreaOptions keeps its choices in one text, separated by ";"
export const AREA_OPTION_SEPARATOR = ";";
export const splitAreaOptions = (text) =>
    (text ?? "")
        .split(AREA_OPTION_SEPARATOR)
        .map((option) => option.trim())
        .filter(Boolean);

// ---- Receive and DICOM upload on "Chụp chiếu" ----

// What the capture software takes as Sex
export const DICOM_SEX = { Male: "M", Female: "F", Other: "O" };
export const DICOM_SEX_LABELS = { M: "Nam", F: "Nữ", O: "Khác" };

// Rows compared between the request and an uploaded DICOM file (DicomFieldCheck.field)
export const DICOM_FIELD_LABELS = {
    accession: "Mã mục chụp",
    patientCode: "Mã BN",
    patientName: "Họ tên",
    birthDate: "Ngày sinh",
    sex: "Giới tính",
    service: "Kiểu chụp",
    area: "Vùng chụp",
};

// Why a file cannot go to the store (ImagingDicomConstants.Error*)
export const DICOM_ERRORS = {
    NOT_DICOM: "NOT_DICOM",
    NO_ACCESSION: "NO_ACCESSION",
    REQUEST_NOT_FOUND: "REQUEST_NOT_FOUND",
    OTHER_PATIENT: "OTHER_PATIENT",
    NOT_RECEIVED: "NOT_RECEIVED",
    CLOSED: "CLOSED",
    DUPLICATE: "DUPLICATE",
    FULL: "FULL",
    MISMATCH: "MISMATCH",
};

// patientCode: the patient chosen on "Chụp chiếu"; patientId: the Patient ID written in the file
export const dicomErrorText = ({ fileName, accession, patientId, error }, patientCode) => {
    const name = `"${fileName}"`;
    switch (error) {
        case DICOM_ERRORS.NOT_DICOM:
            return `${name} không phải file DICOM hợp lệ.`;
        case DICOM_ERRORS.NO_ACCESSION:
            return `${name} không có mã mục chụp (Accession), không biết thuộc chỉ định nào.`;
        case DICOM_ERRORS.REQUEST_NOT_FOUND:
            return `${name} có mã mục chụp ${accession}, không có chỉ định chụp nào mang mã này.`;
        case DICOM_ERRORS.OTHER_PATIENT:
            return `${name} là file của ${accession}${patientId ? ` (bệnh nhân ${patientId})` : ""}, không phải chỉ định của bệnh nhân đang chọn${patientCode ? ` (${patientCode})` : ""}. Trên Phần mềm máy chụp, bấm "Ca mới", "Điền theo bệnh nhân đang chọn ở OZE" rồi chụp và xuất lại.`;
        case DICOM_ERRORS.NOT_RECEIVED:
            return `${name} thuộc ${accession} nhưng mục này chưa tiếp nhận.`;
        case DICOM_ERRORS.CLOSED:
            return `${name} thuộc ${accession}, mục này đã gửi bác sĩ.`;
        case DICOM_ERRORS.DUPLICATE:
            return `${name} đã được liên kết (trùng SOP Instance UID), không nhận lại.`;
        case DICOM_ERRORS.FULL:
            return `${name} thuộc ${accession}, mục này đã đủ ảnh.`;
        default:
            return `${name} không nhận được.`;
    }
};

// ---- "Tải ảnh thủ công" on "Chụp chiếu": when there is no DICOM file OZE can read ----

export const MANUAL_IMAGE_EXTENSIONS = [".jpg", ".jpeg", ".png", ".dcm"];
