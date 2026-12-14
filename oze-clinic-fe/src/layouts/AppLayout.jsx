import { Suspense, useRef, useState, useSyncExternalStore } from "react";
import PageFallback from "@/components/ui/PageFallback";
import { Outlet, useLocation } from "react-router-dom";
import Header from "./Header/Header.jsx";
import Sidebar from "./Sidebar/Sidebar.jsx";
import Footer from "./Footer/Footer.jsx";
import ErrorBoundary from "../components/error/ErrorBoundary.jsx";
import PatientProfileSwitcher from "../components/patient/PatientProfileSwitcher.jsx";
import useSession from "../hooks/useSession";
import { USER_ROLES } from "../utils/messages";
import { ROUTES } from "../utils/routes";

const SIDEBAR_ID = "app-sidebar";
// < 1024px: the sidebar is a drawer. 1024–1279px: it starts as an icon strip. 1280px+: it starts full.
const DESKTOP_QUERY = "(min-width: 64rem)";
const WIDE_QUERY = "(min-width: 80rem)";
// The user's own choice (full / icon strip), remembered per browser; none = follow the screen width.
const SIDEBAR_CHOICE_KEY = "sidebar_collapsed";

const subscribeTo = (media) => (onChange) => {
    const query = window.matchMedia(media);
    query.addEventListener("change", onChange);
    return () => query.removeEventListener("change", onChange);
};
const subscribeToDesktop = subscribeTo(DESKTOP_QUERY);
const subscribeToWide = subscribeTo(WIDE_QUERY);
const getIsDesktop = () => window.matchMedia(DESKTOP_QUERY).matches;
const getIsWide = () => window.matchMedia(WIDE_QUERY).matches;

const readSidebarChoice = () => {
    try {
        const saved = localStorage.getItem(SIDEBAR_CHOICE_KEY);
        return saved === null ? null : saved === "true";
    } catch {
        return null;
    }
};

const saveSidebarChoice = (collapsed) => {
    try {
        localStorage.setItem(SIDEBAR_CHOICE_KEY, String(collapsed));
    } catch {
        // Storage blocked (private window): the choice lasts until the page is reloaded.
    }
};

// Pages that act for the chosen family profile (phase 1 of dependents: booking and the appointment list)
// The booking page has its own "Đặt lịch cho" picker
const PROFILE_PAGES = new Set([ROUTES.APPOINTMENTS]);

const normalizePath = (pathname) => pathname.replace(/\/+$/, "") || "/";

const getPageGroupKey = (pathname) => `/${pathname.split("/")[1] ?? ""}`.toLowerCase();

// publicPage: a public page (home, services...) opened by a signed-in patient. Keeps the sidebar, drops the app padding, adds the footer.
const AppLayout = ({ publicPage = false }) => {
    const location = useLocation();
    const { role } = useSession();
    const isDesktop = useSyncExternalStore(subscribeToDesktop, getIsDesktop);
    const isWide = useSyncExternalStore(subscribeToWide, getIsWide);
    const toggleRef = useRef(null);
    const [collapsedChoice, setCollapsedChoice] = useState(readSidebarChoice);
    const collapsed = collapsedChoice ?? !isWide;
    const [drawerOpen, setDrawerOpen] = useState(false);
    const [drawerLocationKey, setDrawerLocationKey] = useState(location.key);

    if (drawerLocationKey !== location.key || (isDesktop && drawerOpen)) {
        setDrawerLocationKey(location.key);
        setDrawerOpen(false);
    }

    const showProfileSwitcher = role === USER_ROLES.PATIENT && !publicPage && PROFILE_PAGES.has(normalizePath(location.pathname));
    const sidebarOpen = isDesktop ? !collapsed : drawerOpen;
    const sidebarInDom = isDesktop || drawerOpen;

    const handleToggle = () => {
        if (isDesktop) {
            setCollapsedChoice(!collapsed);
            saveSidebarChoice(!collapsed);
        }
        else setDrawerOpen((current) => !current);
    };

    const header = (
        <div className="contents print:hidden">
            <Header
                onToggleSidebar={handleToggle}
                sidebarOpen={sidebarOpen}
                sidebarId={sidebarInDom ? SIDEBAR_ID : undefined}
                sidebarToggleRef={toggleRef}
            />
        </div>
    );

    const content = (
        <>
            <main className={publicPage ? "flex-1" : "app-content flex-1"}>
                <ErrorBoundary key={getPageGroupKey(location.pathname)}>
                    {showProfileSwitcher && <PatientProfileSwitcher />}
                    {publicPage ? (
                        <Suspense fallback={<PageFallback />}>
                            <Outlet />
                        </Suspense>
                    ) : (
                        <div className="mx-auto w-full max-w-app" data-role={role}>
                            <Suspense fallback={<PageFallback />}>
                                <Outlet />
                            </Suspense>
                        </div>
                    )}
                </ErrorBoundary>
            </main>
            {publicPage && <Footer />}
        </>
    );

    const drawer = drawerOpen && (
        <div className="contents print:hidden">
            <Sidebar id={SIDEBAR_ID} drawer onClose={() => setDrawerOpen(false)} returnFocusRef={toggleRef} />
        </div>
    );

    if (role === USER_ROLES.PATIENT) {
        return (
            <div className="flex min-h-dvh flex-col">
                {header}
                <div className="flex flex-1">
                    {isDesktop && (
                        <div className="contents print:hidden">
                            <Sidebar id={SIDEBAR_ID} collapsed={collapsed} underHeader />
                        </div>
                    )}
                    <div className="flex min-w-0 flex-1 flex-col">{content}</div>
                </div>
                {drawer}
            </div>
        );
    }

    return (
        <div className="flex min-h-dvh">
            {isDesktop && (
                <div className="contents print:hidden">
                    <Sidebar id={SIDEBAR_ID} collapsed={collapsed} />
                </div>
            )}
            <div className="flex min-w-0 flex-1 flex-col">
                {header}
                {content}
            </div>
            {drawer}
        </div>
    );
};

export default AppLayout;
