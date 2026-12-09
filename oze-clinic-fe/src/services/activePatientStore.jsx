// The profile a signed-in patient is acting for: null = themselves, a number = one of their dependents.
// Kept per tab in sessionStorage; storage may be unavailable, so every access is guarded.
const KEY = "activePatientId";

const listeners = new Set();

let memory = null;

const read = () => {
    try {
        const raw = sessionStorage.getItem(KEY);
        const id = raw ? Number(raw) : null;
        return Number.isInteger(id) ? id : null;
    } catch {
        return memory;
    }
};

export const getActivePatientId = () => read();

export const setActivePatientId = (id) => {
    memory = id ?? null;
    try {
        if (memory === null) sessionStorage.removeItem(KEY);
        else sessionStorage.setItem(KEY, String(memory));
    } catch {
        // storage blocked: the choice lives in memory for this page load
    }
    [...listeners].forEach((listener) => listener());
};

export const subscribeToActivePatient = (listener) => {
    listeners.add(listener);
    return () => listeners.delete(listener);
};
