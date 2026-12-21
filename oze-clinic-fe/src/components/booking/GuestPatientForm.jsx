import { Link } from "react-router-dom";
import { GUEST_FIELD_IDS } from "@/utils/guestBooking";
import { GUEST_BOOKING_TEXT as TEXT, PROFILE_LIMITS } from "@/utils/messages";
import { ROUTES } from "@/utils/routes";
import { cx } from "@/utils/cx";
import { EARLIEST_BIRTHDATE, latestBookableBirthdate } from "@/utils/validation";

const errorId = (id) => `${id}-error`;

const Field = ({ id, label, required, optional, error, className, children }) => (
    <div className={cx("field", className)}>
        <label htmlFor={id} className={cx("label", required && "label-required")}>
            {label} {optional && <span className="text-body-sm font-normal text-muted">{TEXT.OPTIONAL}</span>}
        </label>
        {children}
        {error && (
            <p id={errorId(id)} className="error-text">
                {error}
            </p>
        )}
    </div>
);

const inputProps = (id, error) => ({
    id,
    className: "input",
    "aria-invalid": Boolean(error) || undefined,
    "aria-describedby": error ? errorId(id) : undefined,
});

// The basic patient fields of the booking forms. showPhone: false when the phone is asked elsewhere (the receptionist's lookup)
export const GuestPatientFields = ({ values, errors, onChange, today, showPhone = true }) => {
    const set = (key) => (event) => onChange(key, event.target.value);
    const email = (
        <Field id={GUEST_FIELD_IDS.EMAIL} label={TEXT.EMAIL} optional error={errors.email} className={showPhone ? "md:col-span-2" : undefined}>
            <input
                {...inputProps(GUEST_FIELD_IDS.EMAIL, errors.email)}
                type="email"
                autoComplete="email"
                maxLength={PROFILE_LIMITS.EMAIL_MAX}
                placeholder={TEXT.EMAIL_PLACEHOLDER}
                value={values.email}
                onChange={set("email")}
            />
        </Field>
    );

    return (
        <>
            <Field id={GUEST_FIELD_IDS.FULL_NAME} label={TEXT.FULL_NAME} required error={errors.fullName}>
                <input
                    {...inputProps(GUEST_FIELD_IDS.FULL_NAME, errors.fullName)}
                    autoComplete="name"
                    maxLength={PROFILE_LIMITS.FULL_NAME_MAX}
                    placeholder={TEXT.FULL_NAME_PLACEHOLDER}
                    value={values.fullName}
                    onChange={set("fullName")}
                />
            </Field>
            <fieldset className="field" aria-describedby={errors.gender ? errorId(GUEST_FIELD_IDS.GENDER) : undefined}>
                <legend className="label label-required">{TEXT.GENDER}</legend>
                <div className="flex min-h-control items-center gap-6">
                    {[
                        ["Male", TEXT.MALE, GUEST_FIELD_IDS.GENDER],
                        ["Female", TEXT.FEMALE, "guest-gender-female"],
                    ].map(([value, label, id]) => (
                        <label key={value} htmlFor={id} className="flex items-center gap-2 text-body-md text-ink">
                            <input
                                id={id}
                                type="radio"
                                name="guest-gender"
                                value={value}
                                checked={values.gender === value}
                                aria-invalid={Boolean(errors.gender) || undefined}
                                onChange={set("gender")}
                            />
                            {label}
                        </label>
                    ))}
                </div>
                {errors.gender && (
                    <p id={errorId(GUEST_FIELD_IDS.GENDER)} className="error-text">
                        {errors.gender}
                    </p>
                )}
            </fieldset>
            <Field id={GUEST_FIELD_IDS.BIRTHDATE} label={TEXT.BIRTHDATE} required error={errors.birthdate}>
                <input {...inputProps(GUEST_FIELD_IDS.BIRTHDATE, errors.birthdate)} type="date" min={EARLIEST_BIRTHDATE} max={latestBookableBirthdate(today)} value={values.birthdate} onChange={set("birthdate")} />
            </Field>
            {!showPhone && email}
            {showPhone && (
                <Field id={GUEST_FIELD_IDS.PHONE} label={TEXT.PHONE} required error={errors.phone}>
                    <input
                        {...inputProps(GUEST_FIELD_IDS.PHONE, errors.phone)}
                        type="tel"
                        inputMode="tel"
                        autoComplete="tel"
                        placeholder={TEXT.PHONE_PLACEHOLDER}
                        value={values.phone}
                        onChange={set("phone")}
                    />
                </Field>
            )}
            <Field id={GUEST_FIELD_IDS.ADDRESS} label={TEXT.ADDRESS} optional error={errors.address} className="md:col-span-2">
                <input
                    {...inputProps(GUEST_FIELD_IDS.ADDRESS, errors.address)}
                    autoComplete="street-address"
                    maxLength={PROFILE_LIMITS.ADDRESS_MAX}
                    placeholder={TEXT.ADDRESS_PLACEHOLDER}
                    value={values.address}
                    onChange={set("address")}
                />
            </Field>
            {showPhone && email}
        </>
    );
};

const GuestPatientForm = ({ values, errors, onChange, today }) => {
    return (
        <div className="flex flex-col gap-5">
            <p className="text-body-md text-body">
                {TEXT.HAS_ACCOUNT}{" "}
                <Link to={ROUTES.SIGN_IN} state={{ from: ROUTES.BOOK_APPOINTMENT }} className="font-semibold text-primary hover:underline">
                    {TEXT.SIGN_IN}
                </Link>{" "}
                {TEXT.HAS_ACCOUNT_END}
            </p>
            <div className="grid grid-cols-1 gap-5 md:grid-cols-2">
                <GuestPatientFields values={values} errors={errors} onChange={onChange} today={today} />
            </div>
        </div>
    );
};

export default GuestPatientForm;
