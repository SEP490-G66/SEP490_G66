import { test } from "@playwright/test";
import { ACCOUNTS, login } from "./helpers/ui";
import { api, authHeaders } from "./helpers/simulator";
import { sqlValue } from "./helpers/db";
import { PLANS, bookSession, checkInPage, collect, createRun, expect, money, paymentsRow, paymentsRows, rowByCode, rowOf } from "./helpers/payment";

// Kịch bản PTIT01-16 (oze-clinic-be/docs/Kich_ban_test_kieu_thu_theo_dich_vu.md): kiểu thu theo dịch vụ.
// Trả sau (khám, chụp, điều trị tủy) vào hàng chờ ngay và vẫn ghi phí; đặt cọc chặn buổi đầu đến khi đủ cọc;
// Implant chặn từng buổi đến khi trả đủ. Chạy với đồng hồ giả lập 29/11/2026 09:00, BS. Trần Minh Khoa.
// Dữ liệu tạo ra được xoá hết ở afterAll; lịch 475 và các buổi điều trị trở về như trước.

const MANAGER = { email: "lan.tt@oze.vn", password: ACCOUNTS.doctor.password };
const DOCTOR_ID = 3; // BS. Trần Minh Khoa
const EXAM = { appointmentId: 475, patientId: 120, code: "BN900030" }; // Võ Minh Quân, khám thường 09:00
const WALK_IN = { name: "Bệnh nhân Test PTIT", phone: `09${String(Date.now()).slice(-8)}` };

test.describe.configure({ mode: "serial", timeout: 180_000 });

const data = createRun({ patients: [EXAM.patientId, ...Object.values(PLANS).map((p) => p.patientId)], reset: [EXAM.appointmentId] });
const run = { appointments: {} };

test.beforeAll(() => {
    data.prepare();
    for (const [key, plan] of Object.entries(PLANS)) run.appointments[key] = bookSession(plan.patientId, plan.stageId);
});
test.afterAll(() => data.cleanUp());

test.describe("Quản lý: kiểu thu tiền của dịch vụ", () => {
    test.beforeEach(async ({ page }) => {
        await login(page, MANAGER);
        await page.goto("/admin/services");
    });

    test("PTIT01 Implant: đặt cọc 30%", async ({ page }) => {
        await page.locator("#service-search").fill("DV005");
        await page.getByRole("button", { name: "Chỉnh sửa DV005" }).click();
        const dialog = page.getByRole("dialog", { name: "Cập nhật dịch vụ" });
        await expect(dialog.getByText("Kiểu thu tiền", { exact: true })).toBeVisible();
        await expect(dialog.getByRole("radio", { name: /^Đặt cọc/ })).toBeChecked();
        await expect(dialog.getByLabel("Tỷ lệ cọc (%)")).toHaveValue("30");
    });

    test("PTIT02 Răng sứ Katana: đặt cọc 30%, đổi sang giai đoạn thì ẩn tỷ lệ", async ({ page }) => {
        await page.locator("#service-search").fill("DV012");
        await page.getByText("Bọc răng sứ", { exact: true }).first().click();
        await page.getByRole("button", { name: "Sửa Răng sứ Katana" }).click();
        const dialog = page.getByRole("dialog", { name: "Sửa loại dịch vụ" });
        await expect(dialog.getByRole("radio", { name: /^Đặt cọc/ })).toBeChecked();
        await expect(dialog.getByLabel("Tỷ lệ cọc (%)")).toHaveValue("30");
        await expect(dialog.getByText(money(750000))).toBeVisible();
        await dialog.getByRole("radio", { name: /^Trả theo giai đoạn/ }).check();
        await expect(dialog.getByLabel("Tỷ lệ cọc (%)")).toHaveCount(0);
        await dialog.getByRole("button", { name: "Huỷ" }).click(); // không lưu
    });
});

