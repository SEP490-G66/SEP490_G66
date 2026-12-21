import api from "./api";
import { call } from "./receptionService";

// Services and their variants ("loại dịch vụ") of the clinic manager: api/Services and api/Services/{id}/variants.
// A service with active variants is booked by variant, so its price shows as "Từ" the cheapest active variant.
// ServiceDto has no variant count, so the variants of each service on the page are read alongside the list.
// Turning off is immediate (no date or reason on the backend); nothing is deleted, a service or variant is turned off.
// A service can be turned off while booked appointments use it (the manager is warned with their count first).

export const SERVICE_PAGE_SIZE = 10;
const CODE_PREFIX = "DV";
const GENERIC_ERROR = "Có lỗi xảy ra, vui lòng thử lại sau.";

// Texts of ErrorConstants.ServiceMessage / ServiceVariantMessage and the success texts of ClinicServiceService.
// [field, text]: a failure about one form field; a plain text: a message for the whole form or a toast.
const MESSAGES = {
    "Service not found in system": "Dịch vụ không còn tồn tại.",
    "Service code already exists in system": ["code", "Mã dịch vụ đã tồn tại."],
    "Required room type must be one of: GeneralTreatment, MinorSurgery, XRay": ["roomType", "Loại phòng không hợp lệ."],
    "Reference price must be greater than or equal to 0": ["price", "Giá tham khảo không được âm."],
    "Estimated minutes must be greater than 0": ["durationMinutes", "Thời gian phải lớn hơn 0."],
    "Imaging modality must be one of: PANORAMIC, PERIAPICAL, CEPHALOMETRIC, CBCT": ["imagingModality", "Máy chụp không hợp lệ."],
    "Imaging area mode must be one of: TEETH, SIDES, FIXED": ["imagingAreaMode", "Chọn cách chọn vùng."],
    "Please enter the area of the imaging service.": ["imagingDefaultArea", "Nhập vùng mặc định."],
    "Please enter at least one area choice.": ["imagingAreaOptions", "Nhập ít nhất một vùng."],
    "The jaws of a dental chart must be UPPER and/or LOWER.": "Hàm trên sơ đồ không hợp lệ.",
    "This service is in appointments that are not finished yet; it cannot be turned off now":
        "Dịch vụ đang có lịch hẹn chưa hoàn thành nên chưa thể ngưng hoạt động.",
    "Service variant not found in system": "Loại dịch vụ không còn tồn tại.",
    "Variant code already exists in system": ["code", "Mã loại dịch vụ đã tồn tại."],
    "Display order must be greater than or equal to 0": "Thứ tự hiển thị không hợp lệ.",
    "This variant is in appointments that are not finished yet; it cannot be turned off now":
        "Loại dịch vụ đang có lịch hẹn chưa hoàn thành nên chưa thể ngưng hoạt động.",
    "Please enter the web address (slug) of a service shown on the website.": ["websiteSlug", "Nhập đường dẫn của dịch vụ hiện trên website."],
    "The web address may only contain lowercase letters a-z, digits and dashes.": ["websiteSlug", "Đường dẫn chỉ gồm chữ thường a-z, số và dấu -."],
    "Another service already uses this web address.": ["websiteSlug", "Đường dẫn đã được dịch vụ khác dùng."],
    "Each benefit and step needs a title.": ["websiteContent", "Mỗi lợi ích và mỗi bước cần có tiêu đề."],
    "A treatment template can have at most 20 sessions.": "Template có tối đa 20 buổi.",
    "Each session of the template needs a content of at most 200 characters.": "Mỗi buổi cần có nội dung, tối đa 200 ký tự.",
    "The sessions' percentages must be whole numbers from 0 to 100 that add up to 100%.": "Phần trăm các buổi phải là số nguyên từ 0 đến 100 và cộng lại đúng 100%.",
    "The sessions' amounts must be whole đồng from 0 that add up to the price.": "Số tiền các buổi phải cộng lại đúng bằng giá.",
    "An X-ray service has no treatment sessions.": "Dịch vụ chụp chiếu không có các bước điều trị.",
    "This service has several variants: set the treatment template on each variant.": "Dịch vụ có nhiều loại: đặt các bước điều trị ở từng loại.",
    "A variant of the service is still in an appointment not done yet, so \"several variants\" cannot be turned off.": ["hasVariants", "Có loại đang nằm trong lịch hẹn chưa xong nên chưa bỏ chọn được."],
    "Turn on \"several variants\" for the service before adding variants.": "Tích \"Dịch vụ có nhiều loại\" ở form sửa dịch vụ trước khi thêm hoặc bật loại.",
    "Treatment template saved.": "Đã lưu các bước điều trị.",
    "Service created successfully": "Đã thêm dịch vụ.",
    "Service updated successfully": "Đã cập nhật dịch vụ.",
    "Service activated successfully": "Đã kích hoạt lại dịch vụ.",
    "Service deactivated successfully": "Đã ngưng hoạt động dịch vụ.",
    "Variant created successfully": "Đã thêm loại dịch vụ.",
    "Variant updated successfully": "Đã cập nhật loại dịch vụ.",
    "Variant activated successfully": "Đã kích hoạt lại loại dịch vụ.",
    "Variant deactivated successfully": "Đã ngưng hoạt động loại dịch vụ.",
};

