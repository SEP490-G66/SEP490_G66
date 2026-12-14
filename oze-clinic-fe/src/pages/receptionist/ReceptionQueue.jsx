import { useCallback, useEffect, useRef, useState } from "react";
import { useLocation } from "react-router-dom";
import { toast } from "react-toastify";
import QueueKindFilter from "@/components/reception-queue/QueueKindFilter";
import QueueRoomDetail from "@/components/reception-queue/QueueRoomDetail";
import QueueRoomList from "@/components/reception-queue/QueueRoomList";
import QueuePriorityDialog from "@/components/reception-queue/QueuePriorityDialog";
import QueueMoveDialog from "@/components/reception/QueueMoveDialog";
import { clockOf, report, useDoctorsOnDuty } from "@/components/reception/receptionUtils";
import useAppointmentLink from "@/hooks/useAppointmentLink";
import { usePageTitle } from "@/hooks/usePatientRecordNav";
import { changeQueuePriority, getQueueEntries, getTodayAppointments, getWaitingList, reassignDoctor } from "@/services/receptionService";
import {
    EMPTY_QUEUE_FILTERS,
    QUEUE_TABS,
    canChangePriority,
    entryRows,
    examRooms,
    examRows,
    groupRooms,
    isWaitingRow,
    matchesQueue,
    orderRows,
    otherRooms,
    splitDoctors,
    waitingCount,
} from "@/utils/queueBoard";
import { QUEUE_TEXT as TEXT } from "@/utils/messages";
import { fitsRoomTypes } from "@/utils/constants/room";
import { serverNow } from "@/services/clinicTimeService";

const REFRESH_MS = 20_000;

const loadQueue = async () => {
    // The board shows its own error and keeps the last data, so a failed (auto) refresh never opens the global error page
    const READ = { skipErrorPage: true };
    const [waiting, today, entries] = await Promise.all([getWaitingList(READ), getTodayAppointments(READ), getQueueEntries(undefined, READ)]);
    const list = (r) => (Array.isArray(r.data) ? r.data : (r.data?.items ?? []));
    return {
        ok: waiting.success && today.success && entries.success,
        parts: { waiting: waiting.success, today: today.success, entries: entries.success },
        waiting: list(waiting),
        today: list(today),
        entries: list(entries),
        at: waiting.success && today.success && entries.success ? serverNow().toISOString() : null,
    };
};

// A failed refresh keeps what was on screen (per source) instead of emptying the board while staff act on it.
// The waiting list and today's appointments describe the same exam rooms, so they are kept or replaced together
// (mixing two moments could drop or double a patient who just went in); the other rooms' entries stand alone.
const mergeLoad = (prev, next) => {
    if (!prev) return next;
    const examFresh = next.parts.waiting && next.parts.today;
    return {
        ...next,
        waiting: examFresh ? next.waiting : prev.waiting,
        today: examFresh ? next.today : prev.today,
        entries: next.parts.entries ? next.entries : prev.entries,
        at: next.ok ? next.at : prev.at,
    };
};

// Only a patient still waiting (not called, not in the room) of a doctor room can move; one already examined
// (back from the X-ray) stays with the doctor who examined them (the backend refuses it)
const canMove = (row) => row.kind === "exam" && row.state === "waiting" && !row.examined;

