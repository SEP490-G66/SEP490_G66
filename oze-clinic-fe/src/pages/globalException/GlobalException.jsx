import { useEffect } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import LogoOze from "@/assets/logo/Logo.png";
import useSession from "../../hooks/useSession";
import { Exception } from "../../utils/globalException";
import { CLINIC_EMAIL } from "../../utils/messages";
import { ROUTES, getPostLoginRoute } from "../../utils/routes";
import useClinicHotline from "@/hooks/useClinicHotline";

const DEFAULT_CODE = 404;

const findException = (code) => Exception.find((item) => item.code === Number(code)) ?? Exception.find((item) => item.code === DEFAULT_CODE);

// Shows a global error by HTTP code: from the `code` prop (catch-all route) or the /error/:code param.
// Unknown codes fall back to 404. Always full screen, never inside a layout.
const GlobalException = ({ code }) => {
    const hotline = useClinicHotline();
    const params = useParams();
    const navigate = useNavigate();
    const { token } = useSession();
    const error = findException(code ?? params.code);

    useEffect(() => {
        document.title = `${error.code} - ${error.title}`;
    }, [error]);

    // No previous page in this tab (e.g. opened from a link): go home instead.
    const handleBack = () => {
        if (window.history.length > 1) navigate(-1);
        else navigate(ROUTES.HOME);
    };

    const card = (
        <div className="card-public mx-auto max-w-2xl md:p-12">
            <span className="inline-block rounded-full bg-danger-soft px-3 py-1 text-label text-danger">{error["label-status"]}</span>

            <h1 className="mt-4 text-heading-1 text-ink md:text-display-md">
                <span className="num">{error.code}</span> - {error.title}
            </h1>

            <h2 className="mt-8 text-heading-2 text-ink">Thông tin về lỗi</h2>
            <p className="mt-3 text-body-md text-body">{error.message}</p>

            <div className="mt-8 flex flex-wrap gap-4">
                {error.code === 401 && (
                    <Link to={ROUTES.SIGN_IN} className="btn btn-primary">
                        Đăng nhập lại
                    </Link>
                )}
                <button type="button" onClick={handleBack} className="btn btn-primary">
                    Quay lại
                </button>
                <Link to={token ? getPostLoginRoute() : ROUTES.HOME} className="btn btn-secondary">
                    {token ? "Về trang tổng quan" : "Về trang chủ"}
                </Link>
            </div>

            <hr className="my-8 border-border" />

            <p className="text-body-md text-body">
                Cần hỗ trợ gấp?{" "}
                {hotline && (
                    <>
                        Liên hệ số điện thoại:{" "}
                        <a href={`tel:${hotline.tel}`} className="num font-semibold text-primary underline-offset-4 hover:underline">
                            {hotline.display}
                        </a>{" "}
                        hoặc email:{" "}
                    </>
                )}
                {!hotline && <>Liên hệ email: </>}
                <a href={`mailto:${CLINIC_EMAIL}`} className="font-semibold text-primary underline-offset-4 hover:underline">
                    {CLINIC_EMAIL}
                </a>{" "}
                để nhận hỗ trợ.
            </p>
        </div>
    );

    return (
        <div className="flex min-h-dvh items-center bg-surface-tint">
            <section className="container-public w-full py-12 md:py-16">
                <Link to={ROUTES.HOME} className="mx-auto mb-8 block w-fit">
                    <img src={LogoOze} alt="OZE Dental" className="h-20 w-auto" />
                </Link>
                {card}
            </section>
        </div>
    );
};

export default GlobalException;
