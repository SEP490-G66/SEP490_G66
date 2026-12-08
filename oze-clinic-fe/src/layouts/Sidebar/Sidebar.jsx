import { useEffect, useId, useRef, useState } from "react";
import { NavLink, matchPath, useLocation } from "react-router-dom";
import { ChevronDown, X } from "lucide-react";
import LogoOze from "@/assets/logo/Logo.png";
import useAsync from "@/hooks/useAsync";
import useSession from "@/hooks/useSession";
import { REQUEST_TYPES, getPendingRequests } from "@/services/adminReportService";
import { LEAVE_REQUESTS_CHANGED_EVENT } from "@/services/leaveRequestService";
import { REFUND_REQUESTS_CHANGED_EVENT } from "@/services/refundRequestService";
import { cx } from "@/utils/cx";
import { GUEST_HEADER_TEXT, USER_ROLES } from "@/utils/messages";
import { SIDEBAR_BADGES, getSidebarMenu } from "@/utils/sidebarMenu";

const FOCUSABLE_SELECTOR = "a[href], button:not([disabled])";
const SCROLL_LOCK_CLASS = "overflow-hidden";
// Groups the user closed, remembered per browser.
const CLOSED_GROUPS_KEY = "sidebar_closed_groups";

const readClosedGroups = () => {
    try {
        return new Set(JSON.parse(localStorage.getItem(CLOSED_GROUPS_KEY)) ?? []);
    } catch {
        return new Set();
    }
};

const saveClosedGroups = (closed) => {
    try {
        localStorage.setItem(CLOSED_GROUPS_KEY, JSON.stringify([...closed]));
    } catch {
        // Storage blocked (private window): the groups just open again next time.
    }
};

// True when the page is one of the group's children (or below it, e.g. a detail page).
const containsPath = (group, pathname) => group.children.some((child) => matchPath({ path: child.to, end: false }, pathname));

// Loads the counts of one role, keyed by SIDEBAR_BADGES values. Roles without badges are left out.
const BADGE_LOADERS = {
    [USER_ROLES.CLINIC_MANAGER]: async () => {
        const result = await getPendingRequests();
        if (!result.success) return {};
        const countOf = (type) => result.data.filter((request) => request.type === type).length;
        return {
            [SIDEBAR_BADGES.PENDING_LEAVES]: countOf(REQUEST_TYPES.LEAVE),
            [SIDEBAR_BADGES.PENDING_REFUNDS]: countOf(REQUEST_TYPES.REFUND),
        };
    },
};

// Counts shown next to links and children with a `badge` (see SIDEBAR_BADGES).
const useSidebarBadges = (role) => {
    const [version, setVersion] = useState(0);
    useEffect(() => {
        const refresh = () => setVersion((current) => current + 1);
        window.addEventListener(LEAVE_REQUESTS_CHANGED_EVENT, refresh);
        window.addEventListener(REFUND_REQUESTS_CHANGED_EVENT, refresh);
        return () => {
            window.removeEventListener(LEAVE_REQUESTS_CHANGED_EVENT, refresh);
            window.removeEventListener(REFUND_REQUESTS_CHANGED_EVENT, refresh);
        };
    }, []);
    const { value } = useAsync(() => BADGE_LOADERS[role]?.() ?? Promise.resolve({}), [role, version]);
    return value ?? {};
};

// Open / closed groups. The group holding the current page opens again whenever the page changes.
const useOpenGroups = (menu) => {
    const { pathname } = useLocation();
    const activeKeys = () => menu.filter((node) => node.children && containsPath(node, pathname)).map((node) => node.key);
    const withoutActive = (closed) => new Set([...closed].filter((key) => !activeKeys().includes(key)));

    const [closed, setClosed] = useState(() => withoutActive(readClosedGroups()));
    const [seenPath, setSeenPath] = useState(pathname);
    if (seenPath !== pathname) {
        setSeenPath(pathname);
        setClosed(withoutActive(closed));
    }

    const toggle = (key) => {
        const next = new Set(closed);
        if (next.has(key)) next.delete(key);
        else next.add(key);
        setClosed(next);
        saveClosedGroups(next);
    };

    return { isOpen: (key) => !closed.has(key), toggle, pathname };
};

