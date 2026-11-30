const PERCENT_MAX = 100;

// Deposit policy of a service variant, or of a service without variants (DepositPolicyConstants on the backend).
export const DEPOSIT_POLICY = { NONE: "NONE", ALLOWED: "ALLOWED", REQUIRED: "REQUIRED" };

export const POLICY_OPTIONS = [
    { value: DEPOSIT_POLICY.NONE, label: "Không áp dụng đặt cọc", hint: "Thu tiền sau khi thực hiện dịch vụ." },
    { value: DEPOSIT_POLICY.ALLOWED, label: "Cho phép đặt cọc", hint: "Lễ tân thống nhất với bệnh nhân tùy trường hợp." },
    { value: DEPOSIT_POLICY.REQUIRED, label: "Bắt buộc đặt cọc", hint: "Phải đáp ứng điều kiện cọc trước nội dung điều trị liên quan." },
];

export const EMPTY_DEPOSIT = { depositPolicy: DEPOSIT_POLICY.NONE, depositPercent: "", depositPurpose: "" };

// Form values of an item from serviceManagementService (depositPolicy, depositPercent, depositPurpose).
export const toDepositForm = (item) => ({
    depositPolicy: item.depositPolicy ?? DEPOSIT_POLICY.NONE,
    depositPercent: item.depositPercent == null ? "" : String(item.depositPercent),
    depositPurpose: item.depositPurpose ?? "",
});

// What is sent: no percent and no purpose when there is no deposit.
export const toDepositRequest = (form) =>
    form.depositPolicy === DEPOSIT_POLICY.NONE
        ? { depositPolicy: DEPOSIT_POLICY.NONE, depositPercent: null, depositPurpose: null }
        : { depositPolicy: form.depositPolicy, depositPercent: Number(form.depositPercent), depositPurpose: form.depositPurpose.trim() || null };

export const validateDeposit = (form) => {
    if (form.depositPolicy === DEPOSIT_POLICY.NONE) return {};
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
