import { useState } from "react";
import { toast } from "react-toastify";
import FormField from "@/components/ui/FormField";
import Modal from "@/components/ui/Modal";
import { createDependent, updateDependent } from "@/services/dependentService";
import { EARLIEST_BIRTHDATE, isOldEnoughToBook, isTooEarlyBirthdate, latestBookableBirthdate, validatePhone } from "@/utils/validation";
import { getClinicToday } from "@/utils/format";
import { DEPENDENT_TEXT as TEXT, GENERIC_ERROR_MESSAGE, GUEST_BOOKING_TEXT } from "@/utils/messages";

const IDS = { NAME: "dependent-full-name", GENDER: "dependent-gender-male", BIRTHDATE: "dependent-birthdate", RELATIONSHIP: "dependent-relationship", PHONE: "dependent-phone" };
const errorId = (id) => `${id}-error`;
const NAME_MAX_LENGTH = 100;

const validate = (values, today) => {
    const errors = {};
    const name = values.fullName.trim();
    if (!name) errors.fullName = GUEST_BOOKING_TEXT.ERR_FULL_NAME;
    else if (name.length > NAME_MAX_LENGTH) errors.fullName = GUEST_BOOKING_TEXT.ERR_FULL_NAME_LONG;
    if (!values.gender) errors.gender = GUEST_BOOKING_TEXT.ERR_GENDER;
    if (!values.birthdate) errors.birthdate = GUEST_BOOKING_TEXT.ERR_BIRTHDATE;
    else if (values.birthdate > today) errors.birthdate = GUEST_BOOKING_TEXT.ERR_BIRTHDATE_FUTURE;
    else if (isTooEarlyBirthdate(values.birthdate)) errors.birthdate = GUEST_BOOKING_TEXT.ERR_BIRTHDATE_INVALID;
    else if (!isOldEnoughToBook(values.birthdate, today)) errors.birthdate = GUEST_BOOKING_TEXT.ERR_BIRTHDATE_TOO_YOUNG;
    if (!values.relationship) errors.relationship = TEXT.ERR_RELATIONSHIP;
    // The phone is optional: checked only when given
    if (values.phone.trim()) errors.phone = validatePhone(values.phone);
    return errors;
};

const FIRST_ERROR = [
    ["fullName", IDS.NAME],
    ["gender", IDS.GENDER],
    ["birthdate", IDS.BIRTHDATE],
    ["relationship", IDS.RELATIONSHIP],
    ["phone", IDS.PHONE],
];

