import api from "./api";
import { call } from "./receptionService";

// ICD-10 codes (final diagnosis) and procedure names (treatment sessions), kept in the database (CatalogsController).
// Every staff member reads them; the clinic manager adds, changes and turns them off. The lists are small, so the
// search and paging of the admin pages are done here.

export const CATALOG_PAGE_SIZE = 15;
export const CATALOG_LIMITS = { CODE_MAX: 20, NAME_MAX: 300, GROUP_MAX: 200, PRICE_MAX: 1_000_000_000 };

// Texts of ErrorConstants.CatalogMessage
const MESSAGES = {
    "ICD-10 code not found.": "Mã ICD-10 không còn tồn tại.",
    "This ICD-10 code is already in the list.": "Mã ICD-10 này đã có trong danh mục.",
    "The ICD-10 code is required and has at most 20 characters.": "Mã ICD-10 bắt buộc, tối đa 20 ký tự.",
    "The disease name is required and has at most 300 characters.": "Tên bệnh bắt buộc, tối đa 300 ký tự.",
    "The group name has at most 200 characters.": "Tên nhóm tối đa 200 ký tự.",
    "ICD-10 code saved.": "Đã lưu mã ICD-10.",
    "Choose an ICD-10 code from the clinic's list.": "Chọn mã ICD-10 trong danh mục của phòng khám.",
    "Procedure not found.": "Thủ thuật không còn tồn tại.",
    "A procedure with this name is already in the list.": "Thủ thuật này đã có trong danh mục.",
    "The procedure name is required and has at most 300 characters.": "Tên thủ thuật bắt buộc, tối đa 300 ký tự.",
    "Choose a unit from the list.": "Chọn đơn vị trong danh sách.",
    "Enter the procedure price: a whole number of VND from 0 to 1,000,000,000.": "Nhập đơn giá: số nguyên từ 0 đến 1.000.000.000 ₫.",
    "Procedure saved.": "Đã lưu thủ thuật.",
    "Choose each procedure from the clinic's list.": "Chọn thủ thuật trong danh mục của phòng khám.",
};
// Errors shown on a field of the form instead of the whole form
const FIELD_OF = {
    "This ICD-10 code is already in the list.": "code",
    "The ICD-10 code is required and has at most 20 characters.": "code",
    "The disease name is required and has at most 300 characters.": "name",
    "The group name has at most 200 characters.": "groupName",
    "A procedure with this name is already in the list.": "name",
    "The procedure name is required and has at most 300 characters.": "name",
    "Choose a unit from the list.": "unit",
    "Enter the procedure price: a whole number of VND from 0 to 1,000,000,000.": "price",
};

export const catalogMessage = (message) => MESSAGES[message] ?? message;

const toFailure = (result) => {
    const text = MESSAGES[result.message] ?? result.message ?? "Có lỗi xảy ra, vui lòng thử lại sau.";
    const field = FIELD_OF[result.message];
    return { ...result, errors: field ? { [field]: text } : { form: text } };
};

const toSaveResult = (result) => (result.success ? { ...result, message: catalogMessage(result.message) } : toFailure(result));

// Lower case, no Vietnamese accents: "Sâu ngà" and "sau nga" match
export const foldText = (value) =>
    String(value ?? "")
        .normalize("NFD")
        .replace(/[̀-ͯ]/g, "")
        .replace(/đ/g, "d")
        .replace(/Đ/g, "D")
        .toLowerCase()
        .trim();

// Search, then page, the list the backend returned
const pageOf = (items, { search = "", status = "", page = 1, pageSize = CATALOG_PAGE_SIZE }, fields) => {
    const query = foldText(search);
    const filtered = items
        .filter((item) => !status || (status === "active" ? item.isActive : !item.isActive))
        .filter((item) => !query || fields(item).some((field) => foldText(field).includes(query)));
    const totalItems = filtered.length;
    const totalPages = Math.max(1, Math.ceil(totalItems / pageSize));
    const currentPage = Math.min(Math.max(1, page), totalPages);
    const start = (currentPage - 1) * pageSize;
    return { items: filtered.slice(start, start + pageSize), totalItems, totalPages, page: currentPage, pageSize };
};

// ---- ICD-10 ----

const toIcd10 = (item) => ({ id: item.id, code: item.code, name: item.name, groupName: item.groupName ?? "", isActive: Boolean(item.isActive) });

// Admin page: every code, turned off ones too
export const getIcd10Page = async (query = {}) => {
    const result = await call(() => api.get("/api/icd10-codes", { params: { includeInactive: true } }));
    if (!result.success) return result;
    return { ...result, data: pageOf((result.data ?? []).map(toIcd10), query, (item) => [item.code, item.name, item.groupName]) };
};

// Codes the doctor can choose (active only), read once per page load
let activeIcd10 = null;
export const getActiveIcd10Codes = async () => {
    if (activeIcd10) return activeIcd10;
    const result = await call(() => api.get("/api/icd10-codes"));
    if (!result.success) return result;
    activeIcd10 = { ...result, data: (result.data ?? []).map(toIcd10) };
    return activeIcd10;
};

const icd10Body = (form) => ({ code: form.code.trim().toUpperCase(), name: form.name.trim(), groupName: form.groupName.trim() || null, isActive: form.isActive });

export const saveIcd10Code = async (id, form) => {
    const result = await call(() => (id ? api.put(`/api/icd10-codes/${id}`, icd10Body(form)) : api.post("/api/icd10-codes", icd10Body(form))));
    if (result.success) activeIcd10 = null;
    return toSaveResult(result);
};

// ---- Procedures ----

const toProcedure = (item) => ({ id: item.id, name: item.name, price: Number(item.price) || 0, unit: item.unit ?? "", isActive: Boolean(item.isActive) });

// The list's entry of a typed procedure name: same name ignoring case and surrounding spaces, accents must match
// (the backend matches the same way and then charges the list's price)
export const findProcedureByName = (procedures, name) => {
    const typed = String(name ?? "").trim().normalize().toLowerCase();
    return typed ? (procedures.find((procedure) => procedure.name.trim().normalize().toLowerCase() === typed) ?? null) : null;
};

export const getProcedurePage = async (query = {}) => {
    const result = await call(() => api.get("/api/procedure-catalog", { params: { includeInactive: true } }));
    if (!result.success) return result;
    return { ...result, data: pageOf((result.data ?? []).map(toProcedure), query, (item) => [item.name]) };
};

let activeProcedures = null;
export const getActiveProcedures = async () => {
    if (activeProcedures) return activeProcedures;
    const result = await call(() => api.get("/api/procedure-catalog"));
    if (!result.success) return result;
    activeProcedures = { ...result, data: (result.data ?? []).map(toProcedure) };
    return activeProcedures;
};

// The unit is no longer asked for; an older entry keeps the one it has
const procedureBody = (form) => ({ name: form.name.trim(), price: Number(String(form.price).replace(/\D/g, "")), unit: form.unit || null, isActive: form.isActive });

export const saveProcedure = async (id, form) => {
    const result = await call(() => (id ? api.put(`/api/procedure-catalog/${id}`, procedureBody(form)) : api.post("/api/procedure-catalog", procedureBody(form))));
    if (result.success) activeProcedures = null;
    return toSaveResult(result);
};
