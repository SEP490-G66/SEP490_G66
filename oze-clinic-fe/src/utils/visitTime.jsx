import { useEffect, useState } from "react";
import { clinicClock } from "@/components/reception/receptionUtils";
import { serverNowMs } from "@/services/clinicTimeService";

// "Còn 4 phút" is shown from this many minutes before the end of the time held
export const SOON_MINUTES = 5;

// Minutes from clinic time now to "HH:mm" (negative once it has passed)
const toMinutes = (hhmm) => {
    const [h, m] = String(hhmm).slice(0, 5).split(":").map(Number);
    return h * 60 + m;
};
export const minutesLeft = (slotEnd, now = clinicClock()) => (slotEnd ? toMinutes(slotEnd) - toMinutes(now) : null);

// Whole minutes of examination: the time counted plus the running stretch (imaging left out)
export const examMinutes = (elapsedSeconds = 0, runningSince, nowMs = serverNowMs()) =>
    Math.floor((elapsedSeconds + (runningSince ? Math.max(0, (nowMs - runningSince) / 1000) : 0)) / 60);

// Minutes left of the time held for a visit (negative once over). A patient taken in late still has the whole length of
// the slot: the visit is over only when both the booked end has passed and the examination itself took longer than the slot.
export const visitMinutesLeft = ({ slotStart, slotEnd, started, elapsedSeconds, runningSince }, now) => {
    const left = minutesLeft(slotEnd, now);
    if (left === null || !started || !slotStart) return left;
    return Math.max(left, toMinutes(slotEnd) - toMinutes(slotStart) - examMinutes(elapsedSeconds, runningSince));
};

// Clinic time "HH:mm", refreshed every 30 seconds so the time left keeps moving while the page is open
export const useClinicMinute = () => {
    const [now, setNow] = useState(clinicClock);
    useEffect(() => {
        const timer = setInterval(() => setNow(clinicClock()), 30_000);
        return () => clearInterval(timer);
    }, []);
    return now;
};