// Add (dependent = null) or edit a family profile: name, gender, date of birth, relationship and an optional phone
const DependentFormModal = ({ dependent, onClose, onSaved }) => {
    const today = getClinicToday();
    const [values, setValues] = useState({
        fullName: dependent?.fullName ?? "",
        gender: dependent?.gender ?? "",
        birthdate: dependent?.dateOfBirth ?? "",
        relationship: dependent?.relationship ?? "",
        phone: dependent?.phoneNumber?.replace(/^\+84/, "0") ?? "",
    });
    const [errors, setErrors] = useState({});
    const [formAlert, setFormAlert] = useState(null);
    const [saving, setSaving] = useState(false);

    const change = (key) => (event) => {
        const { value } = event.target;
        setValues((current) => ({ ...current, [key]: value }));
        setErrors((current) => ({ ...current, [key]: undefined }));
    };

    const handleSubmit = async (event) => {
        event.preventDefault();
        const found = validate(values, today);
        setErrors(found);
        const first = FIRST_ERROR.find(([key]) => found[key]);
        if (first) {
            document.getElementById(first[1])?.focus();
            return;
        }
        setFormAlert(null);
        setSaving(true);
        const result = dependent ? await updateDependent(dependent.id, values) : await createDependent(values);
        setSaving(false);
        if (!result.success) {
            setFormAlert(result.message ?? GENERIC_ERROR_MESSAGE);
            return;
        }
        toast.success(result.message);
        onSaved(result.data);
    };

    const fieldProps = (id, error) => ({
        id,
        className: "input",
        disabled: saving,
        "aria-invalid": Boolean(error) || undefined,
        "aria-describedby": error ? errorId(id) : undefined,
    });

    return (
        <Modal title={dependent ? TEXT.FORM_EDIT_TITLE : TEXT.FORM_ADD_TITLE} onClose={onClose} closeDisabled={saving}>
            <form noValidate onSubmit={handleSubmit} className="mt-6 flex flex-col gap-4">
                {formAlert && (
                    <div role="alert" className="alert alert-danger">
                        {formAlert}
                    </div>
                )}
                <FormField id={IDS.NAME} label={TEXT.FULL_NAME} required error={errors.fullName}>
                    <input
                        {...fieldProps(IDS.NAME, errors.fullName)}
                        autoComplete="off"
                        maxLength={NAME_MAX_LENGTH}
                        placeholder={TEXT.FULL_NAME_PLACEHOLDER}
                        value={values.fullName}
                        onChange={change("fullName")}
                    />
                </FormField>
                <fieldset className="field" aria-describedby={errors.gender ? errorId(IDS.GENDER) : undefined}>
                    <legend className="label label-required">{TEXT.GENDER}</legend>
                    <div className="flex min-h-control items-center gap-6">
                        {[
                            ["Male", TEXT.MALE, IDS.GENDER],
                            ["Female", TEXT.FEMALE, "dependent-gender-female"],
                        ].map(([value, label, id]) => (
                            <label key={value} htmlFor={id} className="flex items-center gap-2 text-body-md text-ink">
                                <input
                                    id={id}
                                    type="radio"
                                    name="dependent-gender"
                                    value={value}
                                    checked={values.gender === value}
                                    disabled={saving}
                                    aria-invalid={Boolean(errors.gender) || undefined}
                                    onChange={change("gender")}
                                />
                                {label}
                            </label>
                        ))}
                    </div>
                    {errors.gender && (
                        <p id={errorId(IDS.GENDER)} className="error-text">
                            {errors.gender}
                        </p>
                    )}
                </fieldset>
                <FormField id={IDS.BIRTHDATE} label={TEXT.BIRTHDATE} required error={errors.birthdate}>
                    <input {...fieldProps(IDS.BIRTHDATE, errors.birthdate)} type="date" min={EARLIEST_BIRTHDATE} max={latestBookableBirthdate(today)} value={values.birthdate} onChange={change("birthdate")} />
                </FormField>
                <FormField id={IDS.RELATIONSHIP} label={TEXT.RELATIONSHIP} required error={errors.relationship}>
                    <select {...fieldProps(IDS.RELATIONSHIP, errors.relationship)} value={values.relationship} onChange={change("relationship")}>
                        <option value="">{TEXT.RELATIONSHIP_PLACEHOLDER}</option>
                        {Object.entries(TEXT.RELATIONSHIPS).map(([value, label]) => (
                            <option key={value} value={value}>
                                {label}
                            </option>
                        ))}
                    </select>
                </FormField>
                <FormField id={IDS.PHONE} label={TEXT.PHONE} help={TEXT.PHONE_HINT} error={errors.phone}>
                    <input {...fieldProps(IDS.PHONE, errors.phone)} type="tel" inputMode="tel" autoComplete="off" value={values.phone} onChange={change("phone")} />
                </FormField>
                <div className="modal-actions">
                    <button type="button" className="btn btn-secondary" disabled={saving} onClick={onClose}>
                        {TEXT.CANCEL}
                    </button>
                    <button type="submit" className="btn btn-primary" disabled={saving}>
                        {saving && <span className="btn-spinner" aria-hidden="true" />}
                        {saving ? TEXT.SAVING : TEXT.SAVE}
                    </button>
                </div>
            </form>
        </Modal>
    );
};

export default DependentFormModal;
