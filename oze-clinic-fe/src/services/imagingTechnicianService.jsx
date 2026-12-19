import api from "./api";
import { call } from "./receptionService";
import { loadPicture, releasePictures } from "./imagingPictures";

// Imaging technician ("Chụp chiếu", "Lịch sử chụp chiếu"). Every call returns the ApiResponse shape
// ({ success, message, data, errors }).
// Real API: the queue and "Hoàn thành" (ImagingRequestsController), devices, capture and manual upload
// (ImagingCapturesController), history (ImagingHistoryController).

const MESSAGES = [
    [/imaging request is Cancelled/i, "Bác sĩ đã huỷ chỉ định này."],
    [/imaging request is Completed/i, "Chỉ định này đã hoàn tất (máy đã gửi kết quả)."],
    [/Imaging request not found/i, "Không tìm thấy chỉ định chụp."],
    [/Status must be Completed or Cancelled/i, "Trạng thái lọc không hợp lệ."],
    [/start date must not be after the end date/i, "Ngày bắt đầu không được sau ngày kết thúc."],
    [/X-ray device is not reachable/i, "Không kết nối được máy chụp. Vui lòng thử lại sau."],
    [/X-ray device refused the capture/i, "Máy chụp từ chối lệnh chụp. Kiểm tra lại máy và thông số."],
    [/X-ray device cannot take/i, "Máy chụp không hỗ trợ loại phim này. Vui lòng tải ảnh thủ công."],
    [/capture is already running/i, "Chỉ định này đang có một lượt chụp chạy."],
    [/Capture not found/i, "Không tìm thấy phiên chụp."],
    [/Cannot cancel because the capture is/i, "Lượt chụp đã kết thúc, không huỷ được nữa."],
    [/select an X-ray device/i, "Vui lòng chọn máy chụp."],
    [/Number of images must be between/i, "Số ảnh phải từ 1 đến 10."],
    [/choose at least one image/i, "Vui lòng chọn ít nhất một ảnh."],
    [/at most 10 images/i, "Mỗi lần tải tối đa 10 ảnh."],
    [/is not a supported image/i, "Chỉ nhận ảnh .png, .jpg, .jpeg hoặc .dcm."],
    [/larger than 20 MB/i, "Mỗi ảnh tối đa 20 MB."],
    [/is empty./i, "Có ảnh bị rỗng, vui lòng chọn lại."],
    [/has not been received yet/i, "Chỉ định này chưa được tiếp nhận."],
    [/needs \d+ image\(s\) but has/i, "Chỉ định này chưa đủ số ảnh bác sĩ yêu cầu."],
    [/different patients cannot be received together/i, "Chỉ tiếp nhận cùng lúc các chỉ định của một bệnh nhân."],
    [/and cannot be received/i, "Có chỉ định đã được tiếp nhận hoặc đã đóng. Tải lại hàng chờ."],
    [/choose the imaging requests to receive/i, "Không có chỉ định nào để tiếp nhận."],
    [/is not a DICOM file OZE can read/i, "File không phải DICOM đọc được."],
    [
        /^(.*) is for accession (.+), not for imaging request (IR-\d+)\.$/i,
        (match) => `${match[1]} là file của ${match[2]}, không phải của ${match[3]}. Chọn đúng file đã xuất cho ${match[3]}.`,
    ],
    [/cannot be accepted: DUPLICATE/i, "File này đã có trong kho ảnh."],
    [/cannot be accepted: FULL/i, "Chỉ định đã đủ số ảnh."],
    [/cannot be accepted: MISMATCH/i, "Thông tin trong file lệch với phiếu OZE."],
    [/cannot be accepted: (CLOSED|NOT_RECEIVED|REQUEST_NOT_FOUND)/i, "Chỉ định này không còn nhận ảnh."],
    [/choose a DICOM file/i, "Vui lòng chọn file DICOM."],
    [/enter the image source/i, "Vui lòng nhập nguồn ảnh / thiết bị chụp."],
    [/must be at most \d+ characters/i, "Nội dung nhập quá dài."],
    [/is not a JPG\/PNG image or a \.dcm file/i, "Chỉ nhận ảnh JPG/PNG hoặc file .dcm."],
    [/is a readable DICOM file/i, "File DICOM đọc được, hãy tải bằng nút Chọn file .dcm."],
    [/has already been uploaded/i, "Ảnh này đã được liên kết (trùng nội dung), không nhận lại."],
    [/needs only \d+ more image/i, "Số ảnh chọn nhiều hơn số ảnh chỉ định còn thiếu."],
    [/entered details do not match the request/i, "Thông tin KTV nhập không khớp với phiếu."],
    [/enter the patient ID, patient name and accession number/i, "Nhập Patient ID, Patient Name và Mã mục chụp."],
    [/Birth date must be yyyy-mm-dd/i, "Birth Date phải có dạng yyyy-mm-dd."],
    [/no sample picture for imaging service/i, "Máy chụp không có kiểu chụp này."],
    [/Device .* cannot take/i, "Máy đang chọn không chụp được kiểu chụp này. Đổi máy chụp."],
    [/Patient ID must be BN followed by 6 digits/i, "Patient ID có dạng BN và 6 chữ số, ví dụ BN000283."],
    [/Patient name must be letters only/i, "Patient Name chỉ gồm chữ cái và khoảng trắng, tối đa 64 ký tự."],
    [/Accession number must be IR- followed by/i, "Mã mục chụp có dạng IR- và số chỉ định, ví dụ IR-130."],
    [/Area must be at most \d+ characters/i, "Vùng chụp tối đa 64 ký tự."],
    [/Image not found in imaging request/i, "Ảnh không còn trong kho. Tải lại hàng chờ."],
    [/has been sent to the doctor; its images can no longer be removed/i, "Chỉ định đã gửi bác sĩ, không xoá ảnh được nữa."],
    // "Gọi vào chụp" / "Có mặt" / "Vắng mặt" / "Tiếp nhận"
    [/Only a number that is waiting can be called/i, "Bệnh nhân đã được gọi hoặc đã vào phòng chụp. Tải lại hàng chờ."],
    [/You already have a patient called|already have a patient in the imaging room/i, "Bạn đang có bệnh nhân được gọi hoặc đang chụp. Hoàn thành hoặc báo vắng mặt trước khi gọi người tiếp theo."],
    [/Only a called patient can be marked present/i, "Chỉ báo có mặt được bệnh nhân vừa gọi."],
    [/Mark the patient present before starting/i, "Bấm “Có mặt” khi bệnh nhân vào phòng chụp, rồi mới tiếp nhận."],
    [/Only a number that has been called can be skipped/i, "Chỉ báo vắng mặt được bệnh nhân đã gọi."],
    [/not waiting in the imaging queue/i, "Bệnh nhân không còn trong hàng chờ chụp. Tải lại hàng chờ."],
];

