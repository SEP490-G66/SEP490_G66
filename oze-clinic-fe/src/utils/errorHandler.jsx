// Bridge between non-React code (axios interceptor, services) and the router:
// showErrorPage() fires an event, GlobalErrorListener (inside BrowserRouter) navigates to /error/:code.
export const ERROR_PAGE_EVENT = "app:show-error-page";

// API statuses that leave the current screen for the error page.
// 400/404/409/422 stay with the screen so forms can show the message next to the fields.
export const ERROR_PAGE_STATUSES = [401, 403, 408, 429, 500, 502, 503, 504];

export const REQUEST_TIMEOUT_MS = 15000;

// A read (GET) that fails for a passing reason is sent again before anything is shown: times out (once), the server
// is down or restarting (twice)
export const RETRY_DELAYS_MS = { 408: [800], 502: [800, 2000], 503: [800, 2000], 504: [800, 2000] };

// Calls every screen makes in the background (header, bell, clock): a failure there says nothing about the page
export const BACKGROUND_API_PATHS = [
    "/api/notifications",
    "/api/clinic/now",
    "/api/clinic/contact",
    "/api/services/website",
];

// Shown, once a minute at most, when a read fails on a page that has already loaded: the page stays as it is
export const SOFT_ERROR_TEXT = {
    403: "Bạn không có quyền xem một phần nội dung trên trang này.",
    408: "Máy chủ phản hồi chậm, một phần dữ liệu chưa tải được. Vui lòng thử lại.",
    429: "Bạn thao tác quá nhanh, vui lòng thử lại sau ít phút.",
    500: "Có lỗi khi tải một phần dữ liệu, vui lòng thử lại sau.",
    502: "Mất kết nối tới máy chủ, dữ liệu có thể chưa được cập nhật.",
    503: "Mất kết nối tới máy chủ, dữ liệu có thể chưa được cập nhật.",
    504: "Máy chủ phản hồi chậm, một phần dữ liệu chưa tải được. Vui lòng thử lại.",
};
export const SOFT_ERROR_REPEAT_MS = 60000;

export const showErrorPage = (code) => {
    window.dispatchEvent(new CustomEvent(ERROR_PAGE_EVENT, { detail: { code } }));
};

export const SESSION_EXPIRED_EVENT = "app:session-expired";

export const showSessionExpired = (code) => {
    window.dispatchEvent(new CustomEvent(SESSION_EXPIRED_EVENT, { detail: { code } }));
};

// Maps an axios error to an HTTP code: timeout -> 408, no response (server down/offline) -> 503.
export const getErrorStatus = (error) => {
    if (error.response) return error.response.status;
    if (error.code === "ECONNABORTED" || error.code === "ETIMEDOUT") return 408;
    return 503;
};

export const NAVIGATE_EVENT = "app:navigate";

export const requestNavigate = (url, state) => {
    window.dispatchEvent(new CustomEvent(NAVIGATE_EVENT, { detail: { url, state } }));
};
