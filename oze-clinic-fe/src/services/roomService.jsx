import api from "./api";
import { call } from "./receptionService";

// Rooms of the clinic (api/Rooms, ClinicManager only). The backend returns the whole list sorted by name;
// it is small, so the search and the paging are done here. Units live under api/Rooms/{roomId}/units.

export const ROOM_PAGE_SIZE = 10;
export const ROOM_UNIT_INITIAL_MAX = 20;

// Texts of ErrorConstants.RoomMessage / RoomUnitMessage. A room name clash belongs to the name field, the rest to the whole form.
const NAME_MESSAGES = {
    "A room with this name already exists.": "Tên phòng đã tồn tại.",
};
const FORM_MESSAGES = {
    "Room not found.": "Phòng không còn tồn tại.",
    "This room still has upcoming shifts. Move them to another room before changing its type or taking it out of service.":
        "Phòng vẫn còn ca làm sắp tới. Hãy chuyển các ca đó sang phòng khác trước khi đổi loại phòng hoặc ngừng hoạt động.",
    "Room type must be GeneralTreatment, MinorSurgery or XRay.": "Loại phòng không hợp lệ.",
    "Room status must be Active, Maintenance or Inactive.": "Trạng thái phòng không hợp lệ.",
    "Room created successfully.": "Thêm phòng thành công!",
    "Room updated successfully.": "Cập nhật phòng thành công!",
    "This room still has chairs or machines of the wrong kind for the new type.":
        "Phòng còn ghế hoặc máy không khớp loại phòng mới. Hãy xoá hoặc chuyển chúng trước khi đổi loại phòng.",
};

const UNIT_CODE_MESSAGES = {
    "A unit with this code already exists.": "Mã đã tồn tại.",
};
const UNIT_FORM_MESSAGES = {
    "Room not found.": "Phòng không còn tồn tại.",
    "Room unit not found.": "Ghế/máy không còn tồn tại.",
    "Unit status must be Active, Maintenance or Inactive.": "Trạng thái không hợp lệ.",
    "Unit kind must be Chair or Machine.": "Loại ghế/máy không hợp lệ.",
    "This unit is in use and cannot be set to Maintenance or Inactive.":
        "Đang được sử dụng. Hãy kết thúc ca hiện tại trước khi chuyển sang Bảo trì hoặc Ngừng sử dụng.",
    "This unit has queue history and cannot be deleted. Set its status to Inactive instead.":
        "Ghế/máy đã có lịch sử hàng đợi, không thể xoá. Hãy chuyển sang Ngừng sử dụng.",
    "Room unit created successfully.": "Thêm thành công!",
    "Room unit updated successfully.": "Cập nhật thành công!",
    "Room unit deleted successfully.": "Đã xoá.",
};

const toRoom = (item) => ({
    id: item.id,
    name: item.roomName,
    type: item.roomType,
    floor: item.floor ?? "",
    description: item.description ?? "",
    status: item.status,
    activeUnitCount: Number(item.activeUnitCount ?? 0),
    freeUnitCount: Number(item.freeUnitCount ?? 0),
});

const toUnit = (item) => ({
    id: item.id,
    roomId: item.roomId,
    code: item.code,
    name: item.name,
    unitKind: item.unitKind,
    status: item.status,
    note: item.note ?? "",
    inUse: Boolean(item.inUse),
});

const toApiRequest = (request) => ({
    roomName: request.name.trim(),
    roomType: request.type,
    floor: request.floor.trim() || null,
    description: request.description.trim() || null,
});

const toUnitBody = (request, { includeCode = false, includeStatus = false } = {}) => {
    const body = {
        name: request.name.trim(),
        note: request.note.trim() || null,
    };
    if (includeCode) body.code = request.code.trim();
    if (includeStatus) body.status = request.status;
    return body;
};

const normalize = (value) => (value ?? "").trim().toLowerCase();

const translateMessage = (map, message, fallback) => map[message] ?? fallback ?? message ?? "Có lỗi xảy ra, vui lòng thử lại sau.";

// The page reads errors.name / errors.form, so a failure is put on the field it is about
const toFailure = (result) => {
    if (NAME_MESSAGES[result.message]) return { ...result, errors: { name: NAME_MESSAGES[result.message] } };
    return { ...result, errors: { form: FORM_MESSAGES[result.message] ?? result.message ?? "Có lỗi xảy ra, vui lòng thử lại sau." } };
};

