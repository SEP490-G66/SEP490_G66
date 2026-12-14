import { createElement } from "react";
import { Plus, X } from "lucide-react";
import FormField from "@/components/ui/FormField";
import { SERVICE_ICON_NAMES, getServiceIcon } from "@/utils/serviceIcons";

const IconSelect = ({ id, label, value, onChange }) => (
    <div className="flex shrink-0 items-center gap-2">
        <span className="flex size-9 shrink-0 items-center justify-center rounded-md bg-primary-soft text-primary" aria-hidden="true">
            {createElement(getServiceIcon(value), { className: "size-5" })}
        </span>
        <select id={id} aria-label={label} className="input w-40" value={value} onChange={(event) => onChange(event.target.value)}>
            {SERVICE_ICON_NAMES.map((name) => (
                <option key={name} value={name}>
                    {name}
                </option>
            ))}
        </select>
    </div>
);

// How the service is shown on the public website: menu, home page and the page /services/{slug}.
// website: { show, slug, order, imageUrl, details, benefits: [{ icon, title, description }], steps: [{ icon, title }] }
const ServiceWebsiteFields = ({ idPrefix, website, errors, onChange }) => {
    const id = (name) => `${idPrefix}-website-${name}`;
    const set = (name, value) => onChange({ ...website, [name]: value });
    const setItem = (list, index, name, value) =>
        set(
            list,
            website[list].map((item, at) => (at === index ? { ...item, [name]: value } : item)),
        );
    const removeItem = (list, index) =>
        set(
            list,
            website[list].filter((_, at) => at !== index),
        );

    return (
        <section aria-labelledby={id("title")} className="flex flex-col gap-4">
            <h3 id={id("title")} className="font-heading text-title text-ink">
                Hiển thị trên website
            </h3>
            <label className="flex items-center gap-2 text-body-md text-ink">
                <input type="checkbox" className="size-4 accent-primary" checked={website.show} onChange={(event) => set("show", event.target.checked)} />
                Hiện dịch vụ trên website
            </label>

            <div className="grid gap-4 sm:grid-cols-[minmax(0,2fr)_minmax(0,1fr)]">
                <FormField id={id("slug")} label="Đường dẫn" required={website.show} error={errors.websiteSlug}>
                    <div className="flex items-center gap-2">
                        <span className="shrink-0 text-body-md text-muted">/services/</span>
                        <input
                            id={id("slug")}
                            className="input"
                            maxLength={100}
                            aria-invalid={Boolean(errors.websiteSlug)}
                            aria-describedby={errors.websiteSlug ? `${id("slug")}-error` : undefined}
                            value={website.slug}
                            onChange={(event) => set("slug", event.target.value.toLowerCase())}
                        />
                    </div>
                </FormField>
                <FormField id={id("order")} label="Thứ tự trên menu">
                    <input
                        id={id("order")}
                        className="input"
                        inputMode="numeric"
                        value={website.order}
                        onChange={(event) => set("order", event.target.value.replace(/\D/g, "").slice(0, 3))}
                    />
                </FormField>
            </div>

            <FormField id={id("imageUrl")} label="Ảnh">
                <div className="flex items-center gap-3">
                    <input
                        id={id("imageUrl")}
                        className="input"
                        maxLength={500}
                        value={website.imageUrl}
                        onChange={(event) => set("imageUrl", event.target.value)}
                    />
                    {website.imageUrl.trim() && (
                        <img src={website.imageUrl.trim()} alt="" className="h-12 w-16 shrink-0 rounded-md bg-surface-muted object-cover" />
                    )}
                </div>
            </FormField>

            <FormField id={id("details")} label="Mô tả chi tiết">
                <textarea
                    id={id("details")}
                    className="input min-h-24"
                    maxLength={2000}
                    value={website.details}
                    onChange={(event) => set("details", event.target.value)}
                />
            </FormField>

            <fieldset className="flex flex-col gap-3">
                <legend className="mb-2 text-label text-ink">Lợi ích</legend>
                {website.benefits.map((benefit, index) => (
                    <div key={index} className="flex flex-col gap-2 rounded-lg border border-border p-3">
                        <div className="flex items-start gap-2">
                            <IconSelect
                                id={id(`benefit-${index}-icon`)}
                                label={`Biểu tượng lợi ích ${index + 1}`}
                                value={benefit.icon}
                                onChange={(value) => setItem("benefits", index, "icon", value)}
                            />
                            <input
                                aria-label={`Tiêu đề lợi ích ${index + 1}`}
                                className="input min-w-0 flex-1"
                                maxLength={100}
                                aria-invalid={Boolean(errors.websiteContent) && !benefit.title.trim()}
                                value={benefit.title}
                                onChange={(event) => setItem("benefits", index, "title", event.target.value)}
                            />
                            <button
                                type="button"
                                className="btn btn-secondary btn-icon size-9 shrink-0"
                                aria-label={`Xoá lợi ích ${index + 1}`}
                                onClick={() => removeItem("benefits", index)}
                            >
                                <X className="size-4" aria-hidden="true" />
                            </button>
                        </div>
                        <textarea
                            aria-label={`Mô tả lợi ích ${index + 1}`}
                            className="input min-h-16"
                            maxLength={300}
                            value={benefit.description}
                            onChange={(event) => setItem("benefits", index, "description", event.target.value)}
                        />
                    </div>
                ))}
                <button
                    type="button"
                    className="btn btn-link h-auto self-start font-semibold"
                    onClick={() => set("benefits", [...website.benefits, { icon: SERVICE_ICON_NAMES[0], title: "", description: "" }])}
                >
                    <Plus className="size-4" aria-hidden="true" />
                    Thêm lợi ích
                </button>
            </fieldset>

            <fieldset className="flex flex-col gap-3">
                <legend className="mb-2 text-label text-ink">Quy trình</legend>
                {website.steps.map((step, index) => (
                    <div key={index} className="flex items-start gap-2">
                        <span className="num mt-2 w-5 shrink-0 text-body-md text-muted">{index + 1}.</span>
                        <IconSelect
                            id={id(`step-${index}-icon`)}
                            label={`Biểu tượng bước ${index + 1}`}
                            value={step.icon}
                            onChange={(value) => setItem("steps", index, "icon", value)}
                        />
                        <input
                            aria-label={`Tên bước ${index + 1}`}
                            className="input min-w-0 flex-1"
                            maxLength={100}
                            aria-invalid={Boolean(errors.websiteContent) && !step.title.trim()}
                            value={step.title}
                            onChange={(event) => setItem("steps", index, "title", event.target.value)}
                        />
                        <button
                            type="button"
                            className="btn btn-secondary btn-icon size-9 shrink-0"
                            aria-label={`Xoá bước ${index + 1}`}
                            onClick={() => removeItem("steps", index)}
                        >
                            <X className="size-4" aria-hidden="true" />
                        </button>
                    </div>
                ))}
                <button
                    type="button"
                    className="btn btn-link h-auto self-start font-semibold"
                    onClick={() => set("steps", [...website.steps, { icon: SERVICE_ICON_NAMES[0], title: "" }])}
                >
                    <Plus className="size-4" aria-hidden="true" />
                    Thêm bước
                </button>
                {errors.websiteContent && (
                    <p className="error-text" role="alert">
                        {errors.websiteContent}
                    </p>
                )}
            </fieldset>
        </section>
    );
};

export default ServiceWebsiteFields;
