const PERCENT_MAX = 100;

// When a service variant (or a service without variants) is paid (DepositPolicyConstants on the backend).
export const DEPOSIT_POLICY = { NONE: "NONE", ALLOWED: "ALLOWED", REQUIRED: "REQUIRED", STAGED: "STAGED" };

export const POLICY_OPTIONS = [
    { value: DEPOSIT_POLICY.NONE, label: "Trả sau", hint: "Thu tiền sau khi thực hiện dịch vụ." },
    { value: DEPOSIT_POLICY.REQUIRED, label: "Đặt cọc", hint: "Thu cọc trước buổi đầu của kế hoạch, phần còn lại trả sau." },
    { value: DEPOSIT_POLICY.STAGED, label: "Trả theo giai đoạn", hint: "Trả trước từng đợt của kế hoạch, trả xong mới làm." },
    { value: DEPOSIT_POLICY.ALLOWED, label: "Cho phép đặt cọc", hint: "Lễ tân thống nhất với bệnh nhân tùy trường hợp." },
];

// Policies that take a deposit percent
export const hasPercent = (policy) => policy === DEPOSIT_POLICY.REQUIRED || policy === DEPOSIT_POLICY.ALLOWED;

export const EMPTY_DEPOSIT = { depositPolicy: DEPOSIT_POLICY.NONE, depositPercent: "", depositPurpose: "" };

// Form values of an item from serviceManagementService (depositPolicy, depositPercent, depositPurpose).
export const toDepositForm = (item) => ({
    depositPolicy: item.depositPolicy ?? DEPOSIT_POLICY.NONE,
    depositPercent: item.depositPercent == null ? "" : String(item.depositPercent),
    depositPurpose: item.depositPurpose ?? "",
});

// What is sent: no percent and no purpose when paid after; no percent when paid stage by stage.
export const toDepositRequest = (form) => {
    if (form.depositPolicy === DEPOSIT_POLICY.NONE) return { depositPolicy: DEPOSIT_POLICY.NONE, depositPercent: null, depositPurpose: null };
    const depositPurpose = form.depositPurpose.trim() || null;
    if (!hasPercent(form.depositPolicy)) return { depositPolicy: form.depositPolicy, depositPercent: null, depositPurpose };
    return { depositPolicy: form.depositPolicy, depositPercent: Number(form.depositPercent), depositPurpose };
};

export const validateDeposit = (form) => {
    if (!hasPercent(form.depositPolicy)) return {};
    const percent = Number(form.depositPercent);
    if (form.depositPercent === "" || !(percent > 0) || percent > PERCENT_MAX) return { depositPercent: "Tỷ lệ cọc phải lớn hơn 0 và không quá 100%." };
    return {};
};

// Keeps digits and one decimal separator, e.g. "30" or "12.5"; at most 100.
export const toPercent = (value) => {
    const cleaned = value.replace(",", ".").replace(/[^\d.]/g, "");
    const [whole, ...rest] = cleaned.split(".");
    const text = rest.length ? `${whole}.${rest.join("").slice(0, 2)}` : whole;
    return Number(text) > PERCENT_MAX ? String(PERCENT_MAX) : text.replace(/^0+(?=\d)/, "");
};
