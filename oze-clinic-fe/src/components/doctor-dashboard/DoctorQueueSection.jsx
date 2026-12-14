import { Users } from "lucide-react";
import { Link } from "react-router-dom";
import DashboardSection from "@/components/dashboard/DashboardSection";
import { QUEUE_ENTRY_STATUS_LABELS } from "@/utils/messages";
import { ROUTES } from "@/utils/routes";

const TITLE_ID = "doctor-dashboard-queue";
const SKELETON_ROWS = 4;


// queue: rows of getDoctorDashboard (being seen and called first, then waiting); nextId: the patient "Gọi" calls;
// onCall(): calls that patient
const DoctorQueueSection = ({ queue, roomName, loading, nextId, calling, onCall }) => {
    const action = (row) => {
        // Called, present or being seen: go on from the examination page (minor surgery from "Hàng chờ")
        if (["IN_PROGRESS", "ATTENDED", "CALLED"].includes(row.status))
            return (
                <Link to={row.surgery ? ROUTES.DOCTOR_QUEUE : ROUTES.DOCTOR_EXAMINATION} className="btn btn-secondary h-8 px-3">
                    {row.surgery ? "Mở hàng chờ" : "Khám tiếp"}
                </Link>
            );
        if (row.id === nextId)
            return (
                <button type="button" className="btn btn-primary h-8 px-3" disabled={calling} onClick={onCall}>
                    {calling && <span className="btn-spinner" aria-hidden="true" />}
                    Gọi
                </button>
            );
        return null;
    };

    return (
        <DashboardSection
            id={TITLE_ID}
            title={`Hàng chờ · ${roomName ?? "Phòng khám"}`}
            busy={loading}
            link={!loading && { to: ROUTES.DOCTOR_QUEUE, label: "Xem chi tiết hàng chờ" }}
            empty={!loading && queue.length === 0 && { icon: Users, text: "Hàng chờ đang trống." }}
        >
            {loading && (
                <div aria-hidden="true" className="flex flex-col gap-3">
                    {Array.from({ length: SKELETON_ROWS }, (_, index) => (
                        <div key={index} className="skeleton h-10" />
                    ))}
                </div>
            )}
            {!loading && queue.length > 0 && (
                <div className="table-wrap -m-6 rounded-t-none rounded-b-lg border-0">
                    <table className="table table-stack" aria-labelledby={TITLE_ID}>
                        <thead>
                            <tr>
                                <th scope="col">STT</th>
                                <th scope="col">Tên bệnh nhân</th>
                                <th scope="col">Dịch vụ đăng ký</th>
                                <th scope="col">Trạng thái</th>
                                <th scope="col">
                                    <span className="sr-only">Thao tác</span>
                                </th>
                            </tr>
                        </thead>
                        <tbody>
                            {queue.map((row) => {
                                const { label, badge } = QUEUE_ENTRY_STATUS_LABELS[row.status] ?? QUEUE_ENTRY_STATUS_LABELS.WAITING;
                                return (
                                    <tr key={row.id}>
                                        <td data-label="STT" className="num font-semibold text-ink">
                                            {String(row.queueNumber).padStart(2, "0")}
                                        </td>
                                        <td data-primary className="cell-primary">
                                            {row.patientName}
                                        </td>
                                        <td data-label="Dịch vụ đăng ký" className="min-w-48">
                                            {row.services || "—"}
                                        </td>
                                        <td data-label="Trạng thái">
                                            <span className="flex flex-wrap gap-1">
                                                <span className={`badge ${badge}`}>{label}</span>
                                                {row.surgery && <span className="badge badge-neutral">Tiểu phẫu</span>}
                                                {row.imagingStage === "DONE" && <span className="badge badge-info">Đã có kết quả chụp</span>}
                                            </span>
                                        </td>
                                        <td data-actions className="text-right">
                                            {action(row)}
                                        </td>
                                    </tr>
                                );
                            })}
                        </tbody>
                    </table>
                </div>
            )}
        </DashboardSection>
    );
};

export default DoctorQueueSection;
