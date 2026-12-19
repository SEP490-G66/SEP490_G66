import { useEffect, useMemo, useRef, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { ArrowLeft, CheckCircle2, ImageOff, TriangleAlert } from "lucide-react";
import ApproveResultDialog from "@/components/imagingReview/ApproveResultDialog";
import ImagingResultCard from "@/components/imagingReview/ImagingResultCard";
import RetakeRequestDialog from "@/components/imagingReview/RetakeRequestDialog";
import ReviewActionBar from "@/components/imagingReview/ReviewActionBar";
import ReviewPatientStrip from "@/components/imagingReview/ReviewPatientStrip";
import useAsync from "@/hooks/useAsync";
import { approveImagingReview, getImagingReviews, loadReviewPictures, requestImagingRetake } from "@/services/imagingReviewService";
import { releasePictures } from "@/services/imagingPictures";
import { IMAGING_REVIEW_STATUS } from "@/utils/messages";
import { getDoctorExamStepRoute } from "@/utils/routes";

// Step of the exam page the doctor goes back to (Khám & chẩn đoán)
const DIAGNOSIS_STEP = 1;

// Status order (Chờ duyệt first): without a film named in the link, the first result to review is shown.
const STATUS_ORDER = Object.keys(IMAGING_REVIEW_STATUS);
const statusRank = (status) => {
    const rank = STATUS_ORDER.indexOf(status);
    return rank === -1 ? STATUS_ORDER.length : rank;
};

const resultSubtitle = (review) =>
    [`Chỉ định ${review.orderedAt}`, review.capturedAt && `Chụp xong ${review.capturedAt}${review.technician ? ` bởi ${review.technician}` : ""}`]
        .filter(Boolean)
        .join(" · ");

// One film of the visit, opened from "Khám & chẩn đoán" (?request=<imaging request id>): approve it or ask for a retake,
// then go back to the exam. No list of results here.
const ImagingReviewPage = () => {
    const navigate = useNavigate();
    const [params] = useSearchParams();
    const requestId = Number(params.get("request")) || null;
    const [dialog, setDialog] = useState(null);
    const [busy, setBusy] = useState(false);
    const [notice, setNotice] = useState(null);
    // Results changed on this page (approve / retake), applied over the loaded list by id.
    const [updated, setUpdated] = useState({});

    const { loading, value: result } = useAsync(getImagingReviews, []);
    const reviews = useMemo(() => (result?.success ? result.data.map((review) => updated[review.id] ?? review) : []), [result, updated]);

    // The film named in the link, otherwise the first one waiting for review
    const selected = useMemo(
        () => (requestId ? reviews.find((review) => review.id === requestId) : [...reviews].sort((a, b) => statusRank(a.status) - statusRank(b.status))[0]) ?? null,
        [reviews, requestId],
    );
    const dialogSubtitle = selected ? `${selected.code} · ${selected.type} · ${selected.patient.name}` : "";

    // Pictures of the selected result, fetched once per result with the sign-in token and freed when the page closes.
    const [pictures, setPictures] = useState({});
    // Every image list fetched so far (also read on unmount to free the object URLs).
    const fetchedRef = useRef({});
    useEffect(() => {
        if (!selected || fetchedRef.current[selected.id]) return;
        const review = selected;
        fetchedRef.current[review.id] = [];
        loadReviewPictures(review).then((images) => {
            fetchedRef.current[review.id] = images;
            setPictures((current) => ({ ...current, [review.id]: images }));
        });
    }, [selected]);
    useEffect(() => {
        const fetched = fetchedRef.current;
        return () => Object.values(fetched).forEach(releasePictures);
    }, []);

    const runAction = async (action, message) => {
        setBusy(true);
        const response = await action();
        setBusy(false);
        setDialog(null);
        setNotice(response.success ? { tone: "success", text: message } : { tone: "danger", text: response.message });
        if (response.success) setUpdated((current) => ({ ...current, [response.data.id]: response.data }));
    };

    const NoticeIcon = notice?.tone === "danger" ? TriangleAlert : CheckCircle2;

    return (
        <div className="flex flex-col gap-5">
            <div className="flex flex-col gap-3">
                <button type="button" className="btn btn-secondary w-fit" onClick={() => navigate(getDoctorExamStepRoute(DIAGNOSIS_STEP))}>
                    <ArrowLeft className="size-4" aria-hidden="true" />
                    Quay lại Khám &amp; chẩn đoán
                </button>
                <h1 className="page-title">Duyệt kết quả chụp</h1>
            </div>

            <div role="status">
                {notice && (
                    <p className={`alert alert-${notice.tone}`}>
                        <NoticeIcon className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                        <span className="flex-1">{notice.text}</span>
                        <button type="button" className="btn btn-link h-auto text-caption" onClick={() => setNotice(null)}>
                            Đóng
                        </button>
                    </p>
                )}
            </div>

            <div className="flex flex-col gap-5">
                <div className="flex min-w-0 flex-1 flex-col gap-4" aria-busy={loading}>
                    {loading ? (
                        <>
                            <div className="skeleton h-18 w-full" />
                            <div className="skeleton h-110 w-full" />
                        </>
                    ) : selected ? (
                        <>
                            <ReviewPatientStrip patient={selected.patient} status={selected.status} />
                            <ImagingResultCard
                                key={selected.id}
                                title={`${selected.type} · ${selected.code}`}
                                subtitle={resultSubtitle(selected)}
                                typeLabel={selected.type}
                                images={pictures[selected.id] ?? selected.images}
                            />
                            {selected.doctorNote && (
                                <p className="alert alert-info">
                                    <span>
                                        <b className="font-semibold">Nhận xét của bác sĩ:</b> {selected.doctorNote}
                                    </span>
                                </p>
                            )}
                            {selected.retakeReason && (
                                <p className="alert alert-warning">
                                    <span>
                                        <b className="font-semibold">Lý do chụp lại:</b> {selected.retakeReason}
                                    </span>
                                </p>
                            )}
                            <ReviewActionBar
                                disabled={selected.status !== "pending"}
                                onRetake={() => setDialog("retake")}
                                onApprove={() => setDialog("approve")}
                            />
                        </>
                    ) : (
                        <div className="card-app empty-state">
                            <ImageOff className="empty-state-icon" aria-hidden="true" />
                            <p className="empty-state-title">Chưa có kết quả chụp</p>
                        </div>
                    )}
                </div>
            </div>

            {dialog === "approve" && selected && (
                <ApproveResultDialog
                    subtitle={dialogSubtitle}
                    busy={busy}
                    onClose={() => setDialog(null)}
                    onConfirm={(note) => runAction(() => approveImagingReview(selected.id, note), `Đã duyệt kết quả ${selected.code}.`)}
                />
            )}
            {dialog === "retake" && selected && (
                <RetakeRequestDialog
                    subtitle={dialogSubtitle}
                    busy={busy}
                    onClose={() => setDialog(null)}
                    onSubmit={(reason) => runAction(() => requestImagingRetake(selected.id, reason), `Đã gửi yêu cầu chụp lại ${selected.code} cho KTV.`)}
                />
            )}
        </div>
    );
};

export default ImagingReviewPage;
