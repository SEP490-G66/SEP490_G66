import { PROFILE_LIMITS, VALIDATION_MESSAGES } from "./messages";
import { normalizePhone, validateBirthdate, validateEmail, validateFullName, validatePhone } from "./validation";

export const GUEST_FIELD_IDS = {
    FULL_NAME: "guest-full-name",
    GENDER: "guest-gender-male",
    BIRTHDATE: "guest-birthdate",
    PHONE: "guest-phone",
    ADDRESS: "guest-address",
    EMAIL: "guest-email",
};

export const EMPTY_GUEST = { fullName: "", gender: "", birthdate: "", phone: "", address: "", email: "" };

export const validateGuest = (values, today) => {
    const errors = {};
    const name = validateFullName(values.fullName);
    if (name) errors.fullName = name;
    if (!values.gender) errors.gender = VALIDATION_MESSAGES.GENDER_REQUIRED;
    const birthdate = validateBirthdate(values.birthdate, today);
    if (birthdate) errors.birthdate = birthdate;
    const phone = validatePhone(values.phone);
    if (phone) errors.phone = phone;
    if (values.address.trim().length > PROFILE_LIMITS.ADDRESS_MAX) errors.address = VALIDATION_MESSAGES.ADDRESS_TOO_LONG;
    const email = validateEmail(values.email);
    if (email) errors.email = email;
    return errors;
};

export const firstGuestError = (errors) =>
    [
        ["fullName", GUEST_FIELD_IDS.FULL_NAME],
        ["gender", GUEST_FIELD_IDS.GENDER],
        ["birthdate", GUEST_FIELD_IDS.BIRTHDATE],
        ["phone", GUEST_FIELD_IDS.PHONE],
        ["address", GUEST_FIELD_IDS.ADDRESS],
        ["email", GUEST_FIELD_IDS.EMAIL],
    ].find(([key]) => errors[key])?.[1] ?? null;

export const guestPayload = (values) => ({
    FullName: values.fullName.trim(),
    PhoneNumber: normalizePhone(values.phone),
    Email: values.email.trim() || null,
    Gender: values.gender,
    DateOfBirth: values.birthdate,
    Address: values.address.trim() || null,
});