const ReceptionQueue = () => {
    const { state: navState } = useLocation();
    const [kind, setKind] = useState("all");
    // "" | "am" | "pm": a doctor working the whole day belongs to both
    const [session, setSession] = useState("");
    const [selected, setSelected] = useState(navState?.room ?? null);
    const [keyword, setKeyword] = useState("");
    const [data, setData] = useState(null);
    const [version, setVersion] = useState(0);
    const [dialog, setDialog] = useState(null);
    // The row whose priority is being changed
    const [priorityRow, setPriorityRow] = useState(null);
    const [tick, setTick] = useState(0);
    const { doctors } = useDoctorsOnDuty(version * 1000 + tick);
    const requestId = useRef(0);
    // An action of this receptionist is running: blocks a second click and keeps the refresh from flagging the row as changed
    const acting = useRef(false);

    usePageTitle(TEXT.DOC_TITLE);

    useEffect(() => {
        let active = true;
        const load = () => {
            const id = ++requestId.current;
            // A slow answer never overwrites a newer one
            loadQueue().then((next) => active && id === requestId.current && setData((prev) => mergeLoad(prev, next)));
        };
        load();
        const timer = setInterval(() => {
            load();
            setTick((n) => n + 1);
        }, REFRESH_MS);
        return () => {
            active = false;
            clearInterval(timer);
        };
    }, [version]);

    const reload = useCallback(() => setVersion((v) => v + 1), []);

    const waiting = data?.waiting ?? [];
    const serving = (data?.today ?? []).filter((a) => a.status === "IN_SERVICE");
    // A doctor on approved leave today has no room; patients still assigned to them keep a room of their own (examRooms)
    const onDuty = doctors.filter((d) => d.status !== "OnLeave");
    const { examDoctors, surgeons } = splitDoctors(onDuty);
    const allRooms = [...examRooms(examDoctors, waiting, serving), ...otherRooms(data?.entries ?? [], surgeons)];
    const allRows = orderRows([...examRows(waiting, serving, data?.entries ?? []), ...entryRows(data?.entries ?? [])], allRooms);
    const roomOf = new Map(allRooms.map((r) => [r.key, r]));
    // A room worked by several doctors at once is one card with a column per chair (members = the doctors' rooms)
    const units = groupRooms(allRooms);
    const tabOf = (row) => roomOf.get(row.roomKey)?.tab;
    const isWaiting = (row) => row.state !== "serving";
    // Rooms with no known shift (imaging, minor surgery from the queue) are never hidden by the shift filter
    const inSession = (r) => !session || !r?.session || r.session === session || r.session === "day";
    const sessionRows = allRows.filter((r) => inSession(roomOf.get(r.roomKey)));

    // Counted as waiting: in line for a room (not served now, not away at imaging)
    const counts = Object.fromEntries([["all", sessionRows.filter(isWaitingRow).length], ...QUEUE_TABS.map((t) => [t, sessionRows.filter((r) => isWaitingRow(r) && tabOf(r) === t).length])]);
    const unitInSession = (u) => u.members.some(inSession);
    const groups = QUEUE_TABS.filter((t) => kind === "all" || t === kind)
        .map((t) => ({
            kind: t,
            rooms: units.filter((u) => u.tab === t && unitInSession(u)).map((u) => ({ ...u, waiting: u.members.reduce((sum, m) => sum + waitingCount(allRows, m.key), 0) })),
        }))
        .filter((g) => g.rooms.length);
    const shownRooms = groups.flatMap((g) => g.rooms);
    // selected may name the card or one of its doctors (a link, a search hit)
    const room = shownRooms.find((r) => r.key === selected || r.members.some((m) => m.key === selected)) ?? shownRooms[0];
    const roomRows = room ? allRows.filter((r) => room.members.some((m) => m.key === r.roomKey)) : [];

    const search = { ...EMPTY_QUEUE_FILTERS, keyword };
    const hit = (row) => Boolean(keyword.trim()) && isWaiting(row) && matchesQueue(row, search);
    const onSearch = (value) => {
        setKeyword(value);
        // The first patient found opens their room, whatever kind of room is filtered
        const first = value.trim() && allRows.find((r) => isWaiting(r) && matchesQueue(r, { ...EMPTY_QUEUE_FILTERS, keyword: value }));
        if (first) {
            setKind("all");
            // The patient's queue is opened even when the shift filter would hide it
            if (!inSession(roomOf.get(first.roomKey))) setSession("");
            setSelected(first.roomKey);
        }
    };

    // The board refreshes every 20 s: a move about a patient who has meanwhile gone in, been called, left or been moved
    // elsewhere is no longer offered (the dialog stops showing and the receptionist is told)
    const openRow = dialog?.rows?.length === 1 ? dialog.rows[0] : null;
    const liveOpen = openRow && allRows.find((r) => r.key === openRow.key);
    const stale = Boolean(openRow && !dialog.busy && (!liveOpen || !canMove(liveOpen) || liveOpen.roomKey !== openRow.roomKey));
    const staleName = stale ? openRow.patientName : null;
    useEffect(() => {
        if (staleName) toast.info(TEXT.STALE(staleName));
    }, [staleName]);

    // "?appointment=" from the appointment grid: open the room that holds the patient's row
    const { highlightId } = useAppointmentLink(allRows, {
        idOf: (row) => row.appointmentId,
        reveal: (row) => {
            setKind("all");
            setSelected(row.roomKey);
        },
    });

    // Only rooms working now, of the kind the patients' services need (the backend refuses any other)
    const targetsFor = (fromKey, rows = []) =>
        allRooms
            .filter((r) => r.tab === roomOf.get(fromKey)?.tab && r.key !== fromKey && r.active && fitsRoomTypes(r.roomTypes, ...rows.map((row) => row.requiredRoomType)))
            .map((r) => ({ ...r, waiting: waitingCount(allRows, r.key) }));

    // Rows still movable in that room now (not the ones seen when the dialog opened)
    // Moving all of an ended room takes everyone still waiting there; moving one takes that patient only if still in that room
    const liveRows = (rows, fromKey) => {
        const keys = new Set(rows.map((r) => r.key));
        return allRows.filter((r) => canMove(r) && r.roomKey === fromKey && (rows.length > 1 || keys.has(r.key)));
    };

    const moveRows = async (picked, fromKey, { target, reason }) => {
        if (acting.current) return;
        acting.current = true;
        // While the move runs, a refresh that moves the patient must not hide the dialog as stale
        setDialog((d) => d && { ...d, busy: true });
        try {
            const rows = liveRows(picked, fromKey);
            if (!rows.length) {
                toast.info(TEXT.MOVE_NOTHING);
                setDialog(null);
                reload();
                return;
            }
            const failures = [];
            for (const row of rows) {
                const result = await reassignDoctor(row.appointmentId, target.doctorId, reason);
                if (!result.success) failures.push(`${row.patientName}: ${result.message}`);
            }
            const label = [target.name, target.staff].filter(Boolean).join(" · ");
            report({ success: !failures.length, message: TEXT.MOVE_PARTIAL(rows.length - failures.length, rows.length, failures.join("; ")) }, TEXT.MOVED(label));
            setDialog(null);
            reload();
        } finally {
            acting.current = false;
        }
    };

    // The priority dialog closes when the patient was called or left meanwhile
    const livePriority = priorityRow && allRows.find((r) => r.key === priorityRow.key);
    const priorityStale = Boolean(priorityRow && !priorityRow.busy && (!livePriority || !canChangePriority(livePriority)));
    const priorityStaleName = priorityStale ? priorityRow.patientName : null;
    useEffect(() => {
        if (priorityStaleName) toast.info(TEXT.PRIORITY_STALE(priorityStaleName));
    }, [priorityStaleName]);

    const savePriority = async (row, { priority, reason }) => {
        if (acting.current) return;
        acting.current = true;
        setPriorityRow((r) => r && { ...r, busy: true });
        try {
            const result = await changeQueuePriority(row.entryId, priority, reason);
            const label = TEXT.PRIORITY_LEVELS.find((l) => l.value === priority)?.label ?? "";
            report(result, TEXT.PRIORITY_SAVED(row.number, label));
            if (result.success) setPriorityRow(null);
            else setPriorityRow((r) => r && { ...r, busy: false });
            reload();
        } finally {
            acting.current = false;
        }
    };

    const bookedLater = (r) => r.ended && (data?.today ?? []).some((a) => a.doctorId === r.doctorId && ["PENDING", "CONFIRMED"].includes(a.status));

    const body = () => {
        if (!data) return <p className="px-6 py-10 text-center text-body-sm text-muted">{TEXT.LOADING}</p>;
        if (!room) return <p className="rounded-xl border border-dashed border-border-strong bg-canvas px-6 py-10 text-center text-body-sm text-muted">{data.ok ? TEXT.NO_ROOMS : TEXT.LOAD_ERROR_EMPTY}</p>;
        return (
            <div className="grid items-start gap-5 lg:grid-cols-[20rem_minmax(0,1fr)] xl:grid-cols-[22.5rem_minmax(0,1fr)]">
                <QueueRoomList groups={groups} selected={room.key} onSelect={setSelected} />
                <QueueRoomDetail
                    room={room}
                    rows={roomRows}
                    hit={hit}
                    highlightId={highlightId}
                    canMove={canMove}
                    onMove={(row) => setDialog({ rows: [row], from: row.roomKey })}
                    onMoveAll={(rows, chair = room, reason = TEXT.MOVE_REASON_ENDED(chair.staff)) => setDialog({ rows, from: chair.key, reason })}
                    canPriority={canChangePriority}
                    onPriority={(row) => setPriorityRow(row)}
                    bookedLater={bookedLater}
                    footer={data.at && <p className="border-t border-border px-5.5 py-2.5 text-caption text-muted">{TEXT.UPDATED_AT(clockOf(data.at), REFRESH_MS / 1000)}</p>}
                />
            </div>
        );
    };

    return (
        <div className="app-content min-h-full space-y-4.5">
            <div className="flex flex-col gap-3.5">
                <div>
                    <h1 className="page-title">{TEXT.TITLE}</h1>
                    <p className="page-description">{TEXT.DESCRIPTION}</p>
                </div>
                <div className="flex flex-wrap items-center justify-between gap-3">
                    <QueueKindFilter counts={counts} value={kind} onChange={setKind} />
                    <div className="flex w-full flex-wrap gap-2.5 sm:w-auto">
                        <label htmlFor="q-session" className="sr-only">
                            {TEXT.SESSION_LABEL}
                        </label>
                        <select id="q-session" className="input w-full sm:w-40" value={session} onChange={(e) => setSession(e.target.value)}>
                            <option value="">{TEXT.SESSION_ALL}</option>
                            <option value="am">{TEXT.SESSION.am}</option>
                            <option value="pm">{TEXT.SESSION.pm}</option>
                        </select>
                        <div className="w-full sm:w-80">
                            <label htmlFor="q-search" className="sr-only">
                                {TEXT.PATIENT}
                            </label>
                            <input id="q-search" type="search" className="input" placeholder={TEXT.SEARCH_PLACEHOLDER} value={keyword} onChange={(e) => onSearch(e.target.value)} />
                        </div>
                    </div>
                </div>
            </div>

            {data && !data.ok && (
                <div role="alert" className="alert alert-danger flex flex-wrap items-center gap-3">
                    <span className="flex-1">{TEXT.LOAD_ERROR}</span>
                    <button type="button" className="btn btn-secondary h-9" onClick={reload}>
                        {TEXT.RETRY}
                    </button>
                </div>
            )}

            {body()}

            {priorityRow && !priorityStale && (
                <QueuePriorityDialog row={priorityRow} onClose={() => setPriorityRow(null)} onSubmit={(choice) => savePriority(priorityRow, choice)} />
            )}

            {dialog && !stale && (
                <QueueMoveDialog
                    rows={dialog.rows}
                    targets={targetsFor(dialog.from, liveRows(dialog.rows, dialog.from))}
                    defaultReason={dialog.reason}
                    onClose={() => setDialog(null)}
                    onSubmit={(choice) => moveRows(dialog.rows, dialog.from, choice)}
                />
            )}
        </div>
    );
};

export default ReceptionQueue;
