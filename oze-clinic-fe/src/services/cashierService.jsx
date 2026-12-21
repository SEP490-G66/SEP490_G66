import api from "./api";
import { getCurrentCashSession } from "./cashSessionService";
import { call, clinicToday } from "./receptionService";
import { LINE, RECEIPT_STATUS, collectablesOf, computePatient } from "../utils/cashier";
import { CASHIER_TEXT } from "../utils/messages";

// Cashier pages (Thanh toán, Thanh toán theo đợt, Ghi nhận thu tiền): the one door the pages use (api/cashier).
// Every function returns { success, message, data, errors } like the other API calls.
// The backend sends the raw plans, visits and receipts of a patient; utils/cashier.js works the numbers out, and the
// backend checks every write again with the same rules (CashierCalculator).

const errors = CASHIER_TEXT.ERRORS;

const ok = (data, message = null) => ({ success: true, message, data, errors: null });
const fail = (message, extra = {}) => ({ success: false, message, data: null, errors: null, ...extra });

// Backend messages of the cashier endpoints, in Vietnamese; anything else keeps the generic text
const backendErrors = {
    "Patient not found.": errors.NO_PATIENT,
    "This patient owes nothing now.": "Bệnh nhân không còn nợ.",
    "Treatment plan not found.": errors.NO_PLAN,
    "This treatment plan is not agreed yet or is closed.": errors.PLAN_NOT_OPEN,
    "Add at least one item to the receipt.": errors.NO_LINES,
    "Amount must be a whole number greater than 0.": errors.BAD_AMOUNT,
    "Unknown receipt line.": errors.BAD_KIND,
    "An item of the receipt does not belong to this patient.": errors.WRONG_PATIENT,
    "The treatment session does not belong to this plan.": errors.WRONG_PLAN,
    "This treatment session cannot take money now.": errors.NOT_COLLECTABLE,
    "The amount is more than what is still owed.": errors.OVER_CEILING,
    "Receipt not found.": errors.NO_RECEIPT,
    "Only a receipt waiting for confirmation can be confirmed or rejected.": errors.NOT_PENDING,
    "Only a transfer receipt still waiting for the money can be changed. The money may have arrived already: reload the receipt.": errors.NOT_EDITABLE,
    "This visit has no service to collect.": errors.NO_LINES,
    "You have no open cash session. Open one first.": errors.SHIFT_CLOSED,
    "Payment method must be one of: CASH, BANK_TRANSFER, QR_TRANSFER.": errors.BAD_METHOD,
    "From date must be on or before to date.": errors.DATE_RANGE,
    "Please enter a reason.": errors.REASON_REQUIRED,
    "Enter the bank transaction code after checking the bank statement.": errors.REFERENCE_REQUIRED,
    "This bank transaction code has already been recorded on another receipt.": errors.REFERENCE_USED,
    "Only a receipt already taken can be undone.": errors.NOT_VOIDABLE,
    "Only the receptionist who took this receipt can undo it.": errors.NOT_YOUR_RECEIPT,
    "The shift that took this receipt is closed. Report it to the manager.": errors.SHIFT_OF_RECEIPT_CLOSED,
    "The shift that took this receipt is still open. Undo it instead.": errors.SHIFT_OF_RECEIPT_OPEN,
    "This receipt has already been reported to the manager.": errors.ALREADY_REPORTED,
};

const translate = (result) => {
    if (result.success) return result;
    if (result.noResponse) return { ...result, message: errors.NO_RESPONSE };
    if (result.status === 409) return { ...result, message: errors.CONFLICT };
    return { ...result, message: backendErrors[result.message] ?? result.message ?? errors.OTHER };
};

const request = async (send) => translate(await call(send));

// "2026-11-22T02:30:00+00:00" -> "2026-11-22T09:30" (clinic time), the form the pages show and sort by
const clinicText = (value) => {
    if (!value) return value;
    const parts = new Intl.DateTimeFormat("en-CA", {
        timeZone: "Asia/Ho_Chi_Minh",
        year: "numeric",
        month: "2-digit",
        day: "2-digit",
        hour: "2-digit",
        minute: "2-digit",
        hour12: false,
    }).formatToParts(new Date(value));
    const get = (type) => parts.find((p) => p.type === type)?.value;
    return `${get("year")}-${get("month")}-${get("day")}T${get("hour") === "24" ? "00" : get("hour")}:${get("minute")}`;
};

