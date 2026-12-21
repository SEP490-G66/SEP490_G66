import axios from "axios";
import { toast } from "react-toastify";
import {
    BACKGROUND_API_PATHS,
    ERROR_PAGE_STATUSES,
    REQUEST_TIMEOUT_MS,
    RETRY_DELAYS_MS,
    SOFT_ERROR_REPEAT_MS,
    SOFT_ERROR_TEXT,
    getErrorStatus,
    showErrorPage,
    showSessionExpired,
} from "../utils/errorHandler";
import { localizeErrorBody } from "../utils/apiValidationMessages";
import { getSessionRefreshToken, getSessionToken, isSameSessionUser, saveSession, sessionFromAuthResult } from "./sessionStore";

const api = axios.create({
    baseURL: import.meta.env.VITE_API_URL,
    timeout: REQUEST_TIMEOUT_MS,
    headers: {
        "Content-Type": "application/json",
    },
});

api.interceptors.request.use((config) => {
    const token = getSessionToken();

    if (token && !config.headers.Authorization) {
        config.headers.Authorization = `Bearer ${token}`;
    }

    return config;
});

const isRead = (config) => !config?.method || config.method.toLowerCase() === "get";

const isBackground = (config) => {
    const url = String(config?.url ?? "");
    return BACKGROUND_API_PATHS.some((path) => url === path || url.startsWith(`${path}/`) || url.startsWith(`${path}?`));
};

// The page the user is on has shown data already when a read of its own (not a background call) succeeded there
let lastLoadedPath = null;
const pageHasLoaded = () => lastLoadedPath === window.location.pathname;

const lastSoftErrorAt = {};

const showSoftError = (status) => {
    const now = Date.now();
    if (now - (lastSoftErrorAt[status] ?? 0) < SOFT_ERROR_REPEAT_MS) return;
    lastSoftErrorAt[status] = now;
    toast.error(SOFT_ERROR_TEXT[status] ?? SOFT_ERROR_TEXT[500], { toastId: `api-error-${status}` });
};

// Where a failed call is shown. The error page only when the page itself could not load: a read failing before
// anything of the page has come back. A save or send stays on its screen, which shows its own message; a background
// call is silent; a read failing on a page already shown gets a short notice and the page stays
const reportFailure = (config, status) => {
    if (config?.skipErrorPage || !ERROR_PAGE_STATUSES.includes(status)) return false;
    if (!isRead(config)) return false;
    if (isBackground(config)) return false;
    if (pageHasLoaded()) {
        showSoftError(status);
        return false;
    }
    showErrorPage(status);
    return true;
};

const wait = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

// A read sent again after a pause when it failed for a passing reason (timeout, server down or restarting)
const retryRead = async (error, status) => {
    const config = error.config;
    const delays = RETRY_DELAYS_MS[status];
    if (!config || !isRead(config) || !delays || config.noRetry) return null;
    // The server itself answered with its reason (e.g. the X-ray device is offline): asking again changes nothing
    if (error.response?.data?.message) return null;
    const attempt = config.readRetries ?? 0;
    if (attempt >= delays.length) return null;
    config.readRetries = attempt + 1;
    await wait(delays[attempt]);
    return api.request(config);
};

const REFRESH_LOCK_NAME = "oze-auth-refresh";

const REFRESH_OUTCOME = { RETRY: "retry", EXPIRED: "expired", SIGNED_OUT: "signedOut", FAILED: "failed" };

let refreshPromise = null;

const outcomeAfterRefresh = (sentRefreshToken) => {
    const storedRefreshToken = getSessionRefreshToken();
    if (!storedRefreshToken) return { outcome: REFRESH_OUTCOME.SIGNED_OUT };
    if (storedRefreshToken !== sentRefreshToken) return { outcome: REFRESH_OUTCOME.RETRY };
    return null;
};

const withRefreshLock = (task) => (navigator.locks ? navigator.locks.request(REFRESH_LOCK_NAME, task) : task());