const translate = (response) => {
    if (response.success || !response.message) return response;
    const match = MESSAGES.find(([pattern]) => pattern.test(response.message));
    if (!match) return response;
    const [pattern, text] = match;
    return { ...response, message: typeof text === "function" ? text(response.message.match(pattern)) : text };
};

const success = (data, message = null) => ({ success: true, message, data, errors: null });

// Orders waiting (Pending) or being imaged (InProgress), oldest first; one row per order.
export const getImagingQueue = async () => {
    const response = await call(() => api.get("/api/imaging-requests/queue"));
    return response.success ? { ...response, data: response.data ?? [] } : translate(response);
};

// Marks the order done: the doctor is told and the patient goes back to the top of the exam queue.
// After a capture on the device the backend has already completed the order when the pictures arrived: that counts as done.
export const completeImagingRequest = async (id) => {
    const response = await call(() => api.post(`/api/imaging-requests/${id}/complete`));
    if (!response.success && /imaging request is Completed/i.test(response.message ?? "")) return success(null);
    return translate(response);
};

// "Gọi vào chụp": the patient of this order (all their orders) is told to come to the imaging room. data: their queue rows.
// With others waiting ahead, the API answers code QUEUE_ERROR_CODE.CALL_OUT_OF_ORDER; once confirmed it is sent with force.
export const callImagingPatient = async (requestId, { force = false } = {}) =>
    translate(await call(() => api.post(`/api/imaging-requests/${requestId}/call`, null, { params: force ? { force: true } : undefined })));

// "Có mặt": the called patient is in the imaging room; "Tiếp nhận" (receive) comes next. data: their queue rows.
export const markImagingPresent = async (requestId) => translate(await call(() => api.post(`/api/imaging-requests/${requestId}/attend`)));

// "Vắng mặt": the called patient is not there and waits again behind the others ("Đã bỏ qua"); they are told. data: their queue rows.
export const markImagingAbsent = async (requestId) => translate(await call(() => api.post(`/api/imaging-requests/${requestId}/absent`)));

// ---- Receive and DICOM upload (the capture software exports .dcm files; OZE routes each one by its Accession No.) ----

// Receives every given request of one patient at once (one identity check). data: their queue rows.
export const receiveImagingRequests = async (requestIds) =>
    translate(await call(() => api.post("/api/imaging-requests/receive", { requestIds })));

// Reads the chosen .dcm files and matches each one with its request; nothing is stored.
// data: [{ fileName, error, accession, requestId, sopInstanceUid, checks: [{ field, fileValue, ozeValue, status }], previewDataUrl }]
export const inspectDicomFiles = async (patientId, files) => {
    const form = new FormData();
    files.forEach((file) => form.append("files", file));
    return translate(
        await call(() => api.post(`/api/patients/${patientId}/imaging-dicom/inspect`, form, { headers: { "Content-Type": "multipart/form-data" } })),
    );
};