// The logo file is white (made for the blue public header), so it is used as a mask and painted in the brand colour.
// size/position: "contain"/"center" shows the whole logo; "auto 100%"/"left center" keeps only its left part.
const logoMaskStyle = (size, position) => ({
    maskImage: `url(${LogoOze})`,
    WebkitMaskImage: `url(${LogoOze})`,
    maskRepeat: "no-repeat",
    WebkitMaskRepeat: "no-repeat",
    maskSize: size,
    WebkitMaskSize: size,
    maskPosition: position,
    WebkitMaskPosition: position,
});

// Logo.png is 2170×725; the "Z" icon takes its left ~330px.
// Expanded: the whole logo, 56px high (≈168px wide) to fit the 64px top row of the 256px sidebar.
// Collapsed (72px): only the tooth icon, cropped from the same file.
const Brand = ({ collapsed }) => (
    <span
        role="img"
        aria-label={GUEST_HEADER_TEXT.LOGO_ALT}
        className={cx("block shrink-0 bg-primary", collapsed ? "aspect-330/725 h-14" : "aspect-2170/725 h-14")}
        style={collapsed ? logoMaskStyle("auto 100%", "left center") : logoMaskStyle("contain", "center")}
    />
);

// Name of an icon on the collapsed strip, shown on hover / keyboard focus.
const RailTooltip = ({ label }) => (
    <span
        aria-hidden="true"
        className="pointer-events-none invisible absolute left-full top-1/2 z-40 ml-3 -translate-y-1/2 whitespace-nowrap rounded-md bg-surface-navy px-2 py-1 text-caption text-on-navy shadow-sm group-hover:visible group-focus-visible:visible"
    >
        {label}
    </span>
);

// Count on the corner of an icon of the collapsed strip.
const RailCount = ({ count }) => (
    <span className="sidebar-count absolute top-0.5 right-1 px-1.5 text-[10px] leading-4">
        {count}
        <span className="sr-only"> đang chờ</span>
    </span>
);

// Top-level link. count: the link's badge (0 shows nothing); collapsed, it sits on the icon's corner.
const SidebarLink = ({ item, collapsed, count = 0 }) => {
    const Icon = item.icon;

    return (
        <NavLink
            to={item.to}
            end={item.end}
            className={cx("sidebar-item group", collapsed && "justify-center px-0")}
        >
            <Icon aria-hidden="true" />
            <span className={cx("truncate", collapsed ? "sr-only" : "flex-1")}>{item.label}</span>
            {count > 0 &&
                (collapsed ? (
                    <RailCount count={count} />
                ) : (
                    <span className="sidebar-count">
                        {count}
                        <span className="sr-only"> đang chờ</span>
                    </span>
                ))}
            {collapsed && <RailTooltip label={item.label} />}
        </NavLink>
    );
};

// Group head (icon, name, chevron) that opens / closes its children, which hang on a guide line.
const SidebarGroup = ({ group, open, onToggle, badges, drawer }) => {
    const listId = useId();
    const Icon = group.icon;

    return (
        <>
            <button
                type="button"
                className="sidebar-item sidebar-group"
                aria-expanded={open}
                aria-controls={listId}
                onClick={onToggle}
            >
                <Icon aria-hidden="true" />
                <span className="flex-1 truncate text-left">{group.label}</span>
                <ChevronDown
                    className={cx("size-4 transition-transform duration-200", !open && "-rotate-90")}
                    aria-hidden="true"
                />
            </button>
            {open && (
                <ul id={listId} className="ml-[21px] mt-0.5 flex flex-col gap-0.5 border-l border-border py-0.5 pl-2.5">
                    {group.children.map((child) => {
                        const count = child.badge ? badges[child.badge] : 0;
                        return (
                            <li key={child.key}>
                                <NavLink to={child.to} className={cx("sidebar-subitem", drawer && "h-11")}>
                                    <span className="flex-1 truncate">{child.label}</span>
                                    {count > 0 && (
                                        <span className="sidebar-count">
                                            {count}
                                            <span className="sr-only"> đang chờ</span>
                                        </span>
                                    )}
                                </NavLink>
                            </li>
                        );
                    })}
                </ul>
            )}
        </>
    );
};

