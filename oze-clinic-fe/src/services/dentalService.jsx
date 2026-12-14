import api from "./api";
import { call } from "./receptionService";
import { getServiceIcon } from "../utils/serviceIcons";

export const toSearchText = (value) =>
    (value ?? "")
        .normalize("NFD")
        .replace(/[\u0300-\u036f]/g, "")
        .replace(/đ/g, "d")
        .replace(/Đ/g, "D")
        .toLowerCase()
        .trim();

// The service catalog of the database, shared by the header menu, the service pages and the booking form so one
// page load asks for it once. It is kept for a few minutes; a failed load is tried again next time.
const CATALOG_TTL_MS = 5 * 60 * 1000;
let catalogRequest = null;
let catalogLoadedAt = 0;

export const loadCatalog = () => {
    if (catalogRequest && Date.now() - catalogLoadedAt > CATALOG_TTL_MS) catalogRequest = null;
    if (!catalogRequest) {
        catalogLoadedAt = Date.now();
        catalogRequest = call(() => api.get("/api/appointments/bookable-services", { skipErrorPage: true })).then((result) => {
            if (result.success && Array.isArray(result.data)) return result.data;
            catalogRequest = null;
            return null;
        });
    }
    return catalogRequest;
};

// Search over the services read from the database: name, description and variant names
export const filterServices = (services, keyword) => {
    const text = toSearchText(keyword);
    if (!text) return services;
    return services.filter((service) => toSearchText(`${service.name} ${service.intro} ${service.types.map((type) => type.name).join(" ")}`).includes(text));
};

// The services of the public website (header menu, home page, footer, service pages), all set by the clinic manager on the
// service form: name, description, picture, longer text, benefits, steps and the active variants. Kept like the catalog.
let websiteRequest = null;
let websiteLoadedAt = 0;

const toWebsiteService = (row) => ({
    id: row.id,
    code: row.serviceCode,
    slug: row.slug,
    name: row.serviceName,
    imageUrl: row.imageUrl ?? null,
    intro: row.description ?? "",
    details: row.details ?? "",
    types: (row.variants ?? []).map((variant) => ({
        id: variant.id,
        name: variant.variantName,
        description: variant.description ?? "",
        imageUrl: null,
    })),
    benefits: (row.benefits ?? []).map((benefit) => ({ ...benefit, icon: getServiceIcon(benefit.icon) })),
    steps: (row.steps ?? []).map((step) => ({ ...step, icon: getServiceIcon(step.icon) })),
});

// [] when the services could not be loaded
export const loadMenuServices = () => {
    if (websiteRequest && Date.now() - websiteLoadedAt > CATALOG_TTL_MS) websiteRequest = null;
    if (!websiteRequest) {
        websiteLoadedAt = Date.now();
        websiteRequest = call(() => api.get("/api/services/website", { skipErrorPage: true })).then((result) => {
            if (result.success && Array.isArray(result.data)) return result.data.map(toWebsiteService);
            websiteRequest = null;
            return [];
        });
    }
    return websiteRequest;
};

// null when no service of the website has this address
export const loadMenuService = async (slug) => (await loadMenuServices()).find((service) => service.slug === slug) ?? null;