// Backend account -> the data shape utils/cashier.js works on
const toData = (account) => ({
    patients: [account.patient],
    plans: account.plans,
    visits: account.visits,
    receipts: account.receipts.map((r) => ({
        ...r,
        createdAt: clinicText(r.createdAt),
        confirmedAt: clinicText(r.confirmedAt),
        receivedBy: r.receivedBy || CASHIER_TEXT.CASHIER_FALLBACK,
    })),
});

const loadAccount = async (patientId) => {
    if (!patientId) return fail(errors.NO_PATIENT);
    const result = await request(() => api.get(`/api/cashier/patients/${patientId}/account`));
    return result.success ? ok(toData(result.data)) : result;
};

const viewOf = (data) => computePatient(data.patients[0], data, clinicToday());

// Checks the cash shift right before a write (the backend checks it again)
export const checkShift = async () => {
    const result = await getCurrentCashSession({ skipErrorPage: true });
    if (!result.success) return { ...fail(errors.SHIFT_UNKNOWN), reason: "error" };
    if (!result.data) return { ...fail(errors.SHIFT_CLOSED), reason: "closed" };
    return ok({ open: true, session: result.data });
};

// Thanh toán: one row per patient, one page at a time. A typed search looks at every day; otherwise day = "today" | "all" | "custom".
// data = { items, totalCount, totalPages }
// One day of the Thanh toán list (today when no date), a typed search within that day
export const getPaymentPatients = async ({ q = "", date = "", status = "", page = 1, pageSize = 20 } = {}) => {
    const result = await request(() =>
        api.get("/api/cashier/patients", {
            params: {
                searchKeyword: q.trim() || undefined,
                date: date || clinicToday(),
                status: status || undefined,
                pageNumber: page,
                pageSize,
            },
        }),
    );
    if (!result.success) return result;
    const { items, totalCount, totalPages } = result.data;
    return ok({ items, totalCount, totalPages: Math.max(1, totalPages) });
};

// "Nhắc thanh toán": the patient gets an in-app notice of what they owe; data.sent is false when they have no account
export const remindDebt = (patientId) => request(() => api.post(`/api/cashier/debts/${patientId}/remind`, null, { skipErrorPage: true }));

export const getDebtPatients = async ({ q = "", age = "", fromDate = "", toDate = "", page = 1, pageSize = 10 } = {}) => {
    const result = await request(() =>
        api.get("/api/cashier/debts", {
            params: { searchKeyword: q.trim() || undefined, age: age || undefined, fromDate: fromDate || undefined, toDate: toDate || undefined, pageNumber: page, pageSize },
            skipErrorPage: true,
        }),
    );
    if (!result.success) return result;
    const { items, totalCount, totalPages, totalOwed } = result.data;
    return ok({ items, totalCount, totalPages: Math.max(1, totalPages), totalOwed });
};

export const getPaymentAccount = async (patientId) => {
    const loaded = await loadAccount(patientId);
    return loaded.success ? ok(viewOf(loaded.data)) : loaded;
};

// Patients for the pickers of Theo đợt / Ghi nhận
export const getPatientOptions = async (search, config = {}) => {
    const result = await request(() => api.get("/api/cashier/patients/options", { params: { search }, skipErrorPage: true, ...config }));
    return result.success ? ok({ items: result.data.map(({ id, code, name, phone }) => ({ id, patientCode: code, fullName: name, phoneNumber: phone })) }) : result;
};

// Plans of one patient that the page may work on
export const getPlanOptions = async ({ patientId }) => {
    const loaded = await loadAccount(patientId);
    if (!loaded.success) return loaded;
    const view = viewOf(loaded.data);
    return ok({
        patient: { id: view.id, patientCode: view.code, fullName: view.name, phoneNumber: view.phone },
        plans: view.plans,
    });
};

// One plan worked out
export const getPlan = async ({ patientId, planId }) => {
    const loaded = await loadAccount(patientId);
    if (!loaded.success) return loaded;
    const plan = viewOf(loaded.data).plans.find((p) => p.id === Number(planId));
    if (!plan) return fail(errors.NO_PLAN);
    return ok({ ...plan, patient: loaded.data.patients[0] });
};