const toSaveResult = (result) =>
    result.success ? { ...result, message: FORM_MESSAGES[result.message] ?? result.message, data: toRoom(result.data) } : toFailure(result);

const toUnitFailure = (result) => {
    if (UNIT_CODE_MESSAGES[result.message]) return { ...result, errors: { code: UNIT_CODE_MESSAGES[result.message] } };
    return {
        ...result,
        errors: { form: translateMessage(UNIT_FORM_MESSAGES, result.message) },
    };
};

const toUnitSaveResult = (result, { createdNoun } = {}) => {
    if (!result.success) return toUnitFailure(result);
    let message = translateMessage(UNIT_FORM_MESSAGES, result.message, result.message);
    if (createdNoun && result.message === "Room unit created successfully.") message = `Thêm ${createdNoun} thành công!`;
    if (createdNoun && result.message === "Room unit updated successfully.") message = `Cập nhật ${createdNoun} thành công!`;
    return { ...result, message, data: toUnit(result.data) };
};

// keyword matches the name, floor or description; type / status: "" (all) or a ROOM_TYPES / ROOM_STATUSES value of utils/constants/room.
export const getRooms = async ({ keyword = "", type = "", status = "", page = 1, pageSize = ROOM_PAGE_SIZE } = {}) => {
    const result = await call(() => api.get("/api/Rooms", { params: { roomType: type || undefined, status: status || undefined } }));
    if (!result.success) return result;

    const search = normalize(keyword);
    const filtered = result.data
        .map(toRoom)
        .filter((room) => !search || [room.name, room.floor, room.description].some((field) => normalize(field).includes(search)));

    const totalItems = filtered.length;
    const totalPages = Math.max(1, Math.ceil(totalItems / pageSize));
    const currentPage = Math.min(Math.max(1, page), totalPages);
    const start = (currentPage - 1) * pageSize;

    return { ...result, data: { items: filtered.slice(start, start + pageSize), page: currentPage, pageSize, totalItems, totalPages } };
};

export const getRoomById = async (id) => {
    const result = await call(() => api.get(`/api/Rooms/${id}`));
    return result.success ? { ...result, data: toRoom(result.data) } : { ...result, errors: { form: FORM_MESSAGES[result.message] ?? result.message } };
};

// request: { name, type, floor, description, initialUnitCount? }. A new room is always active (the backend sets it).
export const createRoom = async (request) => {
    const body = { ...toApiRequest(request) };
    if (request.initialUnitCount != null) body.initialUnitCount = Number(request.initialUnitCount);
    const result = await toSaveResult(await call(() => api.post("/api/Rooms", body)));
    if (!result.success) return result;
    const count = Number(request.initialUnitCount ?? 0);
    if (count > 0 && result.message === "Thêm phòng thành công!") {
        const noun = request.type === "XRay" ? "máy" : "ghế";
        return { ...result, message: `${result.message} Đã tạo ${count} ${noun}.` };
    }
    return result;
};

// request: { name, type, floor, description, status }.
export const updateRoom = async (id, request) =>
    toSaveResult(await call(() => api.put(`/api/Rooms/${id}`, { ...toApiRequest(request), status: request.status })));

export const getRoomUnits = async (roomId) => {
    const result = await call(() => api.get(`/api/Rooms/${roomId}/units`));
    if (!result.success) return { ...result, errors: { form: translateMessage(UNIT_FORM_MESSAGES, result.message) } };
    const items = Array.isArray(result.data) ? result.data.map(toUnit) : [];
    return { ...result, data: items };
};

// request: { code, name, note }. Status starts Active; UnitKind comes from the room type on the backend.
export const createRoomUnit = async (roomId, request, { noun = "ghế" } = {}) =>
    toUnitSaveResult(await call(() => api.post(`/api/Rooms/${roomId}/units`, toUnitBody(request, { includeCode: true }))), {
        createdNoun: noun,
    });

// request: { name, status, note }. Code is immutable after create.
export const updateRoomUnit = async (roomId, unitId, request, { noun = "ghế" } = {}) =>
    toUnitSaveResult(await call(() => api.put(`/api/Rooms/${roomId}/units/${unitId}`, toUnitBody(request, { includeStatus: true }))), {
        createdNoun: noun,
    });

export const deleteRoomUnit = async (roomId, unitId) => {
    const result = await call(() => api.delete(`/api/Rooms/${roomId}/units/${unitId}`));
    if (!result.success) return toUnitFailure(result);
    return { ...result, message: translateMessage(UNIT_FORM_MESSAGES, result.message, result.message) };
};
