import api from "./api";
import { call } from "./receptionService";

// Rooms of the clinic (api/Rooms, ClinicManager only). The backend returns the whole list sorted by name;
// it is small, so the search and the paging are done here.

export const ROOM_PAGE_SIZE = 10;
export const ROOM_SLOT_MIN = 1;
export const ROOM_SLOT_MAX = 20;

// Texts of ErrorConstants.RoomMessage. A room name clash belongs to the name field, the rest to the whole form.
const NAME_MESSAGES = {
    "A room with this name already exists.": "Tên phòng đã tồn tại.",
};
const FORM_MESSAGES = {
    "Room not found.": "Phòng không còn tồn tại.",
    "This room still has upcoming shifts. Move them to another room before changing its type or taking it out of service.":
        "Phòng vẫn còn ca làm sắp tới. Hãy chuyển các ca đó sang phòng khác trước khi đổi loại phòng hoặc ngừng hoạt động.",
    "Room type must be GeneralTreatment, MinorSurgery or XRay.": "Loại phòng không hợp lệ.",
    "Room status must be Active or Inactive.": "Trạng thái phòng không hợp lệ.",
    "Room created successfully.": "Thêm phòng thành công!",
    "Room updated successfully.": "Cập nhật phòng thành công!",
    "Slot count must be between 1 and 20.": "Số slot phải từ 1 đến 20.",
    "Slot count cannot be lower than the number of patients currently occupying this room.":
        "Số slot không thể nhỏ hơn số bệnh nhân đang chiếm phòng.",
};

const toRoom = (item) => ({
    id: item.id,
    name: item.roomName,
    type: item.roomType,
    floor: item.floor ?? "",
    description: item.description ?? "",
    status: item.status,
    slotCount: Number(item.slotCount ?? 1),
    freeSlotCount: Number(item.freeSlotCount ?? item.slotCount ?? 0),
});

const toApiRequest = (request) => ({
    roomName: request.name.trim(),
    roomType: request.type,
    floor: request.floor.trim() || null,
    description: request.description.trim() || null,
    slotCount: Number(request.slotCount),
});

const normalize = (value) => (value ?? "").trim().toLowerCase();

// The page reads errors.name / errors.form, so a failure is put on the field it is about
const toFailure = (result) => {
    if (NAME_MESSAGES[result.message]) return { ...result, errors: { name: NAME_MESSAGES[result.message] } };
    if (result.message === "Slot count must be between 1 and 20."
        || result.message === "Slot count cannot be lower than the number of patients currently occupying this room.") {
        return { ...result, errors: { slotCount: FORM_MESSAGES[result.message] } };
    }
    return { ...result, errors: { form: FORM_MESSAGES[result.message] ?? result.message ?? "Có lỗi xảy ra, vui lòng thử lại sau." } };
};

const toSaveResult = (result) =>
    result.success ? { ...result, message: FORM_MESSAGES[result.message] ?? result.message, data: toRoom(result.data) } : toFailure(result);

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

// request: { name, type, floor, description, slotCount }. A new room is always active (the backend sets it).
export const createRoom = async (request) =>
    toSaveResult(await call(() => api.post("/api/Rooms", toApiRequest(request))));

// request: { name, type, floor, description, status, slotCount }.
export const updateRoom = async (id, request) =>
    toSaveResult(await call(() => api.put(`/api/Rooms/${id}`, { ...toApiRequest(request), status: request.status })));