// Ghi nhận thu tiền: what may be added to the receipt now, and the patient worked out
export const getCollectables = async (patientId) => {
    const loaded = await loadAccount(patientId);
    if (!loaded.success) return loaded;
    const patientView = viewOf(loaded.data);
    return ok({ patient: patientView, ...collectablesOf(patientView) });
};

// Receipts of a patient, newest first; planId keeps those with a line of that plan
export const getReceipts = async ({ patientId, planId }) => {
    const loaded = await loadAccount(patientId);
    if (!loaded.success) return loaded;
    return ok(
        loaded.data.receipts
            .filter((r) => !planId || r.lines.some((l) => l.planId === Number(planId)))
            .sort((a, b) => b.createdAt.localeCompare(a.createdAt) || String(b.id).localeCompare(String(a.id))),
    );
};

// Clinic account for bank transfers (SePay), read once: { enabled, bankCode, accountNumber, accountName, qrImageUrl }
let transferAccount = null;
export const getTransferAccount = async () => {
    if (transferAccount) return ok(transferAccount);
    const result = await request(() => api.get("/api/cashier/transfer-account", { skipErrorPage: true }));
    if (result.success) transferAccount = result.data;
    return result;
};

// The receipt as it is now (polled while a transfer QR is shown); null when it is no longer listed
export const getReceiptStatus = async ({ patientId, receiptId }) => {
    const result = await request(() => api.get(`/api/cashier/patients/${patientId}/account`, { skipErrorPage: true }));
    return result.success ? ok(result.data.receipts.find((r) => r.id === receiptId)?.status ?? null) : result;
};

const saveReceipt = async ({ patientId, method, ref, note, lines }) => {
    const shift = await checkShift();
    if (!shift.success) return shift;
    const result = await request(() =>
        api.post("/api/cashier/receipts", {
            patientId: Number(patientId),
            paymentMethod: method,
            transactionReference: method === "CASH" ? null : ref?.trim() || null,
            notes: note?.trim() || null,
            lines,
        }),
    );
    return result.success ? ok({ ...result.data, createdAt: clinicText(result.data.createdAt), confirmedAt: clinicText(result.data.confirmedAt) }) : result;
};

// Walk-in money is counted for the whole visit: lines of the same visit go as one line
const sentLinesOf = (lines) => {
    const visits = new Map();
    const sent = [];
    lines.forEach((line) => {
        if (line.kind !== LINE.VISIT_SERVICE) {
            sent.push({ kind: line.kind, planId: line.planId, periodId: line.periodId ?? null, amount: line.amount, itemIds: line.itemIds?.length ? line.itemIds : undefined });
            return;
        }
        const same = visits.get(line.visitId);
        if (same) {
            same.amount += line.amount;
            if (line.itemIds?.length) same.itemIds = [...(same.itemIds ?? []), ...line.itemIds];
        } else {
            const next = { kind: line.kind, visitId: line.visitId, amount: line.amount, itemIds: line.itemIds?.length ? line.itemIds : undefined };
            visits.set(line.visitId, next);
            sent.push(next);
        }
    });
    return sent;
};

export const collect = ({ patientId, lines, method, ref, note }) => saveReceipt({ patientId, method, ref, note, lines: sentLinesOf(lines) });

// Sửa phiếu: a transfer receipt still waiting, with the patient worked out as if that receipt were not there (its own
// amounts are not held while it is being changed). data = { receipt, view }
export const getEditableReceipt = async ({ patientId, receiptId }) => {
    const loaded = await loadAccount(patientId);
    if (!loaded.success) return loaded;
    const receipt = loaded.data.receipts.find((r) => r.id === receiptId);
    if (!receipt) return fail(errors.NO_RECEIPT);
    if (receipt.status !== RECEIPT_STATUS.PENDING || receipt.method === "CASH") return fail(errors.NOT_EDITABLE);
    const others = { ...loaded.data, receipts: loaded.data.receipts.filter((r) => r.id !== receiptId) };
    return ok({ receipt, view: viewOf(others) });
};

