import { MESSAGES, PASSWORD_LENGTH, PROFILE_LIMITS, VALIDATION_MESSAGES } from "./messages";

// Shared form rules (BR-002). Each validator returns the message to show, or undefined when the value is valid.

// MSG07 with the field name filled in, e.g. "Vui lòng nhập số điện thoại."
export const requiredMessage = (fieldName) => MESSAGES.MSG07.replace("[tên trường]", fieldName);

export const invalidMessage = (fieldName) => MESSAGES.MSG66.replace("[Tên trường]", fieldName);

export const isRequiredEmpty = (value) => value.trim() === "";

export const validateFullName = (value) => {
    if (isRequiredEmpty(value)) return requiredMessage("họ và tên");
    if (value.trim().length > PROFILE_LIMITS.FULL_NAME_MAX) return VALIDATION_MESSAGES.FULL_NAME_TOO_LONG;
    return undefined;
};

// One email rule for every form (the server also checks it): optional unless the form says otherwise, trimmed
export const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

export const validateEmail = (value) => {
    const trimmed = (value ?? "").trim();
    if (!trimmed) return undefined;
    if (trimmed.length > PROFILE_LIMITS.EMAIL_MAX || !EMAIL_PATTERN.test(trimmed)) return VALIDATION_MESSAGES.EMAIL_INVALID;
    return undefined;
};

// Vietnamese mobile number, the same rule as the server (PhoneNumberHelper): 0, 84 or +84, then 3, 5, 7, 8 or 9 and 8 digits.
export const PHONE_PATTERN = /^(0|\+84|84)[35789]\d{8}$/;

// People often type the number in groups ("0912 345 678", "0912.345.678"); those separators are dropped before
// checking and sending, as the server does.
export const normalizePhone = (value) => (value ?? "").replace(/[\s.-]/g, "");

export const isPhoneEmpty = (value) => normalizePhone(value) === "";

// Spaces are valid password characters, so only a truly empty value counts as empty.
export const isPasswordEmpty = (value) => value === "";

export const validatePhone = (value) => {
    if (isPhoneEmpty(value)) return requiredMessage("số điện thoại");
    if (!PHONE_PATTERN.test(normalizePhone(value))) return VALIDATION_MESSAGES.PHONE_INVALID;
    return undefined;
};

const isEmailIdentifier = (value) => value.includes("@");

export const normalizeIdentifier = (value) => {
    const trimmed = value.trim();
    return isEmailIdentifier(trimmed) ? trimmed : normalizePhone(trimmed);
};

export const validateIdentifier = (value) => {
    if (isRequiredEmpty(value)) return requiredMessage("số điện thoại hoặc email");
    const trimmed = value.trim();
    return isEmailIdentifier(trimmed) ? validateEmail(trimmed) : validatePhone(trimmed);
};

const LOWERCASE_PATTERN = /\p{Ll}/u;
const DIGIT_PATTERN = /\d/;

export const hasLowercase = (value) => LOWERCASE_PATTERN.test(value);

export const hasDigit = (value) => DIGIT_PATTERN.test(value);

// For Register / Reset / Change Password. Sign In only checks that the password is filled.
export const validatePassword = (value) => {
    if (isPasswordEmpty(value)) return requiredMessage("mật khẩu");
    if (value.length < PASSWORD_LENGTH.MIN || value.length > PASSWORD_LENGTH.MAX) return VALIDATION_MESSAGES.PASSWORD_LENGTH;
    if (!hasLowercase(value)) return VALIDATION_MESSAGES.PASSWORD_LOWERCASE;
    if (!hasDigit(value)) return VALIDATION_MESSAGES.PASSWORD_DIGIT;
    return undefined;
};

// Bookings are only for someone at least this old (the server checks the same rule)
export const MIN_BOOKING_AGE_YEARS = 3;

// The latest birth date that can book on `today` ("YYYY-MM-DD"): the same day MIN_BOOKING_AGE_YEARS years earlier
export const latestBookableBirthdate = (today) => {
    const [year, rest] = [today.slice(0, 4), today.slice(4)];
    return `${String(Number(year) - MIN_BOOKING_AGE_YEARS).padStart(4, "0")}${rest}`;
};

export const isOldEnoughToBook = (birthdate, today) => birthdate <= latestBookableBirthdate(today);

// No date of birth before this one is accepted (same as the backend)
export const EARLIEST_BIRTHDATE = "1900-01-01";
export const isTooEarlyBirthdate = (birthdate) => Boolean(birthdate) && birthdate < EARLIEST_BIRTHDATE;
// The one date-of-birth rule (account, profile, patient record, family member, booking, walk-in): required,
// not after today, not before EARLIEST_BIRTHDATE and at least MIN_BOOKING_AGE_YEARS years ago.
// `value` and `today` are "YYYY-MM-DD".
export const validateBirthdate = (value, today) => {
    if (!value) return VALIDATION_MESSAGES.BIRTHDATE_REQUIRED;
    if (value > today) return VALIDATION_MESSAGES.BIRTHDATE_IN_FUTURE;
    if (isTooEarlyBirthdate(value)) return VALIDATION_MESSAGES.BIRTHDATE_INVALID;
    if (!isOldEnoughToBook(value, today)) return VALIDATION_MESSAGES.BIRTHDATE_TOO_YOUNG;
    return undefined;
};

// New input is Male or Female; an older record may still hold "Other" and keeps it until it is changed
export const GENDER_VALUES = ["Male", "Female"];

export const validateGender = (value) => {
    if (!value) return VALIDATION_MESSAGES.GENDER_REQUIRED;
    if (!GENDER_VALUES.includes(value)) return VALIDATION_MESSAGES.GENDER_INVALID;
    return undefined;
};