test.describe("Lễ tân, bác sĩ, KTV: thu theo dịch vụ", () => {
    test("PTIT03-06 khám thường: check-in vào hàng chờ ngay, phí khám vẫn được ghi", async ({ page }) => {
        await login(page, ACCOUNTS.receptionist);
        await checkInPage(page, EXAM.code);
        const row = rowOf(page, EXAM.appointmentId);
        await expect(row.locator(`[data-row-action="checkin-${EXAM.appointmentId}"]`)).toHaveText("Check-in"); // PTIT03
        await expect(page.getByRole("button", { name: /Thu phí khám/ })).toHaveCount(0);

        await row.locator(`[data-row-action="checkin-${EXAM.appointmentId}"]`).click(); // PTIT04
        await expect(page.getByText(/^Đã check-in Võ Minh Quân · số \d+/).first()).toBeVisible();
        await expect(page).toHaveURL(/\/reception\/check-in/);
        const state = sqlValue(`SELECT Status FROM Appointments WHERE Id = ${EXAM.appointmentId}`);
        expect(state).toBe("CHECKED_IN");

        await page.goto(`/reception/payments/${EXAM.patientId}`); // PTIT05
        await expect(page.locator("tr").filter({ hasText: "Khám tổng quát" }).filter({ hasText: money(150000) }).first()).toBeVisible();

        const listRows = await paymentsRows(page, EXAM.code); // PTIT06
        await expect(listRows.getByText("Cần thu ngay")).toHaveCount(0);
    });

    test("PTIT07-08 bác sĩ chỉ định Panorama: KTV thấy ngay, tiền chụp vào hóa đơn", async ({ page, request }) => {
        const doctor = await authHeaders(request, ACCOUNTS.doctor);
        const started = await api(request, "POST", `/api/appointments/${EXAM.appointmentId}/start-examination`, doctor);
        expect(started.status, started.body?.message).toBe(200);
        const examinationId = started.body.data.examinationId ?? started.body.data.id;
        const ordered = await api(request, "POST", `/api/examinations/${examinationId}/imaging-requests`, doctor, {
            imagingType: "Panoramic",
            targetArea: "Toàn hàm",
            clinicalIndication: "Playwright PTIT",
        });
        expect(ordered.status, ordered.body?.message).toBe(200);

        await login(page, ACCOUNTS.technician); // PTIT07
        await page.getByRole("link", { name: "Chụp chiếu", exact: true }).first().click();
        const queue = page.getByRole("region", { name: "Hàng chờ chụp" });
        const patient = queue.getByRole("button", { name: /Võ Minh Quân/ });
        await expect(queue.getByRole("button").first()).toBeVisible();
        // The queue shows a page at a time: look through the pages
        while (!(await patient.count()) && (await queue.getByRole("button", { name: "Trang sau" }).isEnabled())) {
            await queue.getByRole("button", { name: "Trang sau" }).click();
        }
        await expect(patient.first()).toBeVisible();
        await patient.first().click();
        await expect(page.getByText(`IR-${ordered.body.data.id} · Panorama`, { exact: true })).toBeVisible();
        const status = sqlValue(`SELECT RequestStatus FROM ImagingRequests WHERE Id = ${ordered.body.data.id}`);
        expect(status).toBe("Pending");

        await login(page, ACCOUNTS.receptionist); // PTIT08
        await page.goto(`/reception/payments/${EXAM.patientId}`);
        await expect(page.locator("tr").filter({ hasText: "Khám tổng quát" }).filter({ hasText: money(350000) }).first()).toBeVisible();
    });

    test("PTIT09 nhổ răng khôn (trả sau): vào hàng chờ ngay", async ({ page }) => {
        const id = run.appointments.after;
        await login(page, ACCOUNTS.receptionist);
        await checkInPage(page, PLANS.after.code);
        await page.locator(`[data-row-action="checkin-${id}"]`).click();
        await expect(page.getByText(/^Đã check-in Trịnh Văn Khải/).first()).toBeVisible();
        await expect(rowByCode(page, PLANS.after.code).filter({ hasText: "Đã check-in" })).toHaveCount(1);
    });

    test("PTIT10-13 bọc răng sứ (đặt cọc): chờ thu cọc, thu đủ thì tự check-in", async ({ page }) => {
        const id = run.appointments.deposit;
        const { patientId, code } = PLANS.deposit;
        await login(page, ACCOUNTS.receptionist);
        await checkInPage(page, code);
        await page.locator(`[data-row-action="checkin-${id}"]`).click(); // PTIT10
        await expect(page.getByText(/^Buổi điều trị của Bệnh nhân Test 3420 cần thu tiền trước/).first()).toBeVisible();
        await expect(page).toHaveURL(new RegExp(`/reception/payments/${patientId}`));
        await checkInPage(page, code);
        await expect(rowByCode(page, code).filter({ hasText: "Chờ thu tiền" })).toHaveCount(1);

        const listRow = await paymentsRow(page, code); // PTIT11
        await expect(listRow.getByText("Cần thu ngay")).toBeVisible();
        await expect(listRow).toContainText(`Tiền cọc · ${money(450000)}`);

        await collect(page, patientId, "Tiền cọc", 200000); // PTIT12
        expect(sqlValue(`SELECT Status FROM Appointments WHERE Id = ${id}`)).toBe("CONFIRMED");
        await checkInPage(page, code);
        await expect(rowByCode(page, code).filter({ hasText: "Chờ thu tiền" })).toHaveCount(1);

        await collect(page, patientId, "Tiền cọc", 250000); // PTIT13
        expect(sqlValue(`SELECT Status FROM Appointments WHERE Id = ${id}`)).toBe("CHECKED_IN");
        await checkInPage(page, code);
        await expect(rowByCode(page, code).filter({ hasText: "Đã check-in" })).toHaveCount(1);
    });

    test("PTIT14-15 trám răng (thu trước từng buổi): chờ thu tiền buổi, thu đủ thì tự check-in", async ({ page }) => {
        const id = run.appointments.staged;
        const { patientId, code } = PLANS.staged;
        await login(page, ACCOUNTS.receptionist);
        await checkInPage(page, code);
        await page.locator(`[data-row-action="checkin-${id}"]`).click(); // PTIT14
        await expect(page.getByText(new RegExp(`^Buổi điều trị của ${PLANS.staged.name} cần thu tiền trước`)).first()).toBeVisible();
        await checkInPage(page, code);
        await expect(rowByCode(page, code).filter({ hasText: "Chờ thu tiền" })).toHaveCount(1);
        const listRow = await paymentsRow(page, code);
        await expect(listRow.getByText("Cần thu ngay")).toBeVisible();
        // The patient also has a visit finished today with money left: both are in Cần thu ngay
        await expect(listRow).toContainText("Buổi điều trị");

        await collect(page, patientId, PLANS.staged.collect.line, PLANS.staged.collect.amount); // PTIT15
        expect(sqlValue(`SELECT Status FROM Appointments WHERE Id = ${id}`)).toBe("CHECKED_IN");
        await checkInPage(page, code);
        await expect(rowByCode(page, code).filter({ hasText: "Đã check-in" })).toHaveCount(1);
    });

    test("PTIT16 tiếp nhận vãng lai: không nhắc thu phí, phí khám được ghi", async ({ page }) => {
        await login(page, ACCOUNTS.receptionist);
        await page.goto("/reception/check-in");
        await page.getByRole("button", { name: "Tiếp nhận bệnh nhân" }).first().click();
        const dialog = page.getByRole("dialog", { name: "Tiếp nhận khách vãng lai" });
        await dialog.getByLabel("Số điện thoại", { exact: true }).first().fill(WALK_IN.phone);
        await dialog.getByLabel("Số điện thoại", { exact: true }).first().blur();
        await expect(dialog.getByText("Chưa có hồ sơ với số này, hệ thống sẽ tạo hồ sơ mới.")).toBeVisible();
        await dialog.getByLabel("Họ và tên", { exact: true }).first().fill(WALK_IN.name);
        const doctor = dialog.getByRole("combobox").filter({ has: page.locator("option", { hasText: "Trần Minh Khoa" }) });
        const value = await doctor.locator("option", { hasText: "Trần Minh Khoa" }).getAttribute("value");
        await doctor.selectOption(value ?? String(DOCTOR_ID));
        await dialog.getByRole("button", { name: "Tiếp nhận và check-in" }).click();
        const toast = page.getByText(new RegExp(`^Đã tiếp nhận ${WALK_IN.name}`)).first();
        await expect(toast).toBeVisible();
        await expect(toast).not.toContainText("phí");

        const patientId = Number(sqlValue(`SELECT Id FROM Patients WHERE PhoneNumber LIKE '%${WALK_IN.phone.slice(1)}'`));
        expect(sqlValue(`SELECT TOP 1 Status FROM Appointments WHERE PatientId = ${patientId} ORDER BY Id DESC`)).toBe("CHECKED_IN");
        await page.goto(`/reception/payments/${patientId}`);
        await expect(page.locator("tr").filter({ hasText: "Khám tổng quát" }).filter({ hasText: money(150000) }).first()).toBeVisible();
    });
});
