import { test } from "@playwright/test";
import { ACCOUNTS, login } from "./helpers/ui";
import { api, authHeaders } from "./helpers/simulator";
import { sqlValue } from "./helpers/db";
import { PLANS, bookSession, checkInPage, collect, createRun, expect, money, rowByCode } from "./helpers/payment";

// Kịch bản PTIM01-06 (oze-clinic-be/docs/Kich_ban_test_kieu_thu_theo_dich_vu.md): mỗi kiểu thu (trả sau, đặt cọc,
// trả theo đợt) một buổi không chụp và một buổi bác sĩ chỉ định Panorama. Lễ tân check-in (thu trước khi kiểu thu bắt
// buộc), bác sĩ bắt đầu khám rồi chỉ định chụp. Chụp luôn trả sau: vào hàng chờ chụp ngay, tiền vào hóa đơn lượt khám.
// Dữ liệu được trả về như cũ sau mỗi trường hợp.

const PANORAMA_PRICE = 200000;
const CASES = [
    { id: "PTIM01", kind: "after", xray: false, title: "trả sau, không chụp" },
    { id: "PTIM02", kind: "after", xray: true, title: "trả sau, chỉ định chụp Panorama" },
    { id: "PTIM03", kind: "deposit", xray: false, title: "đặt cọc, không chụp" },
    { id: "PTIM04", kind: "deposit", xray: true, title: "đặt cọc, chỉ định chụp Panorama" },
    { id: "PTIM05", kind: "staged", xray: false, title: "trả theo đợt, không chụp" },
    { id: "PTIM06", kind: "staged", xray: true, title: "trả theo đợt, chỉ định chụp Panorama" },
];

test.describe.configure({ mode: "serial", timeout: 180_000 });

const data = createRun({ patients: Object.values(PLANS).map((p) => p.patientId) });
test.beforeEach(() => data.prepare());
test.afterEach(() => data.cleanUp());

const status = (appointmentId) => sqlValue(`SELECT Status FROM Appointments WHERE Id = ${appointmentId}`);
const confirmedPaid = (invoiceWhere) =>
    Number(sqlValue(`SELECT ISNULL(SUM(p.Amount), 0) FROM Payments p JOIN Invoices i ON i.Id = p.InvoiceId WHERE p.PaymentStatus = 'CONFIRMED' AND ${invoiceWhere}`));

for (const c of CASES) {
    test(`${c.id} ${c.title}`, async ({ page, request }) => {
        const plan = PLANS[c.kind];
        const appointmentId = bookSession(plan.patientId, plan.stageId);
        const planId = Number(sqlValue(`SELECT TreatmentPlanId FROM TreatmentPlanStages WHERE Id = ${plan.stageId}`));

        // Lễ tân check-in; thu trước khi kiểu thu bắt buộc
        await login(page, ACCOUNTS.receptionist);
        await checkInPage(page, plan.code);
        await page.locator(`[data-row-action="checkin-${appointmentId}"]`).click();
        if (plan.collect) {
            await expect(page.getByText(new RegExp(`^Buổi điều trị của ${plan.name} cần thu tiền trước`)).first()).toBeVisible();
            expect(status(appointmentId), "chưa thu thì chưa check-in").toBe("CONFIRMED");
            await collect(page, plan.patientId, plan.collect.line, plan.collect.amount);
        } else {
            await expect(page.getByText(new RegExp(`^Đã check-in ${plan.name}`)).first()).toBeVisible();
        }
        expect(status(appointmentId)).toBe("CHECKED_IN");
        await checkInPage(page, plan.code);
        await expect(rowByCode(page, plan.code).filter({ hasText: "Đã check-in" })).toHaveCount(1);

        // Bác sĩ bắt đầu khám
        const doctor = await authHeaders(request, ACCOUNTS.doctor);
        const started = await api(request, "POST", `/api/appointments/${appointmentId}/start-examination`, doctor);
        expect(started.status, started.body?.message).toBe(200);
        const examinationId = started.body.data.examinationId ?? started.body.data.id;

        if (c.xray) {
            const ordered = await api(request, "POST", `/api/examinations/${examinationId}/imaging-requests`, doctor, {
                imagingType: "Panoramic",
                targetArea: "Toàn hàm",
                clinicalIndication: "Playwright PTIM",
            });
            expect(ordered.status, ordered.body?.message).toBe(200);
            const requestId = ordered.body.data.id;

            // Chụp trả sau: vào hàng chờ của KTV ngay, không chờ thanh toán
            expect(sqlValue(`SELECT RequestStatus FROM ImagingRequests WHERE Id = ${requestId}`)).toBe("Pending");
            const technician = await authHeaders(request, ACCOUNTS.technician);
            const queue = await api(request, "GET", "/api/imaging-requests/queue", technician);
            expect(queue.body.data.map((row) => row.id), "chỉ định có trong hàng chờ chụp").toContain(requestId);

            // Tiền chụp vào hóa đơn lượt khám của buổi, chưa thu
            const charged = Number(sqlValue(`SELECT ISNULL(SUM(ii.Amount), 0) FROM InvoiceItems ii JOIN Invoices i ON i.Id = ii.InvoiceId WHERE i.AppointmentId = ${appointmentId} AND ii.ImagingRequestId = ${requestId}`));
            expect(charged).toBe(PANORAMA_PRICE);
            expect(confirmedPaid(`i.AppointmentId = ${appointmentId}`)).toBe(0);

            // Màn Thu tiền hiện khoản chụp
            await page.goto(`/reception/payments/${plan.patientId}`);
            await expect(page.locator("tr").filter({ hasText: /Pano/ }).filter({ hasText: money(PANORAMA_PRICE) }).first()).toBeVisible();
        } else {
            expect(Number(sqlValue(`SELECT COUNT(*) FROM ImagingRequests WHERE ExaminationId = ${examinationId}`))).toBe(0);
            expect(Number(sqlValue(`SELECT COUNT(*) FROM Invoices WHERE AppointmentId = ${appointmentId}`)), "không có hóa đơn lượt khám").toBe(0);
        }

        // Tiền đã thu trước (cọc / đợt) nằm ở kế hoạch, tách khỏi tiền chụp
        const planPaid = confirmedPaid(`i.TreatmentPlanId = ${planId} AND p.Id > ${data.maxPayment()}`);
        expect(planPaid).toBe(plan.collect?.amount ?? 0);
    });
}