// Same code, new items / amounts / method; cash confirms it at once (the backend checks every rule again)
export const updateReceipt = async ({ patientId, receiptId, method, lines }) => {
    const shift = await checkShift();
    if (!shift.success) return shift;
    const result = await request(() =>
        api.put(`/api/cashier/patients/${patientId}/receipts/${encodeURIComponent(receiptId)}`, { paymentMethod: method, lines: sentLinesOf(lines) }),
    );
    return result.success ? ok(withClinicTimes(result.data), result.message) : result;
};

// ---------- Quản lý phiếu thu ----------

const withClinicTimes = (r) => ({
    ...r,
    createdAt: clinicText(r.createdAt),
    confirmedAt: clinicText(r.confirmedAt),
    voidedAt: clinicText(r.voidedAt),
    reportedAt: clinicText(r.reportedAt),
});

// Receipts made on one clinic day (YYYY-MM-DD, default today), or with allDays the newest `take` of every day; newest first.
// data = { items, hasMore (allDays: older ones are left), day (one day: { confirmedTotal, confirmedCount, voidedTotal, voidedCount }) }
export const getReceiptList = async ({ date = "", status = "", search = "", allDays = false, page = 1, pageSize } = {}) => {
    const result = await request(() =>
        api.get("/api/cashier/receipts", {
            params: {
                date: allDays ? undefined : date || undefined,
                status: status || undefined,
                search: search.trim() || undefined,
                allDays: allDays || undefined,
                page,
                pageSize,
            },
            skipErrorPage: true,
        }),
    );
    return result.success ? ok({ ...result.data, items: result.data.items.map(withClinicTimes) }) : result;
};

// Manager (read only): receipts undone at the desk (Hoàn tác) on one clinic day, with who undid them, when and why
export const getUndoneReceipts = async (date) => {
    const result = await request(() =>
        api.get("/api/cashier-manager/receipts", { params: { date: date || undefined, status: RECEIPT_STATUS.VOIDED }, skipErrorPage: true }),
    );
    return result.success ? ok(result.data.items.map(withClinicTimes)) : result;
};

// confirm (by hand, with the bank code) / reject / undo need an open shift; report does not (the shift is closed by then)
const receiptAction = async ({ patientId, receiptId, action, body, needShift = true }) => {
    if (needShift) {
        const shift = await checkShift();
        if (!shift.success) return shift;
    }
    const result = await request(() => api.post(`/api/cashier/patients/${patientId}/receipts/${encodeURIComponent(receiptId)}/${action}`, body));
    return result.success ? ok(withClinicTimes(result.data), result.message) : result;
};

export const confirmTransferByHand = ({ patientId, receiptId, reference }) =>
    receiptAction({ patientId, receiptId, action: "confirm", body: { transactionReference: reference.trim() } });

export const rejectTransfer = ({ patientId, receiptId, reason }) => receiptAction({ patientId, receiptId, action: "reject", body: { reason: reason.trim() } });

// Hoàn tác: a receipt taken by mistake in the receptionist's open shift goes back to Còn phải thu, to be issued again
export const undoReceipt = ({ patientId, receiptId, reason }) => receiptAction({ patientId, receiptId, action: "undo", body: { reason: reason.trim() } });

export const reportReceipt = ({ patientId, receiptId, reason }) =>
    receiptAction({ patientId, receiptId, action: "report", body: { reason: reason.trim() }, needShift: false });

// A PENDING transfer / QR receipt: the money arrived (CONFIRMED) or did not (FAILED)
export const setReceiptStatus = async ({ patientId, receiptId, status }) => {
    if (![RECEIPT_STATUS.CONFIRMED, RECEIPT_STATUS.FAILED].includes(status)) return fail(errors.BAD_STATUS);
    const shift = await checkShift();
    if (!shift.success) return shift;
    const action = status === RECEIPT_STATUS.CONFIRMED ? "confirm" : "reject";
    const result = await request(() => api.post(`/api/cashier/patients/${patientId}/receipts/${encodeURIComponent(receiptId)}/${action}`));
    return result.success ? ok({ ...result.data, createdAt: clinicText(result.data.createdAt), confirmedAt: clinicText(result.data.confirmedAt) }) : result;
};
