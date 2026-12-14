import { useEffect, useRef, useState } from "react";
import { Copy } from "lucide-react";
import { toast } from "react-toastify";
import { money } from "@/components/reception/receptionUtils";
import { getReceiptStatus, getTransferAccount } from "@/services/cashierService";
import { RECEIPT_STATUS } from "@/utils/cashier";
import { cx } from "@/utils/cx";
import { CASHIER_TEXT as TEXT } from "@/utils/messages";

const POLL_MS = 4000;

// Copies one bank detail, for a patient typing the transfer by hand
const CopyButton = ({ text, label }) => {
    const copy = async () => {
        try {
            await navigator.clipboard.writeText(text);
            toast.success(TEXT.QR_COPIED);
        } catch {
            toast.error(TEXT.QR_COPY_FAILED);
        }
    };
    return (
        <button type="button" className="btn btn-icon btn-secondary size-8 shrink-0 max-md:size-11" aria-label={label} title={label} onClick={copy}>
            <Copy className="size-4" aria-hidden="true" />
        </button>
    );
};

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
    const details = [
        { key: "bank", label: TEXT.QR_BANK, value: account.bankCode },
        { key: "account", label: TEXT.QR_ACCOUNT, value: account.accountNumber, copy: true, num: true },
        account.accountName && { key: "name", label: TEXT.QR_ACCOUNT_NAME, value: account.accountName },
        { key: "amount", label: TEXT.QR_AMOUNT, value: money(amount), copy: String(amount), num: true, nowrap: true },
        { key: "content", label: TEXT.QR_CONTENT, value: content, copy: true, num: true },
    ].filter(Boolean);
    return (
        // Laid out by the width of the dialog, not of the screen: QR beside the details only when both fit
        <section aria-labelledby="transfer-qr-title" className="@container mt-4 min-w-0 rounded-lg border border-border p-4">
            <h3 id="transfer-qr-title" className="mb-3 font-semibold text-ink">
                {TEXT.QR_TITLE}
            </h3>
            <div className="grid gap-4 @lg:grid-cols-[12rem_minmax(0,1fr)] @lg:items-center">
                <img src={qrUrlOf(account, amount, content)} alt={TEXT.QR_ALT(money(amount))} width={192} height={192} className="mx-auto size-48 rounded-lg bg-white" />
                <dl className="m-0 min-w-0 divide-y divide-border text-body-sm">
                    {details.map((d) => (
                        <div key={d.key} className="flex items-center justify-between gap-3 py-1.5">
                            <dt className="shrink-0 text-muted">{d.label}</dt>
                            <dd className="m-0 flex min-w-0 items-center justify-end gap-1 text-right">
                                <span className={cx("min-w-0 font-semibold text-ink", d.num && "num", d.nowrap ? "whitespace-nowrap" : d.num ? "break-all" : "break-words")}>{d.value}</span>
                                {d.copy && <CopyButton text={d.copy === true ? d.value : d.copy} label={TEXT.QR_COPY(d.label)} />}
                            </dd>
                        </div>
                    ))}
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