const translate = (result) => {
    const text = MESSAGES[result.message];
    if (Array.isArray(text)) return { ...result, message: text[1], errors: result.success ? null : { [text[0]]: text[1] } };
    return { ...result, message: text ?? result.message ?? (result.success ? null : GENERIC_ERROR), errors: null };
};

const toType = (item) => ({
    id: item.id,
    serviceId: item.serviceId,
    code: item.variantCode,
    name: item.variantName,
    description: item.description ?? "",
    price: Number(item.referencePrice),
    durationMinutes: item.estimatedMinutes,
    sortOrder: item.displayOrder,
    isActive: item.isActive,
    // The sessions filled in when the doctor plans this type: [{ content, amount }]; empty = no template
    sessionTemplate: (item.sessionTemplate ?? []).map((session) => ({ content: session.content, amount: Number(session.amount) || 0 })),
});

// basePrice: the service's own price, used when it is booked without a variant.
// price / priceFrom: what the list shows, the cheapest active variant ("Từ ...") when there is one.
const toService = (item, types = []) => {
    const activePrices = types.filter((type) => type.isActive).map((type) => type.price);
    const basePrice = Number(item.referencePrice);
    return {
        id: item.id,
        code: item.serviceCode,
        name: item.serviceName,
        description: item.description ?? "",
        roomType: item.requiredRoomType ?? "",
        imagingModality: item.imagingModality ?? "",
        imagingAreaMode: item.imagingAreaMode ?? "",
        imagingDefaultArea: item.imagingDefaultArea ?? "",
        imagingAreaOptions: item.imagingAreaOptions ?? "",
        basePrice,
        price: activePrices.length ? Math.min(...activePrices) : basePrice,
        priceFrom: activePrices.length > 0,
        durationMinutes: item.estimatedMinutes,
        recallIntervalMonths: item.recallIntervalMonths,
        isActive: item.isActive,
        website: {
            show: Boolean(item.website?.show),
            slug: item.website?.slug ?? "",
            order: item.website?.order != null ? String(item.website.order) : "",
            imageUrl: item.website?.imageUrl ?? "",
            details: item.website?.details ?? "",
            benefits: (item.website?.benefits ?? []).map((benefit) => ({ icon: benefit.icon ?? "", title: benefit.title, description: benefit.description ?? "" })),
            steps: (item.website?.steps ?? []).map((step) => ({ icon: step.icon ?? "", title: step.title })),
        },
        // "Dịch vụ có nhiều loại": the sessions are set on each type instead of on the service
        hasVariants: Boolean(item.hasVariants),
        // The sessions filled in when the doctor plans the service: [{ content, amount }]; empty = no template
        sessionTemplate: (item.sessionTemplate ?? []).map((session) => ({ content: session.content, amount: Number(session.amount) || 0 })),
        typeCount: types.length,
        // The types the booking form offers: the active ones, in display order
        activeTypeNames: types
            .filter((type) => type.isActive)
            .sort((a, b) => (a.sortOrder ?? 0) - (b.sortOrder ?? 0))
            .map((type) => type.name),
    };
};

