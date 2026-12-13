import { useState } from "react";
import { CalendarClock, CheckCircle2, Clock, Stethoscope, Users } from "lucide-react";
import { toast } from "react-toastify";
import DoctorQueueSection from "@/components/doctor-dashboard/DoctorQueueSection";
import DoctorWeekSection from "@/components/doctor-dashboard/DoctorWeekSection";
import DashboardHeader from "@/components/dashboard/DashboardHeader";
import NextPatientCard from "@/components/dashboard/NextPatientCard";
import StatCard from "@/components/dashboard/StatCard";
import useAsync from "@/hooks/useAsync";
import useSession from "@/hooks/useSession";
import { callNextPatient, getDoctorDashboard } from "@/services/doctorWorkService";
import { shiftLabel } from "@/services/myScheduleService";
import { formatDate, formatWeekday, toDateOnly } from "@/utils/format";
import { GENERIC_ERROR_MESSAGE } from "@/utils/messages";
import { ROUTES } from "@/utils/routes";
import { serverNow } from "@/services/clinicTimeService";

const joinParts = (parts) => parts.filter(Boolean).join(" · ");

const DoctorDashboard = () => {
    const { userName } = useSession();
    const [reloadKey, setReloadKey] = useState(0);
    const [calling, setCalling] = useState(false);
    const { loading, value: result } = useAsync(() => getDoctorDashboard(), [reloadKey]);

    const failed = !loading && result?.success === false;
    const data = result?.success ? result.data : null;
    const stats = data?.stats;
    const queue = data?.queue ?? [];
    // The one "Gọi" calls: first in line still waiting or skipped (a patient at imaging is not in the queue), and only while
    // nobody is called, present or being seen
    const inRoom = queue.some((patient) => ["CALLED", "ATTENDED", "IN_PROGRESS"].includes(patient.status));
    const next = inRoom ? null : queue.find((patient) => patient.status === "WAITING" || patient.status === "SKIPPED");
    const shift = data?.shift;

    const todayDate = data?.today ?? toDateOnly(serverNow());
    const dayText = `${formatWeekday(todayDate)}, ${formatDate(todayDate)}`;

    const handleCallNext = async () => {
        setCalling(true);
        const response = await callNextPatient();
        setCalling(false);
        if (!response.success) {
            toast.error(response.message);
            return;
        }
        toast.success(response.message);
        setReloadKey((current) => current + 1);
    };

    return (
        <div className="flex flex-col gap-6">
            <DashboardHeader title={`Chào mừng${userName ? `, ${userName}` : ""}`} subtitle={dayText} />

            {failed && (
                <p role="alert" className="alert alert-danger">
                    {GENERIC_ERROR_MESSAGE}
                </p>
            )}

            {/* Today's shift: which shift, which day, which room */}
            <div className="card-app flex flex-wrap items-center gap-3 px-5 py-4">
                <span aria-hidden="true" className="grid size-10 shrink-0 place-items-center rounded-md bg-primary-soft text-primary">
                    <CalendarClock className="size-5" />
                </span>
                {loading ? (
                    <div className="skeleton h-10 flex-1" aria-hidden="true" />
                ) : shift ? (
                    <p className="min-w-0 flex-1 text-body text-ink">
                        <span className="block text-caption text-muted">Ca làm việc hôm nay</span>
                        <b className="font-semibold">{shiftLabel(shift)}</b>
                        <span className="num"> · {shift.start} – {shift.end}</span> · {dayText} · <b className="font-semibold">{shift.roomName ?? "Chưa xếp phòng"}</b>
                        {shift.absent && <span className="badge badge-neutral ml-2">Nghỉ phép</span>}
                    </p>
                ) : (
                    <p className="min-w-0 flex-1 text-body text-muted">Hôm nay ({dayText}) bạn không có ca làm việc.</p>
                )}
            </div>

            <div className="grid grid-cols-2 gap-3 sm:gap-4 xl:grid-cols-4">
                <StatCard icon={Users} label="Tổng bệnh nhân" value={stats?.total} caption="Trong hàng chờ hôm nay" to={ROUTES.DOCTOR_QUEUE} loading={loading} />
                <StatCard icon={Clock} label="Đang chờ" value={stats?.waiting} caption="Chưa được gọi" to={ROUTES.DOCTOR_QUEUE} loading={loading} />
                <StatCard icon={Stethoscope} label="Đang khám" value={stats?.inExamination} caption="Đã gọi vào phòng" to={ROUTES.DOCTOR_QUEUE} loading={loading} />
                <StatCard icon={CheckCircle2} label="Đã xong" value={stats?.completed} caption="Đã khám xong hôm nay" to={ROUTES.DOCTOR_QUEUE} loading={loading} />
            </div>

            {loading ? (
                <div className="skeleton h-24 rounded-lg" aria-hidden="true" />
            ) : (
                <NextPatientCard
                    eyebrow="Bệnh nhân tiếp theo · Hàng chờ khám"
                    queueNumber={next?.queueNumber}
                    name={next?.patientName}
                    tags={next && joinParts([next.appointmentTime && `Có hẹn ${next.appointmentTime}`, next.gender, next.age != null && `${next.age} tuổi`])}
                    detail={next && joinParts([next.reason, next.checkInAt && `Check-in ${next.checkInAt}`])}
                    action={
                        <button type="button" className="btn btn-primary" disabled={calling || !next} onClick={handleCallNext}>
                            {calling && <span className="btn-spinner" aria-hidden="true" />}
                            Gọi bệnh nhân tiếp
                        </button>
                    }
                />
            )}

            <DoctorQueueSection queue={queue} roomName={shift?.roomName} loading={loading} nextId={next?.id} calling={calling} onCall={handleCallNext} />

            {(loading || data) && <DoctorWeekSection weekStart={data?.weekStart} today={todayDate} week={data?.week ?? []} loading={loading} failed={Boolean(data?.weekFailed)} />}
        </div>
    );
};

export default DoctorDashboard;