// Keeps one checked file in the store of its request. data: { resultId, fileName, fileUrl, source, createdAt }
export const acceptDicomFile = async (requestId, file) => {
    const form = new FormData();
    form.append("file", file);
    return translate(await call(() => api.post(`/api/imaging-requests/${requestId}/dicom`, form, { headers: { "Content-Type": "multipart/form-data" } })));
};

// Removes a picture from the store of a request not sent to the doctor yet
export const deleteImagingImage = async (requestId, resultId) =>
    translate(await call(() => api.delete(`/api/imaging-requests/${requestId}/images/${resultId}`)));

// ---- Capture on the X-ray device (ImagingCapturesController; the backend talks to oze-xray-simulator) ----

// These calls answer 503 when the simulator is off: the capture block says so and keeps "Tải ảnh thủ công",
// instead of the whole app leaving for the error page.
const DEVICE_CALL = { skipErrorPage: true };

// The X-ray devices and their state: [{ id, name, serialNumber, supportedModalities: ["PANORAMIC"…], state: "READY"… }].
export const getImagingDevices = async () => {
    const response = translate(await call(() => api.get("/api/imaging-devices", DEVICE_CALL)));
    return response.success ? { ...response, data: response.data ?? [] } : response;
};

// "Tải ảnh thủ công" when there is no DICOM file OZE can read (.jpg, .png, or a .dcm OZE cannot read).
// details: { source, patientCode, patientName, service, area }, read on the source record;
// the backend keeps the pictures only when they match the request. data: [{ resultId, fileName, fileUrl, source, createdAt }]
export const uploadManualImages = async (requestId, files, details) => {
    const form = new FormData();
    files.forEach((file) => form.append("files", file));
    Object.entries(details).forEach(([key, value]) => form.append(key, value ?? ""));
    return translate(
        await call(() => api.post(`/api/imaging-requests/${requestId}/manual-images`, form, { headers: { "Content-Type": "multipart/form-data" } })),
    );
};

// ---- History ("Lịch sử chụp chiếu"): done or cancelled orders ----

// filters: { keyword, imagingType, status, from, to (yyyy-mm-dd), page, pageSize }.
// data: { items, page, pageSize, totalItems, totalPages } (the table and the pager read these names).
export const getImagingHistory = async ({ keyword = "", imagingType = "", status = "", from = "", to = "", page = 1, pageSize = 10 } = {}) => {
    const params = { keyword: keyword || undefined, imagingType: imagingType || undefined, status: status || undefined, from: from || undefined, to: to || undefined, page, pageSize };
    const response = translate(await call(() => api.get("/api/imaging-history", { params })));
    if (!response.success) return response;
    const data = response.data ?? {};
    return {
        ...response,
        data: { items: data.items ?? [], page: data.pageNumber ?? page, pageSize: data.pageSize ?? pageSize, totalItems: data.totalCount ?? 0, totalPages: Math.max(1, data.totalPages ?? 1) },
    };
};

// Object URLs made by getImagingHistoryDetail; call when the detail is closed.
export const releaseImagingHistoryPictures = (detail) => {
    releasePictures(detail?.images);
};

export const getImagingHistoryDetail = async (id) => {
    const response = translate(await call(() => api.get(`/api/imaging-history/${id}`)));
    if (!response.success) return response;
    const images = await Promise.all((response.data.images ?? []).map(loadPicture));
    return { ...response, data: { ...response.data, images } };
};

// ---- Simulated capture software on "Chụp chiếu" (OZE forwards to oze-xray-simulator; nothing is stored) ----

// shot: { patientId, patientName, accessionNumber, serviceCode, modality, area, deviceId, sequenceNumber }.
// Errors come back as a JSON blob: read the message out of it.
const consoleCall = async (path, shot) => {
    try {
        const response = await api.post(`/api/imaging-console/${path}`, shot, { responseType: "blob", skipErrorPage: true });
        const name = /filename="?([^";]+)/.exec(response.headers?.["content-disposition"] ?? "")?.[1];
        return success({ blob: response.data, name });
    } catch (error) {
        const body = await error.response?.data
            ?.text?.()
            .then((text) => JSON.parse(text))
            .catch(() => null);
        return translate({ success: false, message: body?.message ?? "Không kết nối được máy chụp. Vui lòng thử lại sau.", data: null, errors: null });
    }
};

// data: { blob (PNG) }
export const shootOnConsole = (shot) => consoleCall("shots", shot);

// data: { blob, name } of the DICOM file
export const exportDicomOnConsole = (shot) => consoleCall("dicom", shot);

// Imaging services and the device modality each needs: [{ serviceCode, serviceName, modality, ... }]
export const getImagingServiceList = async () => {
    const response = translate(await call(() => api.get("/api/imaging-requests/services")));
    return response.success ? { ...response, data: response.data ?? [] } : response;
};

// The simulated machines: [{ id, name, supportedModalities }]
export const getConsoleDevices = async () => {
    const response = translate(await call(() => api.get("/api/imaging-console/devices")));
    return response.success ? { ...response, data: response.data ?? [] } : response;
};