// A group on the collapsed strip: its icon opens a small menu beside the strip with all its children.
const CollapsedGroup = ({ group, active, badges }) => {
    const [open, setOpen] = useState(false);
    const boxRef = useRef(null);
    const menuId = useId();
    const { pathname } = useLocation();
    const [seenPath, setSeenPath] = useState(pathname);
    if (seenPath !== pathname) {
        setSeenPath(pathname);
        setOpen(false);
    }

    useEffect(() => {
        if (!open) return undefined;
        const closeOutside = (event) => {
            if (!boxRef.current?.contains(event.target)) setOpen(false);
        };
        const closeOnEscape = (event) => {
            if (event.key === "Escape") setOpen(false);
        };
        document.addEventListener("mousedown", closeOutside);
        document.addEventListener("keydown", closeOnEscape);
        return () => {
            document.removeEventListener("mousedown", closeOutside);
            document.removeEventListener("keydown", closeOnEscape);
        };
    }, [open]);

    const Icon = group.icon;
    const total = group.children.reduce((sum, child) => sum + (child.badge ? (badges[child.badge] ?? 0) : 0), 0);

    return (
        <div ref={boxRef} className="relative">
            <button
                type="button"
                className={cx("sidebar-item group w-full justify-center px-0", active && "sidebar-item-active")}
                aria-label={group.label}
                aria-expanded={open}
                aria-controls={menuId}
                onClick={() => setOpen((current) => !current)}
            >
                <Icon aria-hidden="true" />
                {total > 0 && <RailCount count={total} />}
                {!open && <RailTooltip label={group.label} />}
            </button>
            {open && (
                <div id={menuId} className="absolute left-full top-0 z-40 ml-4 min-w-52 rounded-lg border border-border bg-canvas p-2 shadow-lg">
                    <p className="px-3 pb-1.5 pt-1 text-caption font-semibold text-muted">{group.label}</p>
                    <ul className="flex flex-col gap-0.5">
                        {group.children.map((child) => {
                            const count = child.badge ? badges[child.badge] : 0;
                            return (
                                <li key={child.key}>
                                    <NavLink to={child.to} className="sidebar-subitem whitespace-nowrap">
                                        <span className="flex-1">{child.label}</span>
                                        {count > 0 && (
                                            <span className="sidebar-count">
                                                {count}
                                                <span className="sr-only"> đang chờ</span>
                                            </span>
                                        )}
                                    </NavLink>
                                </li>
                            );
                        })}
                    </ul>
                </div>
            )}
        </div>
    );
};

const SidebarNav = ({ menu, collapsed = false, drawer = false }) => {
    const { role } = useSession();
    const badges = useSidebarBadges(role);
    const { isOpen, toggle, pathname } = useOpenGroups(menu);

    return (
        <nav
            aria-label="Thanh bên"
            className={cx("flex min-h-0 flex-1 flex-col px-3 py-4", collapsed ? "overflow-visible" : "overflow-y-auto")}
        >
            <ul className="flex flex-col gap-1">
                {menu.map((node) => (
                    <li key={node.key} className={cx(node.children && !collapsed && "pt-2")}>
                        {!node.children && <SidebarLink item={node} collapsed={collapsed} count={node.badge ? badges[node.badge] : 0} />}
                        {node.children && collapsed && <CollapsedGroup group={node} active={containsPath(node, pathname)} badges={badges} />}
                        {node.children && !collapsed && (
                            <SidebarGroup
                                group={node}
                                open={isOpen(node.key)}
                                onToggle={() => toggle(node.key)}
                                badges={badges}
                                drawer={drawer}
                            />
                        )}
                    </li>
                ))}
            </ul>
        </nav>
    );
};

