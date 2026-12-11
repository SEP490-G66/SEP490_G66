import { Users } from "lucide-react";
import { Link } from "react-router-dom";
import DashboardSection from "@/components/dashboard/DashboardSection";
import { ROUTES } from "@/utils/routes";

const TITLE_ID = "doctor-dashboard-queue";
const SKELETON_ROWS = 4;

const STATUS = {
    IN_PROGRESS: ["Đang khám", "badge-info"],
    CALLED: ["Đã gọi", "badge-warning"],
    WAITING: ["Đang chờ", "badge-neutral"],
};

// queue: rows of getDoctorDashboard (being seen and called first, then waiting); nextId: the patient "Gọi" calls;
// onCall(): calls that patient
const DoctorQueueSection = ({ queue, roomName, loading, nextId, calling, onCall }) => {
    const action = (row) => {
        if (row.status === "IN_PROGRESS" || row.status === "CALLED")
            return (
                <Link to={ROUTES.DOCTOR_EXAMINATION} className="btn btn-secondary h-8 px-3">
                    Khám tiếp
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
                                const [label, badge] = STATUS[row.status] ?? STATUS.WAITING;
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
                                                {row.atImaging && <span className="badge badge-warning">{row.payingForImaging ? "Chờ thanh toán chụp" : row.imagingStage === "IN_PROGRESS" ? "Đang chụp" : "Chờ chụp"}</span>}
                                                {row.imagingStage === "DONE" && <span className="badge badge-info">Đã có kết quả chụp</span>}
                                                {row.imagingRetake && <span className="badge badge-warning">Chụp lại</span>}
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
