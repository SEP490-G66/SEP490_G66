import { useEffect, useRef, useState } from "react";
import { Clock } from "lucide-react";
import { toast } from "react-toastify";
import Toggle from "@/components/ui/Toggle";
import { syncServerClock } from "@/services/clinicTimeService";
import { clearClinicClock, getClinicClock, setClinicClock } from "@/services/systemConfigService";

// The clock ticks on from the chosen moment, so a demo moves forward like a real day
const MODE = "Running";
const APPLY_DELAY_MS = 600;

// "2026-12-01T08:30:00" -> "01/12/2026 08:30"
const showTime = (value) => {
    const [date = "", time = ""] = String(value ?? "").split("T");
    const [year, month, day] = date.split("-");
    return day ? `${day}/${month}/${year} ${time.slice(0, 5)}` : "";
};

// The clinic's time on a test server: pick a date and a time, then the switch turns that time on; off is the real clock.
// While on, a new date or time is applied at once. Hidden on a real server.
const ClinicClockPanel = () => {
    const [clock, setClock] = useState(null);
    const [date, setDate] = useState("");
    const [time, setTime] = useState("");
    const [error, setError] = useState(null);
    const timer = useRef(null);

    const show = (data, fillInputs = true) => {
        setClock(data);
        if (!fillInputs) return;
        const [day = "", hour = ""] = String(data.fakeFrom ?? data.clinicTime ?? "").split("T");
        setDate(day);
        setTime(hour.slice(0, 5));
    };

    useEffect(() => {
        getClinicClock().then((result) => result.success && show(result.data));
        return () => clearTimeout(timer.current);
    }, []);

    if (!clock?.allowed) return null;

    // Returns false when it failed, so the switch flips back
    const turnOn = async (nextDate, nextTime) => {
        if (!nextDate || !nextTime) {
            setError("Vui lòng chọn ngày và giờ.");
            return false;
        }
        setError(null);
        const result = await setClinicClock({ date: nextDate, time: nextTime, mode: MODE });
        if (!result.success) {
            setError(result.message);
            return false;
        }
        await syncServerClock();
        show(result.data, false);
        toast.success(`Hệ thống đang chạy theo giờ ${showTime(result.data.clinicTime)}.`);
        return true;
    };

    const turnOff = async () => {
        setError(null);
        const result = await clearClinicClock();
        if (!result.success) {
            setError(result.message);
            return false;
        }
        await syncServerClock();
        show(result.data, false);
        toast.success("Đã dùng lại giờ thật.");
        return true;
    };

    // While the switch is on, a changed date or time is applied once the typing stops
    const change = (nextDate, nextTime) => {
        setDate(nextDate);
        setTime(nextTime);
        if (!clock.isFake) return;
        clearTimeout(timer.current);
        timer.current = setTimeout(() => turnOn(nextDate, nextTime), APPLY_DELAY_MS);
    };

    return (
        <section className="card-app flex flex-col gap-4" aria-labelledby="clinic-clock-title">
            <div className="flex flex-wrap items-center justify-between gap-3">
                <h2 id="clinic-clock-title" className="flex items-center gap-2 text-base font-semibold text-ink">
                    <Clock className="size-5 text-primary" aria-hidden="true" />
                    Giờ hệ thống
                </h2>
                <span className={`badge ${clock.isFake ? "badge-warning" : "badge-success"}`}>{clock.isFake ? "Giờ giả" : "Giờ thật"}</span>
            </div>
            <p className="text-sm text-muted">
                Giờ hiện tại: <span className="num font-semibold text-ink">{showTime(clock.clinicTime)}</span>
            </p>
            <div className="flex flex-wrap items-end gap-4">
                <div className="flex flex-col gap-1">
                    <label htmlFor="clinic-clock-date" className="text-sm text-muted">
                        Ngày
                    </label>
                    <input id="clinic-clock-date" type="date" className="input" value={date} onChange={(event) => change(event.target.value, time)} />
                </div>
                <div className="flex flex-col gap-1">
                    <label htmlFor="clinic-clock-time" className="text-sm text-muted">
                        Giờ
                    </label>
                    <input id="clinic-clock-time" type="time" className="input" value={time} onChange={(event) => change(date, event.target.value)} />
                </div>
                <div className="flex h-11 items-center gap-3">
                    <Toggle
                        key={`clinic-clock-${clock.isFake}`}
                        checked={clock.isFake}
                        label={clock.isFake ? "Tắt giờ giả, dùng giờ thật" : "Bật giờ giả theo ngày giờ đã chọn"}
                        onChange={(next) => (next ? turnOn(date, time) : turnOff())}
                    />
                    <span className="text-sm text-ink">Dùng giờ này</span>
                </div>
            </div>
            {error && (
                <p role="alert" className="text-sm text-danger">
                    {error}
                </p>
            )}
        </section>
    );
};

export default ClinicClockPanel;
