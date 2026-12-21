import { ACCOUNT_STATUSES } from "../utils/constants/staff";
import api from "./api";
import { call } from "./receptionService";

// Patient accounts on the manager's account page (api/PatientAccounts, ClinicManager only). Paged by the backend.
// Locking only stops the sign-in: appointments, records and invoices stay, and reception still serves the patient.

export const PATIENT_ACCOUNT_PAGE_SIZE = 10;

const GENERIC_ERROR = "Có lỗi xảy ra, vui lòng thử lại sau.";

const MESSAGES = {
    "Patient account not found.": "Tài khoản bệnh nhân không còn tồn tại.",
    "This patient account is already deactivated.": "Tài khoản đã bị khoá trước đó.",
    "This patient account is already active.": "Tài khoản đang hoạt động.",
    "Deactivate patient account success!": "Đã khoá tài khoản bệnh nhân.",
    "Activate patient account success!": "Đã mở khoá tài khoản bệnh nhân.",
};

const toVietnamese = (message) => MESSAGES[message] ?? message ?? GENERIC_ERROR;

// The backend stores phones as +84...; the page shows them as 0...
const toLocalPhone = (phone) => (phone ?? "").replace(/^\+84/, "0");

const toAccount = (item) => ({
    id: item.userId,
    patientCode: item.patientCode ?? "",
    fullName: item.fullName,
    phone: toLocalPhone(item.phoneNumber),
    email: item.email ?? "",
    phoneConfirmed: Boolean(item.phoneNumberConfirmed),
    usesGoogle: Boolean(item.usesGoogle),
    status: item.isActive ? ACCOUNT_STATUSES.ACTIVE : ACCOUNT_STATUSES.LOCKED,
    createdAt: item.createdAt,
    dependentCount: item.dependentCount ?? 0,
    upcomingAppointmentCount: item.upcomingAppointmentCount ?? 0,
    dateOfBirth: item.dateOfBirth ?? null,
    gender: item.gender ?? "",
    address: item.address ?? "",
    dependents: (item.dependents ?? []).map((dependent) => ({
        id: dependent.patientId,
        patientCode: dependent.patientCode,
        fullName: dependent.fullName,
        relationship: dependent.relationship ?? "",
        dateOfBirth: dependent.dateOfBirth ?? null,
        gender: dependent.gender ?? "",
    })),
});

const toResult = (result) =>
    result.success ? { ...result, message: toVietnamese(result.message), data: toAccount(result.data) } : { ...result, message: toVietnamese(result.message) };

// Search by name, patient code, email or phone; filter by status.
export const getPatientAccounts = async ({ keyword = "", status = "", page = 1, pageSize = PATIENT_ACCOUNT_PAGE_SIZE } = {}) => {
    const result = await call(() =>
        api.get("/api/PatientAccounts", {
            params: {
                keyword: keyword || undefined,
                isActive: status ? status === ACCOUNT_STATUSES.ACTIVE : undefined,
                page,
                pageSize,
            },
        }),
    );
    if (!result.success) return { ...result, message: toVietnamese(result.message) };
    const data = result.data;
    return {
        ...result,
        data: { items: data.items.map(toAccount), page: data.pageNumber, pageSize: data.pageSize, totalItems: data.totalCount, totalPages: Math.max(1, data.totalPages) },
    };
};

export const getPatientAccount = async (id) => toResult(await call(() => api.get(`/api/PatientAccounts/${id}`)));

export const lockPatientAccount = async (id) => toResult(await call(() => api.put(`/api/PatientAccounts/${id}/deactivate`)));

export const unlockPatientAccount = async (id) => toResult(await call(() => api.put(`/api/PatientAccounts/${id}/activate`)));