const loadTypes = async (serviceId) => {
    const result = await call(() => api.get(`/api/Services/${serviceId}/variants`));
    return result.success ? { ...result, data: result.data.map(toType) } : translate(result);
};

// status: "" (all), "active" or "inactive"; roomType: "" or a ROOM_TYPES value of utils/constants/room.
export const getServices = async ({ keyword = "", roomType = "", status = "", page = 1, pageSize = SERVICE_PAGE_SIZE } = {}) => {
    const result = await call(() =>
        api.get("/api/Services", {
            params: {
                pageNumber: page,
                pageSize,
                searchKeyword: keyword || undefined,
                requiredRoomType: roomType || undefined,
                isActive: status ? status === "active" : undefined,
                sortBy: "code",
                // The variants come with the page (manager only) instead of one call per service
                includeVariants: true,
            },
        }),
    );
    if (!result.success) return translate(result);

    const data = result.data;
    return {
        ...result,
        data: {
            items: data.items.map((item) => toService(item, (item.variants ?? []).map(toType))),
            page: data.pageNumber,
            pageSize: data.pageSize,
            totalItems: data.totalCount,
            totalPages: Math.max(1, data.totalPages),
        },
    };
};

// Next free "DVnnn" code, to fill the code field of a new service (the manager can change it).
export const getNextServiceCode = async () => {
    const result = await call(() => api.get("/api/Services/next-code"));
    return result.success && result.data ? result.data : `${CODE_PREFIX}001`;
};

// request: { code, name, price, durationMinutes, roomType, description, recallIntervalMonths,
// imagingModality, imagingAreaMode, imagingDefaultArea, imagingAreaOptions }.
const toServiceBody = (request, isActive) => ({
    serviceCode: request.code.trim(),
    serviceName: request.name.trim(),
    description: request.description.trim() || null,
    referencePrice: request.price ?? 0,
    estimatedMinutes: request.durationMinutes ?? null,
    recallIntervalMonths: request.recallIntervalMonths ?? null,
    requiredRoomType: request.roomType || null,
    imagingModality: request.imagingModality || null,
    imagingAreaMode: request.imagingAreaMode || null,
    imagingDefaultArea: request.imagingDefaultArea || null,
    imagingAreaOptions: request.imagingAreaOptions || null,
    hasVariants: Boolean(request.hasVariants),
    website: request.website
        ? {
              show: request.website.show,
              slug: request.website.slug || null,
              order: request.website.order === "" ? null : Number(request.website.order),
              imageUrl: request.website.imageUrl || null,
              details: request.website.details || null,
              benefits: request.website.benefits,
              steps: request.website.steps,
          }
        : null,
    isActive,
});

// Variant codes follow the service code: DV009-01, DV009-02, ...
const nextTypeCode = (serviceCode, types) => {
    const last = Math.max(0, ...types.map((type) => Number(type.code.split("-").at(-1)) || 0));
    return `${serviceCode}-${String(last + 1).padStart(2, "0")}`;
};

// request: { name, price, durationMinutes, description }.
const toTypeBody = (request, code, displayOrder, isActive) => ({
    variantCode: code,
    variantName: request.name.trim(),
    description: request.description.trim() || null,
    referencePrice: request.price,
    estimatedMinutes: request.durationMinutes ?? null,
    displayOrder,
    isActive,
});

