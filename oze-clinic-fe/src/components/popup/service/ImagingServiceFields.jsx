import FormField from "@/components/ui/FormField";
import { cx } from "@/utils/cx";
import { IMAGING_AREA_MODES, IMAGING_AREA_MODE_OPTIONS, IMAGING_SERVICE_MODALITIES, JAW_OPTIONS, MODALITY_LABELS } from "@/utils/imagingRequest";

// Imaging settings of an X-ray room service: the device it is taken on and how the doctor gives the area on the
// imaging order. No device = the doctor cannot order it. form: { imagingModality, imagingAreaMode, imagingDefaultArea,
// imagingAreaOptions (text, ";" between choices), imagingJaws ([UPPER / LOWER]) }; onChange(name, value).
const ImagingServiceFields = ({ idPrefix, form, errors, onChange }) => {
    const id = (name) => `${idPrefix}-${name}`;
    const invalid = (name) => ({
        "aria-invalid": Boolean(errors[name]),
        "aria-describedby": errors[name] ? `${id(name)}-error` : undefined,
    });
    const toggleJaw = (jaw) =>
        onChange("imagingJaws", form.imagingJaws.includes(jaw) ? form.imagingJaws.filter((item) => item !== jaw) : [...form.imagingJaws, jaw]);

    return (
        <section aria-labelledby={id("imaging-title")} className="flex flex-col gap-4">
            <h3 id={id("imaging-title")} className="font-heading text-title text-ink">
                Chỉ định chụp
            </h3>
            <div className="grid gap-4 sm:grid-cols-2">
                <FormField id={id("imagingModality")} label="Máy chụp" error={errors.imagingModality}>
                    <select
                        id={id("imagingModality")}
                        {...invalid("imagingModality")}
                        className={cx("input", !form.imagingModality && "text-placeholder")}
                        value={form.imagingModality}
                        onChange={(event) => onChange("imagingModality", event.target.value)}
                    >
                        <option value="">Không chọn</option>
                        {IMAGING_SERVICE_MODALITIES.map((modality) => (
                            <option key={modality} value={modality} className="text-ink">
                                {MODALITY_LABELS[modality] ?? modality}
                            </option>
                        ))}
                    </select>
                </FormField>
                {form.imagingModality && (
                    <FormField id={id("imagingAreaMode")} label="Cách chọn vùng" required error={errors.imagingAreaMode}>
                        <select
                            id={id("imagingAreaMode")}
                            {...invalid("imagingAreaMode")}
                            className={cx("input", !form.imagingAreaMode && "text-placeholder")}
                            value={form.imagingAreaMode}
                            onChange={(event) => onChange("imagingAreaMode", event.target.value)}
                        >
                            <option value="">Chọn cách chọn vùng</option>
                            {IMAGING_AREA_MODE_OPTIONS.map((option) => (
                                <option key={option.value} value={option.value} className="text-ink">
                                    {option.label}
                                </option>
                            ))}
                        </select>
                    </FormField>
                )}
            </div>
            {form.imagingModality && form.imagingAreaMode && (
                <div className="grid gap-4 sm:grid-cols-2">
                    <FormField
                        id={id("imagingDefaultArea")}
                        label="Vùng mặc định"
                        required={form.imagingAreaMode === IMAGING_AREA_MODES.FIXED}
                        error={errors.imagingDefaultArea}
                    >
                        <input
                            id={id("imagingDefaultArea")}
                            {...invalid("imagingDefaultArea")}
                            className="input"
                            maxLength={100}
                            value={form.imagingDefaultArea}
                            onChange={(event) => onChange("imagingDefaultArea", event.target.value)}
                        />
                    </FormField>
                    {form.imagingAreaMode === IMAGING_AREA_MODES.SIDES && (
                        <FormField id={id("imagingAreaOptions")} label="Danh sách vùng (cách nhau bởi dấu ;)" required error={errors.imagingAreaOptions}>
                            <input
                                id={id("imagingAreaOptions")}
                                {...invalid("imagingAreaOptions")}
                                className="input"
                                maxLength={300}
                                value={form.imagingAreaOptions}
                                onChange={(event) => onChange("imagingAreaOptions", event.target.value)}
                            />
                        </FormField>
                    )}
                    {form.imagingAreaMode === IMAGING_AREA_MODES.TEETH && (
                        <fieldset>
                            <legend className="label mb-2">Hàm trên sơ đồ</legend>
                            <div className="flex gap-4">
                                {JAW_OPTIONS.map((jaw) => (
                                    <label key={jaw.value} className="flex cursor-pointer items-center gap-2 text-body-sm text-ink">
                                        <input type="checkbox" className="size-4" checked={form.imagingJaws.includes(jaw.value)} onChange={() => toggleJaw(jaw.value)} />
                                        {jaw.label}
                                    </label>
                                ))}
                            </div>
                        </fieldset>
                    )}
                </div>
            )}
        </section>
    );
};

export default ImagingServiceFields;