const SidebarDrawer = ({ id, menu, onClose, returnFocusRef }) => {
    const dialogRef = useRef(null);
    const closeButtonRef = useRef(null);

    useEffect(() => {
        const returnTarget = returnFocusRef?.current;
        document.body.classList.add(SCROLL_LOCK_CLASS);
        closeButtonRef.current?.focus();
        return () => {
            document.body.classList.remove(SCROLL_LOCK_CLASS);
            returnTarget?.focus();
        };
    }, [returnFocusRef]);

    const handleKeyDown = (event) => {
        if (event.key === "Escape") {
            event.preventDefault();
            onClose();
            return;
        }
        if (event.key !== "Tab") return;

        const focusables = Array.from(dialogRef.current.querySelectorAll(FOCUSABLE_SELECTOR));
        const first = focusables[0];
        const last = focusables.at(-1);
        const current = document.activeElement;

        if (!focusables.includes(current)) {
            event.preventDefault();
            (event.shiftKey ? last : first)?.focus();
        } else if (event.shiftKey && current === first) {
            event.preventDefault();
            last.focus();
        } else if (!event.shiftKey && current === last) {
            event.preventDefault();
            first.focus();
        }
    };

    return (
        <div className="fixed inset-0 z-50">
            <div
                aria-hidden="true"
                className="absolute inset-0 bg-surface-navy/45 transition-opacity duration-200 ease-out starting:opacity-0 motion-reduce:transition-none"
                onClick={onClose}
            />
            <div
                ref={dialogRef}
                id={id}
                role="dialog"
                aria-modal="true"
                aria-label="Thanh bên"
                tabIndex={-1}
                onKeyDown={handleKeyDown}
                className="absolute inset-y-0 left-0 flex w-sidebar max-w-full flex-col bg-canvas shadow-lg transition-transform duration-200 ease-out starting:-translate-x-full motion-reduce:transition-none"
            >
                <div className="flex h-topbar shrink-0 items-center justify-between gap-2 border-b border-border pl-5 pr-3">
                    <Brand />
                    <button
                        ref={closeButtonRef}
                        type="button"
                        className="btn btn-icon shrink-0 hover:bg-surface-tint"
                        aria-label="Đóng thanh bên"
                        title="Đóng thanh bên"
                        onClick={onClose}
                    >
                        <X className="size-5" aria-hidden="true" />
                    </button>
                </div>
                {menu.length > 0 && <SidebarNav menu={menu} drawer />}
            </div>
        </div>
    );
};

const Sidebar = ({ id, drawer = false, collapsed = false, underHeader = false, onClose, returnFocusRef }) => {
    const { role } = useSession();
    const menu = getSidebarMenu(role);

    if (drawer) return <SidebarDrawer id={id} menu={menu} onClose={onClose} returnFocusRef={returnFocusRef} />;

    return (
        <div
            id={id}
            className={cx(
                "sidebar z-20 shrink-0 gap-0 p-0",
                underHeader ? "sidebar-under-header" : "sticky top-0 h-dvh",
                collapsed ? "w-sidebar-collapsed" : "w-sidebar",
            )}
        >
            {!underHeader && (
                <div
                    className={cx(
                        "flex h-topbar shrink-0 items-center border-b border-border",
                        collapsed ? "justify-center" : "px-5",
                    )}
                >
                    <Brand collapsed={collapsed} />
                </div>
            )}
            {menu.length > 0 && <SidebarNav menu={menu} collapsed={collapsed} />}
        </div>
    );
};

export default Sidebar;
