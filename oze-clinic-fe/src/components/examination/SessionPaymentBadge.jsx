// A session's payment, for the doctor to follow: paid or not paid yet
const SessionPaymentBadge = ({ session }) =>
    session.payment === "Paid" ? (
        <span className="badge badge-success">Đã thanh toán</span>
    ) : (
        <span className="badge badge-neutral">Chưa thanh toán</span>
    );

export default SessionPaymentBadge;
