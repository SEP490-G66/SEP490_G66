import Carousel from "@/components/ui/Carousel";
import ImageCard from "@/components/ui/ImageCard";
import SectionHeading from "@/components/ui/SectionHeading";
import useMenuServices from "@/hooks/useMenuServices";
import { getServiceDetailRoute } from "@/utils/routes";

const TITLE_ID = "home-services-title";

// Home page: the services of the menu, read from the database (name and description), the same list as the header menu.
// More than 4 so the carousel arrows have something to scroll on desktop.
const ServicesSection = () => {
    const services = useMenuServices();

    return (
        <section aria-labelledby={TITLE_ID} className="container-public flex flex-col gap-10 py-12 md:py-16">
            <SectionHeading id={TITLE_ID}>Dịch vụ</SectionHeading>
            {services?.length > 0 && (
                <Carousel label="Danh sách dịch vụ" previousLabel="Dịch vụ trước" nextLabel="Dịch vụ tiếp theo">
                    {services.map((service) => (
                        <ImageCard
                            key={service.slug}
                            imageUrl={service.imageUrl}
                            imageAlt={service.name}
                            title={service.name}
                            description={service.intro}
                            to={getServiceDetailRoute(service.slug)}
                            className="w-full"
                        />
                    ))}
                </Carousel>
            )}
        </section>
    );
};

export default ServicesSection;
