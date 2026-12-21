// One place that turns the backend's English validation answers into Vietnamese, so a message that no screen
// translates on its own is never shown in English. Screens that already map a message keep doing so.

// Messages added on the backend that no screen maps yet (exact text)
const EXACT = {
    "Text cannot exceed 2000 characters.": "Nội dung tối đa 2000 ký tự.",
    "Amount must be between 0 and 1,000,000,000.": "Số tiền phải từ 0 đến 1.000.000.000 ₫.",
    "Estimated minutes must be between 1 and 480.": "Thời gian dự kiến từ 1 đến 480 phút.",
    "A booking can have at most 10 services.": "Mỗi lịch hẹn tối đa 10 dịch vụ.",
    "The date range cannot be longer than 62 days.": "Khoảng ngày tối đa 62 ngày.",
    "The start date must not be after the end date": "Ngày bắt đầu không được sau ngày kết thúc.",
    "Exposure must be 60–90 kV, 4–15 mA and 0.05–20 seconds.": "Thông số chụp phải trong khoảng 60–90 kV, 4–15 mA và 0,05–20 giây.",
};

const GENERIC = "Dữ liệu nhập chưa hợp lệ. Vui lòng kiểm tra lại.";

// One English model-validation message as Vietnamese
const translateOne = (text) => {
    const message = String(text ?? "").trim();
    if (EXACT[message]) return EXACT[message];
    const tooLong = message.match(/cannot exceed (\d+) characters|maximum length of '?(\d+)'?/i);
    if (tooLong) return `Nội dung tối đa ${tooLong[1] ?? tooLong[2]} ký tự.`;
    if (/is required|field is required/i.test(message)) return "Vui lòng nhập đủ các thông tin bắt buộc.";
    if (/must be between|must be greater than|must be less than|out of range/i.test(message)) return "Giá trị nằm ngoài khoảng cho phép.";
    return GENERIC;
};

// The ASP.NET validation answer ({ title, errors: { Field: [messages] } }) carries no `message`: give it a Vietnamese one
// from its first error. An answer of our own ({ success, message }) only gets the exact messages above translated.
export const localizeErrorBody = (body) => {
    if (!body || typeof body !== "object") return;
    if (typeof body.message === "string") {
        const exact = EXACT[body.message.trim()];
        if (exact) body.message = exact;
        return;
    }
    if (body.errors && typeof body.errors === "object" && !Array.isArray(body.errors)) {
        const first = Object.values(body.errors).flat()[0];
        body.message = translateOne(first);
    }
};
