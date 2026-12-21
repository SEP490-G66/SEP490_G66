import { useEffect, useEffectEvent } from "react";
import { HubConnectionBuilder, HubConnectionState, LogLevel } from "@microsoft/signalr";
import { toNotification } from "@/services/notificationService";
import { getSessionToken } from "@/services/sessionStore";

export const LIVE_NOTIFICATION_EVENT = "oze:notification";

const HUB_PATH = "/hubs/notifications";
const HUB_EVENT = "notification";
const RECONNECT_DELAYS_MS = [0, 2000, 5000, 10000, 30000];
const FALLBACK_INTERVAL_MS = 30_000;
// Waits between two tries to open the connection when the server cannot be reached (restarting, deploying): longer
// each time, so a server that is down is not asked every few seconds (each failed try is an error in the console)
const RESTART_DELAYS_MS = [5000, 15_000, 30_000, 60_000];

const useLiveNotifications = ({ onNotification, onFallbackTick }) => {
    const receive = useEffectEvent(onNotification);
    const fallback = useEffectEvent(onFallbackTick);

    useEffect(() => {
        if (!getSessionToken()) return undefined;
        const connection = new HubConnectionBuilder()
            .withUrl(`${import.meta.env.VITE_API_URL}${HUB_PATH}`, { accessTokenFactory: () => getSessionToken() ?? "", withCredentials: false })
            .withAutomaticReconnect(RECONNECT_DELAYS_MS)
            .configureLogging(LogLevel.None)
            .build();
        let stopped = false;
        let restartTimer = null;
        let failures = 0;

        // A hidden tab or a lost network does not try: it tries again when the tab is shown or the network is back
        const canTry = () => !stopped && !document.hidden && navigator.onLine !== false && Boolean(getSessionToken());

        const start = () => {
            clearTimeout(restartTimer);
            restartTimer = null;
            if (!canTry() || connection.state !== HubConnectionState.Disconnected) return;
            connection
                .start()
                .then(() => {
                    failures = 0;
                })
                .catch(() => scheduleRestart());
        };

        const scheduleRestart = () => {
            if (stopped) return;
            const delay = RESTART_DELAYS_MS[Math.min(failures, RESTART_DELAYS_MS.length - 1)];
            failures += 1;
            clearTimeout(restartTimer);
            restartTimer = setTimeout(start, delay);
        };

        const resume = () => {
            if (!canTry() || connection.state !== HubConnectionState.Disconnected) return;
            failures = 0;
            start();
        };

        connection.on(HUB_EVENT, (item) => {
            const notification = toNotification(item);
            receive(notification);
            window.dispatchEvent(new CustomEvent(LIVE_NOTIFICATION_EVENT, { detail: notification }));
        });
        // Automatic reconnect gave up (or the server closed it): try again later, more and more slowly
        connection.onclose(() => scheduleRestart());
        document.addEventListener("visibilitychange", resume);
        window.addEventListener("online", resume);
        start();

        const fallbackTimer = setInterval(() => {
            if (connection.state !== HubConnectionState.Connected) fallback();
        }, FALLBACK_INTERVAL_MS);

        return () => {
            stopped = true;
            clearTimeout(restartTimer);
            clearInterval(fallbackTimer);
            document.removeEventListener("visibilitychange", resume);
            window.removeEventListener("online", resume);
            connection.stop();
        };
    }, []);
};

export default useLiveNotifications;
