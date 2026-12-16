import api from "./api";

// Contact details of the clinic (GET /api/clinic/contact): the hotline the clinic manager sets on the System Settings page.
// Loaded once per page load and shared by every screen; cleared after the manager changes it.

let cached = null;
let pending = null;

// "0866 866 010" -> { display: "0866 866 010", tel: "0866866010" }; null when no hotline is set
const toHotline = (value) => {
    const display = (value ?? "").trim();
    if (!display) return null;
    return { display, tel: display.replace(/[^\d+]/g, "").replace(/(?!^)\+/g, "") };
};

export const getCachedHotline = () => cached?.hotline ?? null;

export const loadClinicContact = () => {
    if (cached) return Promise.resolve(cached);
    pending ??= api
        .get("/api/clinic/contact")
        .then((response) => {
            cached = { hotline: toHotline(response?.data?.data?.hotline) };
            return cached;
        })
        .catch(() => {
            pending = null;
            return { hotline: null };
        });
    return pending;
};

// After the manager saves a new hotline, the next screen reads it again
export const clearClinicContact = () => {
    cached = null;
    pending = null;
};

// Puts the hotline in a message written with "[số điện thoại]"; without a hotline, " qua số [số điện thoại]" is left out
export const withHotline = (message, hotline) =>
    hotline ? message.replace("[số điện thoại]", hotline.display) : message.replace(/ qua số \[số điện thoại\]/, "").replace("[số điện thoại]", "phòng khám");
