import { useEffect, useRef, useState } from "react";
import { formatClockTime } from "@/utils/examination";

const AUTOSAVE_DELAY_MS = 800;

const statusTextOf = ({ saving, savedAt, failed }) => {
    if (saving) return "Đang lưu nháp…";
    if (failed) return "Chưa lưu được nháp, hệ thống sẽ thử lại khi bạn sửa tiếp.";
    return savedAt ? `Đã lưu nháp lúc ${formatClockTime(savedAt)} · tự động lưu` : "Tự động lưu nháp";
};

// A draft the doctor edits, saved shortly after each change with save(value) -> { success, data: { savedAt } }.
// onChange gets every new value so the page keeps its copy in sync. A change still waiting to be saved
// is saved right away when the component unmounts. saveNow() saves at once (before referring the patient, ending a step...).
// Saves run one at a time, in order: a save asked while another is on its way waits for it, and is skipped when that one
// already sent the same value, so the same items are never sent twice (two adds of one new finding).
export default function useAutosave(save, initialValue, onChange) {
    const [value, setValueState] = useState(initialValue);
    const [status, setStatus] = useState({ saving: false, savedAt: null, failed: false });
    const lastSavedRef = useRef(JSON.stringify(initialValue));
    const latestRef = useRef(initialValue);
    const saveRef = useRef(save);
    const queueRef = useRef(Promise.resolve());
    const savedAtRef = useRef(null);
    // The value this hook last saved (null until a save went through: the first value may not be on the server yet)
    const sentRef = useRef(null);
    const persistRef = useRef(null);

    // Runs work after the save on its way (a failed one does not stop the next)
    const enqueue = (work) => {
        const run = queueRef.current.then(work);
        queueRef.current = run.catch(() => null);
        return run;
    };

    const persist = (next) =>
        enqueue(async () => {
            const json = JSON.stringify(next);
            if (json === sentRef.current) return { success: true, data: { savedAt: savedAtRef.current } };
            setStatus((current) => ({ ...current, saving: true }));
            const response = await saveRef.current(next);
            if (response.success) {
                lastSavedRef.current = json;
                sentRef.current = json;
                savedAtRef.current = response.data?.savedAt ?? null;
                setStatus({ saving: false, savedAt: savedAtRef.current, failed: false });
            } else {
                setStatus((current) => ({ ...current, saving: false, failed: true }));
            }
            return response;
        });

    useEffect(() => {
        saveRef.current = save;
        persistRef.current = persist;
    });

    useEffect(() => {
        if (JSON.stringify(value) === lastSavedRef.current) return undefined;
        const timer = setTimeout(() => persistRef.current(value), AUTOSAVE_DELAY_MS);
        return () => clearTimeout(timer);
    }, [value]);

    useEffect(() => {
        const saved = lastSavedRef;
        const latest = latestRef;
        const saveFn = saveRef;
        const queue = queueRef;
        return () => {
            // After the save on its way, and only if that one did not already send this value
            queue.current = queue.current
                .then(() => (JSON.stringify(latest.current) !== saved.current ? saveFn.current(latest.current) : null))
                .catch(() => null);
        };
    }, []);

    const setValue = (next) => {
        latestRef.current = next;
        setValueState(next);
        onChange?.(next);
    };

    return { value, setValue, saving: status.saving, statusText: statusTextOf(status), saveNow: () => persist(latestRef.current) };
}
