import { useEffect, useRef, useState } from "react";
import { toast } from "react-toastify";
import { money } from "@/components/reception/receptionUtils";
import { getReceiptStatus, getTransferAccount } from "@/services/cashierService";
import { RECEIPT_STATUS } from "@/utils/cashier";
import { CASHIER_TEXT as TEXT } from "@/utils/messages";

const POLL_MS = 4000;

// Transfer content: the receipt code without dashes, which banks keep as typed (PT-261130-123456 -> PT261130123456)
const transferContentOf = (receiptId) => String(receiptId).replace(/[^A-Za-z0-9]/g, "");

const qrUrlOf = (account, amount, content) => {
    const params = new URLSearchParams({ acc: account.accountNumber, bank: account.bankCode, amount: String(amount), des: content, template: "compact" });
    return `${account.qrImageUrl}?${params}`;
};

// VietQR of a waiting transfer receipt (SePay). The page asks the backend every few seconds: SePay confirms the receipt
// when the money with this content arrives; onSettled(status) is called once it is confirmed or rejected.
const TransferQrPanel = ({ patientId, receipt, amount, onSettled }) => {
    const [account, setAccount] = useState(null);
    const [status, setStatus] = useState(receipt.status);
    // The page may pass a new callback on every render; the polling keeps running with the latest one
    const settledRef = useRef(onSettled);
    useEffect(() => {
        settledRef.current = onSettled;
    });

    useEffect(() => {
        let active = true;
        getTransferAccount().then((result) => active && setAccount(result.success ? result.data : { enabled: false }));
        return () => {
            active = false;
        };
    }, []);

    const waiting = status === RECEIPT_STATUS.PENDING;
    useEffect(() => {
        if (!waiting || !account?.enabled) return undefined;
        let active = true;
        const timer = setInterval(async () => {
            const result = await getReceiptStatus({ patientId, receiptId: receipt.id });
            if (!active || !result.success || !result.data || result.data === RECEIPT_STATUS.PENDING) return;
            setStatus(result.data);
            // The QR box closes when the receipt is confirmed: the receptionist is told the money came in
            if (result.data === RECEIPT_STATUS.CONFIRMED) toast.success(TEXT.QR_RECEIVED_TOAST);
            settledRef.current?.(result.data);
        }, POLL_MS);
        return () => {
            active = false;
            clearInterval(timer);
        };
    }, [waiting, account, patientId, receipt.id]);

    if (!account) return <div className="skeleton mt-4 h-40 rounded-lg" />;
    if (!account.enabled) return <p className="alert alert-warning mt-4">{TEXT.QR_NOT_SET}</p>;

    const content = transferContentOf(receipt.id);
    return (
        <section aria-labelledby="transfer-qr-title" className="mt-4 rounded-lg border border-border p-4">
            <h3 id="transfer-qr-title" className="mb-3 font-semibold text-ink">
                {TEXT.QR_TITLE}
            </h3>
            <div className="grid items-center gap-4 sm:grid-cols-[12rem_minmax(0,1fr)]">
                <img src={qrUrlOf(account, amount, content)} alt={TEXT.QR_ALT(money(amount))} width={192} height={192} className="mx-auto size-48 rounded-lg bg-white" />
                <dl className="grid grid-cols-[auto_minmax(0,1fr)] gap-x-4 gap-y-1.5 text-body-sm">
                    <dt className="text-muted">{TEXT.QR_BANK}</dt>
                    <dd className="m-0 text-ink">{account.bankCode}</dd>
                    <dt className="text-muted">{TEXT.QR_ACCOUNT}</dt>
                    <dd className="num m-0 font-semibold text-ink">{account.accountNumber}</dd>
                    {account.accountName && (
                        <>
                            <dt className="text-muted">{TEXT.QR_ACCOUNT_NAME}</dt>
                            <dd className="m-0 text-ink">{account.accountName}</dd>
                        </>
                    )}
                    <dt className="text-muted">{TEXT.QR_AMOUNT}</dt>
                    <dd className="num m-0 font-semibold text-ink">{money(amount)}</dd>
                    <dt className="text-muted">{TEXT.QR_CONTENT}</dt>
                    <dd className="num m-0 font-semibold text-ink">{content}</dd>
                </dl>
            </div>
            {/* While waiting nothing is said: the badge reads Chờ xác nhận; only the outcome is announced */}
            <p role="status" className={`text-body-sm font-semibold ${waiting ? "sr-only" : status === RECEIPT_STATUS.CONFIRMED ? "mt-3 text-success" : "mt-3 text-danger"}`}>
                {waiting ? "" : status === RECEIPT_STATUS.CONFIRMED ? TEXT.QR_PAID : TEXT.QR_FAILED}
            </p>
        </section>
    );
};

export default TransferQrPanel;
