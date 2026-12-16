import { Clock, MapPin, Phone } from "lucide-react";
import Breadcrumb from "@/components/navigation/Breadcrumb";
import banner1 from "@/assets/banner/banner1.png";
import banner3 from "@/assets/banner/banner3.png";
import { CLINIC_ADDRESS, CLINIC_MAP_EMBED_URL, CLINIC_OPENING_HOURS } from "../../utils/messages";
import { ROUTES } from "../../utils/routes";
import useClinicHotline from "@/hooks/useClinicHotline";

const BREADCRUMB_ITEMS = [{ label: "Trang chủ", href: ROUTES.HOME }, { label: "Liên hệ" }];

const SECTION_CLASS = "py-12 md:py-16";

// The phone row shows once the hotline set in the System Settings is known
const contactInfo = (hotline) => [
    ...(hotline ? [{ key: "phone", Icon: Phone, label: "Số điện thoại", value: hotline.display, href: `tel:${hotline.tel}` }] : []),
    { key: "address", Icon: MapPin, label: "Địa chỉ", value: CLINIC_ADDRESS },
    { key: "hours", Icon: Clock, label: "Mở cửa", value: CLINIC_OPENING_HOURS },
];

const ContactPage = () => {
    const hotline = useClinicHotline();

    return (
        <div className="bg-canvas">
            <div className="container-public pb-6 pt-3">
                <Breadcrumb items={BREADCRUMB_ITEMS} />
            </div>

            <img src={banner1} alt="Nha khoa OZE" className="w-full bg-surface-tint object-contain px-6" />

            {/* Clinic address and map */}
            <section className={`container-public ${SECTION_CLASS}`}>
                <h1 className="text-center text-display-md">Địa chỉ phòng khám</h1>
                <div className="mt-8 overflow-hidden rounded-xl border border-border bg-surface-tint shadow-md">
                    <iframe
                        title={`Bản đồ Nha khoa OZE - ${CLINIC_ADDRESS}`}
                        src={CLINIC_MAP_EMBED_URL}
                        className="block h-72 w-full md:h-96"
                        loading="lazy"
                        referrerPolicy="no-referrer-when-downgrade"
                        allowFullScreen
                    />
                </div>
            </section>

            {/* Clinic info */}
            <section className="container-public grid grid-cols-1 items-center gap-12 pb-12 md:grid-cols-2 md:pb-16">
                <img src={banner3} alt="Nha khoa OZE" className="aspect-4/3 w-full rounded-2xl object-cover shadow-md" />
                <ul className="flex flex-col gap-4">
                    {contactInfo(hotline).map(({ key, Icon, label, value, href }) => (
                        <li key={key} className="flex items-start gap-6">
                            <span className="flex size-10 shrink-0 items-center justify-center rounded-full bg-primary-soft text-primary">
                                <Icon className="size-5" aria-hidden="true" />
                            </span>
                            <div className="text-body-md">
                                <p className="text-label text-muted">{label}</p>
                                {href ? (
                                    <a href={href} className="num font-semibold hover:underline">
                                        {value}
                                    </a>
                                ) : (
                                    <p className="text-ink">{value}</p>
                                )}
                            </div>
                        </li>
                    ))}
                </ul>
            </section>
        </div>
    );
};

export default ContactPage;