const runRefresh = (seenRefreshToken) => withRefreshLock(async () => {
    const sentRefreshToken = getSessionRefreshToken();
    if (!sentRefreshToken) return { outcome: REFRESH_OUTCOME.SIGNED_OUT };
    if (sentRefreshToken !== seenRefreshToken) return { outcome: REFRESH_OUTCOME.RETRY };
    try {
        const response = await api.post("/api/Auth/refresh-token", { refreshToken: sentRefreshToken }, { skipAuthRefresh: true });
        const changed = outcomeAfterRefresh(sentRefreshToken);
        if (changed) return changed;
        const session = response.data?.success === true ? sessionFromAuthResult(response.data.data) : null;
        if (!session) return { outcome: REFRESH_OUTCOME.EXPIRED };
        saveSession(session);
        return { outcome: REFRESH_OUTCOME.RETRY };
    } catch (error) {
        const changed = outcomeAfterRefresh(sentRefreshToken);
        if (changed) return changed;
        // The backend answers 401 for a refresh token that is expired, revoked or unknown (400 kept for older builds)
        if ([400, 401].includes(error.response?.status) && typeof error.response.data?.success === "boolean") {
            return { outcome: REFRESH_OUTCOME.EXPIRED, code: error.response.data.code };
        }
        return { outcome: REFRESH_OUTCOME.FAILED, error, errorPageShown: false };
    }
});

const bearerToken = (config) => config.headers?.Authorization?.replace(/^Bearer /, "");

const retryRequest = (config, error) => {
    const token = getSessionToken();
    if (!token || !isSameSessionUser(bearerToken(config), token)) return Promise.reject(error);
    config.authRetried = true;
    config.headers.Authorization = `Bearer ${token}`;
    return api.request(config);
};

const expireSession = (error, code) => {
    showSessionExpired(code);
    return Promise.reject(error);
};

const handleUnauthorized = async (error) => {
    const config = error.config;
    if (!config || config.authRetried) return expireSession(error);
    if (bearerToken(config) !== getSessionToken()) return retryRequest(config, error);
    const seenRefreshToken = getSessionRefreshToken();
    if (!seenRefreshToken) return expireSession(error);

    refreshPromise ??= runRefresh(seenRefreshToken).finally(() => {
        refreshPromise = null;
    });
    const result = await refreshPromise;

    if (result.outcome === REFRESH_OUTCOME.RETRY) return retryRequest(config, error);
    if (result.outcome === REFRESH_OUTCOME.EXPIRED) return expireSession(error, result.code);
    if (result.outcome === REFRESH_OUTCOME.FAILED) {
        const status = getErrorStatus(result.error);
        if (!result.errorPageShown && reportFailure(config, status)) {
            result.errorPageShown = true;
        }
        return Promise.reject(result.error);
    }
    return Promise.reject(error);
};

// A failed read is first sent again when the cause may pass; what is left is shown as reportFailure decides. The error
// is still rejected so the caller can stop loading. Pass { skipErrorPage: true } in the request config to handle every
// status in the screen instead, { noRetry: true } to send a read only once.
api.interceptors.response.use(
    (response) => {
        if (isRead(response.config) && !isBackground(response.config)) {
            lastLoadedPath = window.location.pathname;
        }
        return response;
    },
    async (error) => {
        if (axios.isCancel(error)) return Promise.reject(error);
        if (error.config?.skipAuthRefresh) return Promise.reject(error);

        const status = getErrorStatus(error);
        if (status === 400) localizeErrorBody(error.response?.data);

        if (status === 401 && getSessionToken()) return handleUnauthorized(error);
        if (status === 401 && error.config?.headers?.Authorization) return Promise.reject(error);

        const retried = await retryRead(error, status);
        if (retried) return retried;

        reportFailure(error.config, status);
        return Promise.reject(error);
    }
);

export default api;