// A new service, then its types one by one. With types, the service's own price is the cheapest type.
export const createService = async ({ types = [], ...request }) => {
    const price = types.length ? Math.min(...types.map((type) => type.price)) : request.price;
    const created = translate(await call(() => api.post("/api/Services", toServiceBody({ ...request, price }, true))));
    if (!created.success) return created;

    const service = created.data;
    let failed = 0;
    for (const [index, type] of types.entries()) {
        const code = `${service.serviceCode}-${String(index + 1).padStart(2, "0")}`;
        const result = await call(() => api.post(`/api/Services/${service.id}/variants`, toTypeBody(type, code, index + 1, true)));
        if (!result.success) failed++;
    }
    const message = failed ? `Đã thêm dịch vụ ${service.serviceCode}, nhưng ${failed} loại chưa tạo được. Hãy thêm lại trong danh sách loại.` : `Đã thêm dịch vụ ${service.serviceCode}.`;
    return { ...created, message };
};

// service: the row being edited (its price is kept when it has types; its status is kept).
export const updateService = async (service, request) => {
    const price = service.typeCount > 0 ? service.basePrice : request.price;
    return translate(await call(() => api.put(`/api/Services/${service.id}`, toServiceBody({ ...request, price }, service.isActive))));
};

const setServiceStatus = async (id, isActive) => translate(await call(() => api.patch(`/api/Services/${id}/status`, { isActive })));

export const activateService = (id) => setServiceStatus(id, true);

const toTemplateBody = (sessions) => ({ sessions: sessions.map(({ content, amount }) => ({ content: content.trim(), amount })) });

// PUT api/Services/{id}/session-template: sessions [{ content, amount }] adding up to the price; [] removes the template
export const saveSessionTemplate = async (id, sessions) => translate(await call(() => api.put(`/api/Services/${id}/session-template`, toTemplateBody(sessions))));

// Same for one type: PUT api/Services/{serviceId}/variants/{id}/session-template
export const saveTypeSessionTemplate = async (type, sessions) =>
    translate(await call(() => api.put(`/api/Services/${type.serviceId}/variants/${type.id}/session-template`, toTemplateBody(sessions))));

// Immediate. Booked appointments that use the service stay as they are; the desk and those patients are notified.
export const deactivateService = (id) => setServiceStatus(id, false);

// How many booked appointments of today or later use the service: { upcomingAppointmentCount }, shown before turning it off.
export const getServiceDeactivationImpact = async (id, config = {}) =>
    translate(await call(() => api.get(`/api/Services/${id}/deactivation-impact`, { skipErrorPage: true, ...config })));

export const getServiceTypes = async (serviceId) => {
    const result = await loadTypes(serviceId);
    return result.success ? { ...result, data: [...result.data].sort((a, b) => a.sortOrder - b.sortOrder) } : result;
};

// service: { id, code }. The code and position of the new type are worked out from the existing types.
export const createServiceType = async (service, request) => {
    const existing = await loadTypes(service.id);
    if (!existing.success) return existing;
    const types = existing.data;
    const displayOrder = Math.max(0, ...types.map((type) => type.sortOrder)) + 1;
    const body = toTypeBody(request, nextTypeCode(service.code, types), displayOrder, true);
    return translate(await call(() => api.post(`/api/Services/${service.id}/variants`, body)));
};

// type: the type being edited (code, position and status are kept).
export const updateServiceType = async (type, request) =>
    translate(await call(() => api.put(`/api/Services/${type.serviceId}/variants/${type.id}`, toTypeBody(request, type.code, type.sortOrder, null))));

const setTypeStatus = async (type, isActive) =>
    translate(await call(() => api.patch(`/api/Services/${type.serviceId}/variants/${type.id}/status`, { isActive })));

export const activateServiceType = (type) => setTypeStatus(type, true);

export const deactivateServiceType = (type) => setTypeStatus(type, false);
