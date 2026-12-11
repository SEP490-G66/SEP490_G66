import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { test } from "@playwright/test";
import { ACCOUNTS, expectMessage, goToExamStep, login, openXrayForm } from "./helpers/ui";
import { api, authHeaders } from "./helpers/simulator";
import { sql, sqlValue } from "./helpers/db";
import { createRun, expect } from "./helpers/payment";

// Kịch bản EFIT01-10 (oze-clinic-be/docs/Kich_ban_test_luong_kham.md): một bệnh nhân vãng lai mới của BS. Trần Minh Khoa
// đi hết luồng khám: gọi vào (vắng mặt rồi gọi lại), chỉ định chụp Panorama, KTV chụp và gửi kết quả, bệnh nhân quay
// lại hàng chờ với ưu tiên cao, bác sĩ duyệt phim kèm nhận xét, chẩn đoán ICD-10, đề xuất 2 dịch vụ và bệnh nhân chỉ
// đồng ý 1, điều trị ghi thủ thuật không có giá, kê đơn, hẹn ngày tái khám, lễ tân xếp lịch tái khám chờ xác nhận.
// Các bước nối tiếp nhau nên chạy tuần tự. Dữ liệu và ảnh tải lên được xoá sau khi chạy.

const HERE = path.dirname(fileURLToPath(import.meta.url));
const PANO = path.join(HERE, "..", "src", "assets", "mock", "xray", "pano_full_adult_01.png");
const IMAGING_ROOT = path.join(HERE, "..", "..", "oze-clinic-be", "OZE", "App_Data", "imaging");
const NOTE = "Sâu ngà răng 36, chưa tổn thương tủy. Viêm lợi vùng răng hàm dưới.";
const SECOND_SERVICE = "Nhổ răng khôn";

test.describe.configure({ mode: "serial", timeout: 180_000 });

const run = { patient: "", patientId: 0, appointmentId: 0, examinationId: 0, requestId: 0, planId: 0, stages: [], followUpDate: "" };
const data = createRun({ patients: [0] });
let maxImaging = 0;
let maxNotification = 0;
// Bệnh nhân mẫu đang "Đã gọi" ở phòng BS. Khoa: tạm trả về "Đang chờ" để gọi được bệnh nhân của test
let calledEntries = [];
// Thủ thuật của test trong danh mục (danh mục do quản lý phòng khám nhập, bác sĩ chỉ chọn trong đó)
const PROCEDURE = `Lấy cao răng test ${`${Date.now()}`.slice(-5)}`;
let procedureId = 0;
// Danh mục thủ thuật là danh sách JSON trong SystemConfigurations: giữ bản gốc để trả lại sau khi chạy
const PROCEDURE_KEY = "Catalog.Procedures";
let proceduresBefore = null;
// sqlcmd on Windows cannot take a double quote in its query: JSON text goes in with "~" for each quote
const sqlJson = (json) => `REPLACE(N'${json.replaceAll("'", "''").replaceAll('"', "~")}', N'~', NCHAR(34))`;

test.beforeAll(async ({ request }) => {
    data.prepare();
    maxImaging = Number(sqlValue("SELECT ISNULL(MAX(Id), 0) FROM ImagingRequests"));
    maxNotification = Number(sqlValue("SELECT ISNULL(MAX(Id), 0) FROM Notifications"));
    // BS. Khoa examines one patient at a time: no open examination left by another test
    const open = sqlValue(
        "SELECT COUNT(*) FROM Appointments a JOIN StaffProfiles s ON s.Id = a.DoctorId WHERE s.FullName LIKE N'%Khoa%' AND a.Status = 'IN_SERVICE'",
    );
    expect(Number(open), "BS. Khoa không có bệnh nhân đang khám").toBe(0);
    calledEntries = sql(
        "SELECT q.Id FROM QueueEntries q JOIN Appointments a ON a.Id = q.AppointmentId JOIN StaffProfiles s ON s.Id = a.DoctorId WHERE s.FullName LIKE N'%Minh Khoa%' AND q.Status = 'CALLED'",
    ).map(([id]) => id);
    if (calledEntries.length) sql(`UPDATE QueueEntries SET Status = 'WAITING' WHERE Id IN (${calledEntries.join(",")})`);
    proceduresBefore = sqlValue(`SELECT ConfigValue FROM SystemConfigurations WHERE ConfigKey = '${PROCEDURE_KEY}'`);
    procedureId = Number(sqlValue(`SELECT ISNULL(MAX(CAST(JSON_VALUE(value, '$.id') AS int)), 0) + 1 FROM OPENJSON((SELECT ConfigValue FROM SystemConfigurations WHERE ConfigKey = '${PROCEDURE_KEY}'))`));
    const item = JSON.stringify({ id: procedureId, name: PROCEDURE, unit: "Hàm", isActive: true });
    sql(`UPDATE SystemConfigurations SET ConfigValue = JSON_MODIFY(ConfigValue, 'append $', JSON_QUERY(${sqlJson(item)})) WHERE ConfigKey = '${PROCEDURE_KEY}'`);

    const desk = await authHeaders(request, ACCOUNTS.receptionist);
    const onDuty = await api(request, "GET", "/api/schedules/doctors-on-duty", desk);
    const doctor = onDuty.body.data.find((item) => item.doctorName.includes("Khoa"));
    expect(doctor, "BS. Khoa có ca hôm nay").toBeTruthy();
    const stamp = `${Date.now()}`.slice(-8);
    run.patient = `Bệnh nhân Luồng ${stamp.slice(-4)}`;
    const walkIn = await api(request, "POST", "/api/appointments/walk-in", desk, {
        fullName: run.patient,
        phoneNumber: `09${stamp}`,
        gender: "Male",
        doctorId: doctor.doctorId,
        note: "Đau răng hàm dưới",
    });
    expect(walkIn.status, walkIn.body?.message).toBe(200);
    run.appointmentId = walkIn.body.data.id;
    run.patientId = walkIn.body.data.patientId;
});

test.afterAll(() => {
    const files = sql(`SELECT FilePath FROM ImagingResults WHERE ImagingRequestId > ${maxImaging}`).map(([file]) => file);
    sql(`DELETE FROM Notifications WHERE Id > ${maxNotification}`);
    sql(`DELETE FROM TreatmentStageProcedures WHERE TreatmentPlanStageId IN (SELECT s.Id FROM TreatmentPlanStages s JOIN TreatmentPlans p ON p.Id = s.TreatmentPlanId WHERE p.PatientId = ${run.patientId || 0})`);
    sql(`DELETE FROM TreatmentPlanStages WHERE TreatmentPlanId IN (SELECT Id FROM TreatmentPlans WHERE PatientId = ${run.patientId || 0})`);
    sql(`DELETE FROM TreatmentPlans WHERE PatientId = ${run.patientId || 0}`);
    sql(`UPDATE Examinations SET FollowUpAppointmentId = NULL WHERE PatientId = ${run.patientId || 0}`);
    sql(`DELETE FROM PrescriptionItems WHERE PrescriptionId IN (SELECT p.Id FROM Prescriptions p JOIN Examinations e ON e.Id = p.ExaminationId WHERE e.PatientId = ${run.patientId || 0})`);
    data.cleanUp();
    if (proceduresBefore != null) sql(`UPDATE SystemConfigurations SET ConfigValue = ${sqlJson(proceduresBefore)} WHERE ConfigKey = '${PROCEDURE_KEY}'`);
    if (calledEntries.length) sql(`UPDATE QueueEntries SET Status = 'CALLED' WHERE Id IN (${calledEntries.join(",")})`);
    // Ảnh tải lên trong lúc test
    for (const file of files) {
        const folder = path.join(IMAGING_ROOT, path.dirname(file));
        if (fs.existsSync(folder)) fs.rmSync(folder, { recursive: true, force: true });
    }
});

// "Hàng chờ" của bác sĩ, lọc theo tên bệnh nhân của test
const openQueue = async (page) => {
    await page.goto("/doctor/queue");
    await page.locator("#doctor-queue-search").fill(run.patient);
    const row = page.locator("tbody tr").filter({ hasText: run.patient });
    await expect(row).toHaveCount(1);
    return row;
};

// Mở lượt khám của bệnh nhân: gọi vào rồi bắt đầu khám, bỏ qua bước đã làm
const startExamination = async (page) => {
    const row = await openQueue(page);
    const open = row.getByRole("button", { name: "Mở lượt khám" });
    const begin = row.getByRole("button", { name: "Bắt đầu khám" });
    const call = row.getByRole("button", { name: "Gọi vào khám" });
    await expect(open.or(begin).or(call).first()).toBeVisible();
    if (await open.isVisible()) return open.click();
    if (await call.isVisible()) await call.click();
    await begin.click();
    await page.waitForURL(/\/doctor\/examination/);
};
const appointment = (column) => sqlValue(`SELECT ${column} FROM Appointments WHERE Id = ${run.appointmentId}`);
const imagingQueue = (column) =>
    sqlValue(`SELECT TOP 1 ${column} FROM QueueEntries WHERE AppointmentId = ${run.appointmentId} AND QueueType = 'Imaging' ORDER BY Id DESC`);
const examQueue = (column) =>
    sqlValue(`SELECT TOP 1 ${column} FROM QueueEntries WHERE AppointmentId = ${run.appointmentId} AND QueueType = 'Examination' ORDER BY Id DESC`);

test("EFIT01 Bệnh nhân vắng mặt khi gọi, bác sĩ gọi lại và bắt đầu khám", async ({ page }) => {
    await login(page, ACCOUNTS.doctor);
    const row = await openQueue(page);
    await row.getByRole("button", { name: "Gọi vào khám" }).click();
    await expect(row.getByRole("button", { name: "Vắng mặt" })).toBeVisible();
    expect(examQueue("Status")).toBe("CALLED");

    await row.getByRole("button", { name: "Vắng mặt" }).click();
    await page.getByRole("dialog", { name: "Báo vắng mặt" }).getByRole("button", { name: "Báo vắng mặt" }).click();
    await expect(row.getByText("Đã báo vắng 1 lần")).toBeVisible();
    expect(examQueue("Status")).toBe("WAITING");
    expect(examQueue("SkipCount")).toBe("1");

    await startExamination(page);
    expect(appointment("Status")).toBe("IN_SERVICE");
    expect(examQueue("Status")).toBe("IN_PROGRESS");
    run.examinationId = Number(sqlValue(`SELECT Id FROM Examinations WHERE AppointmentId = ${run.appointmentId}`));
    expect(run.examinationId).toBeGreaterThan(0);
});

test("EFIT02 Chỉ định chụp Panorama: ghi tiền chụp, bệnh nhân sang hàng chờ chụp", async ({ page }) => {
    await login(page, ACCOUNTS.doctor);
    await startExamination(page);
    await goToExamStep(page);
    const form = await openXrayForm(page);
    await form.getByRole("checkbox", { name: /^Panorama/ }).check();
    await form.getByLabel("Yêu cầu chụp").fill("Đánh giá răng 36");
    const sent = page.waitForResponse((r) => /\/imaging-requests$/.test(r.url()) && r.request().method() === "POST");
    await form.getByRole("button", { name: "Gửi chỉ định" }).click();
    expect((await sent).ok()).toBeTruthy();
    await expect(form).toBeHidden();

    run.requestId = Number(sqlValue(`SELECT MAX(Id) FROM ImagingRequests WHERE ExaminationId = ${run.examinationId}`));
    expect(sqlValue(`SELECT RequestStatus FROM ImagingRequests WHERE Id = ${run.requestId}`)).toBe("Pending");
    const charge = (where) =>
        Number(sqlValue(`SELECT ISNULL(SUM(ii.Amount), 0) FROM InvoiceItems ii JOIN Invoices i ON i.Id = ii.InvoiceId WHERE i.AppointmentId = ${run.appointmentId} AND ${where}`));
    expect(charge(`ii.ImagingRequestId = ${run.requestId}`), "tiền chụp Panorama").toBe(200000);
    expect(charge("ii.ImagingRequestId IS NULL"), "phí khám").toBeGreaterThan(0);
    expect(imagingQueue("Status")).toBe("WAITING");
    expect(imagingQueue("Priority"), "chụp lần đầu: ưu tiên cao").toBe("1");
    // Lịch hẹn vẫn "Đang khám" trong lúc đi chụp; hàng chờ khám hiện "Chờ chụp"
    expect(appointment("Status")).toBe("IN_SERVICE");
    expect(examQueue("Status")).toBe("WAITING");
    await expect(await openQueue(page)).toContainText("Chờ chụp");
});

// KTV mở phiếu chụp của bệnh nhân, tải ảnh thủ công, đối chiếu và gửi bác sĩ
const captureAndSend = async (page, label = "Panorama") => {
    await login(page, ACCOUNTS.technician);
    // Hàng chờ chụp chia trang: lật tới trang có bệnh nhân của test
    await page.goto("/technician/imaging-requests");
    const queue = page.getByRole("region", { name: "Hàng chờ chụp" });
    const patient = queue.getByRole("button", { name: new RegExp(run.patient) });
    // Đợi danh sách tải xong (nút "«" hiện trước khi có bệnh nhân) rồi mới tìm, kẻo lật qua trang 1
    await expect(queue.getByRole("listitem").first()).toBeVisible();
    for (let pageNo = 0; pageNo < 10 && !(await patient.isVisible()); pageNo++) {
        await queue.getByRole("button", { name: "Trang sau" }).click();
        await page.waitForTimeout(300);
    }
    await patient.click();
    await expect(page.getByText(`IR-${run.requestId} · ${label}`).first()).toBeVisible();

    // Tiếp nhận → Nhập vào máy chụp → Tải ảnh thủ công → Đối chiếu → Kho ảnh → Gửi bác sĩ
    await page.getByLabel("Đã tiếp nhận và xác minh danh tính bệnh nhân.").check();
    await page.getByRole("button", { name: "Tiếp nhận", exact: true }).click();
    await page.getByRole("button", { name: "Đã chụp xong, tải kết quả" }).click();
    await page.getByRole("button", { name: "Tải ảnh thủ công" }).click();
    await page.locator('input[type="file"]').setInputFiles(PANO);
    await page.getByRole("button", { name: "Tải lên", exact: true }).click();
    // Đối chiếu: KTV gõ lại từng thông tin đọc được trên nguồn ảnh, trùng với phiếu OZE
    const rows = page.locator("tbody tr").filter({ has: page.getByRole("textbox") });
    await expect(rows.first()).toBeVisible();
    for (const row of await rows.all()) {
        await row.getByRole("textbox").fill((await row.locator("td").nth(1).innerText()).trim());
    }
    await page.locator("#manual-source").fill("Máy Panorama phòng X-quang");
    await page.locator("#manual-evidence").fill("Đã đối chiếu trên phần mềm máy chụp");
    await page.getByLabel("Đã xác minh đúng bệnh nhân, đúng chỉ định của bác sĩ và chất lượng hình ảnh.").check();
    await page.getByRole("button", { name: /Liên kết/ }).click();
    const done = page.waitForResponse((r) => new RegExp(`/api/imaging-requests/${run.requestId}/complete$`).test(r.url()));
    await page.getByRole("button", { name: "Gửi bác sĩ" }).click();
    const confirm = page.getByRole("dialog");
    if (await confirm.isVisible().catch(() => false)) await confirm.getByRole("button").last().click();
    const response = await done;
    expect(response.ok(), await response.text()).toBeTruthy();
    await expectMessage(page, `Đã gửi kết quả IR-${run.requestId} cho bác sĩ chỉ định.`);
};

// Có kết quả chụp: bệnh nhân về hàng chờ khám với ưu tiên cao, lịch hẹn vẫn "Đang khám"
const expectBackInExamQueue = async (page) => {
    expect(appointment("Status")).toBe("IN_SERVICE");
    expect(appointment("Priority"), "ưu tiên cao (High), không phải khẩn cấp").toBe("1");
    expect(examQueue("Status")).toBe("WAITING");
    expect(examQueue("Priority")).toBe("1");
    expect(imagingQueue("Status")).toBe("COMPLETED");
    await login(page, ACCOUNTS.doctor);
    await expect(await openQueue(page)).toContainText("Đã có kết quả chụp");
};

test("EFIT03 KTV chụp và gửi kết quả: bệnh nhân quay lại hàng chờ khám với ưu tiên cao", async ({ page }) => {
    await captureAndSend(page);
    await expectBackInExamQueue(page);
});

test("EFIT03A Bác sĩ yêu cầu chụp lại: miễn phí, lên đầu hàng chờ chụp, lịch hẹn vẫn Đang khám", async ({ page }) => {
    await login(page, ACCOUNTS.doctor);
    await page.goto("/doctor/imaging-reviews");
    const list = page.getByRole("region", { name: "Danh sách kết quả chụp" });
    await list.getByPlaceholder(/Tìm/).first().fill(run.patient);
    await list.getByRole("listitem").first().getByRole("button").first().click();
    await page.getByRole("button", { name: "Yêu cầu chụp lại" }).first().click();
    const dialog = page.getByRole("dialog", { name: "Yêu cầu chụp lại" });
    await dialog.getByLabel(/^Lý do/).fill("Ảnh bị mờ vùng răng 36");
    const sent = page.waitForResponse((r) => new RegExp(`/imaging-requests/${run.requestId}/retake$`).test(r.url()));
    await dialog.getByRole("button", { name: "Gửi yêu cầu chụp lại" }).click();
    const response = await sent;
    expect(response.ok(), await response.text()).toBeTruthy();

    const original = run.requestId;
    run.requestId = Number(sqlValue(`SELECT MAX(Id) FROM ImagingRequests WHERE RetakeOfRequestId = ${original}`));
    expect(run.requestId, "có phiếu chụp lại gắn với phiếu cũ").toBeGreaterThan(original);
    expect(
        Number(sqlValue(`SELECT COUNT(*) FROM InvoiceItems WHERE ImagingRequestId = ${run.requestId}`)),
        "chụp lại không thu thêm tiền",
    ).toBe(0);
    expect(imagingQueue("Status")).toBe("WAITING");
    expect(imagingQueue("Priority"), "chụp lại: lên đầu hàng chờ chụp").toBe("2");
    expect(appointment("Status")).toBe("IN_SERVICE");
    expect(examQueue("Status")).toBe("WAITING");
    const row = await openQueue(page);
    await expect(row).toContainText("Chờ chụp");
    await expect(row).toContainText("Chụp lại");
});

test("EFIT03B KTV chụp lại và gửi kết quả: bệnh nhân lại về hàng chờ khám với ưu tiên cao", async ({ page }) => {
    // Phiếu chụp lại đứng đầu hàng chờ chụp của KTV, có nhãn "Chụp lại"
    await login(page, ACCOUNTS.technician);
    await page.goto("/technician/imaging-requests");
    const first = page.getByRole("region", { name: "Hàng chờ chụp" }).getByRole("listitem").first().getByRole("button");
    await expect(first).toContainText(run.patient);
    await first.click();
    await expect(page.getByText(`IR-${run.requestId}`).first()).toBeVisible();
    await expect(page.getByText("Chụp lại").first()).toBeVisible();
    await captureAndSend(page);
    await expectBackInExamQueue(page);
});

test("EFIT04 Bác sĩ duyệt kết quả chụp và ghi nhận xét", async ({ page }) => {
    await login(page, ACCOUNTS.doctor);
    await page.goto("/doctor/imaging-reviews");
    const list = page.getByRole("region", { name: "Danh sách kết quả chụp" });
    await list.getByPlaceholder(/Tìm/).first().fill(run.patient);
    await list.getByRole("listitem").first().getByRole("button").first().click();
    await page.getByRole("button", { name: "Duyệt kết quả" }).first().click();
    const dialog = page.getByRole("dialog", { name: "Duyệt kết quả chụp" });
    await dialog.getByLabel("Nhận xét kết quả chụp").fill(NOTE);
    await dialog.getByRole("button", { name: "Duyệt kết quả" }).click();
    await expectMessage(page, `Đã duyệt kết quả IR-${run.requestId}.`);
    await expect(page.getByText(NOTE)).toBeVisible();

    expect(sqlValue(`SELECT DISTINCT ReviewStatus FROM ImagingResults WHERE ImagingRequestId = ${run.requestId}`)).toBe("Reviewed");
    expect(sqlValue(`SELECT DISTINCT DoctorNotes FROM ImagingResults WHERE ImagingRequestId = ${run.requestId}`)).toBe(NOTE);
});

test("EFIT05 Gọi bệnh nhân vào lại, ghi chẩn đoán xác định ICD-10", async ({ page }) => {
    await login(page, ACCOUNTS.doctor);
    await startExamination(page);
    await goToExamStep(page);
    const diagnoses = page.getByRole("region", { name: "Chẩn đoán xác định", exact: true });
    await diagnoses.getByRole("button", { name: "+ Thêm chẩn đoán" }).click();
    const dialog = page.getByRole("dialog", { name: "Thêm chẩn đoán" });
    await dialog.getByLabel(/^Mã ICD-10/).fill("K05.1");
    await dialog.getByRole("button", { name: "Thêm chẩn đoán" }).click();
    await expectMessage(page, "Đã thêm chẩn đoán K05.1.");
    const saved = page.waitForResponse((r) => /\/diagnoses/.test(r.url()) && r.request().method() === "POST");
    await page.getByRole("button", { name: "Lưu nháp" }).first().click();
    expect((await saved).ok()).toBeTruthy();
    expect(sqlValue(`SELECT DiagnosisCode FROM ClinicalDiagnoses WHERE ExaminationId = ${run.examinationId}`)).toBe("K05.1");
});

test("EFIT06 Đề xuất 2 dịch vụ, bệnh nhân chỉ đồng ý 1: dịch vụ còn lại bị huỷ và không tính tiền", async ({ page, request }) => {
    const doctor = await authHeaders(request, ACCOUNTS.doctor);
    const today = sqlValue("SELECT CONVERT(varchar(10), AppointmentDate, 23) FROM Appointments WHERE Id = " + run.appointmentId);
    const gum = { serviceId: 13, stageName: "Điều trị viêm lợi", description: "Loại: Điều trị viêm lợi (viêm nướu)", estimatedCost: 500000, scheduledDate: today };
    const wisdom = { serviceId: 4, stageName: SECOND_SERVICE, description: "", estimatedCost: 1500000, scheduledDate: today };
    const created = await api(request, "POST", `/api/examinations/${run.examinationId}/treatment-plans`, doctor, {
        planName: "Kế hoạch điều trị · Playwright EFIT",
        stages: [gum, wisdom],
    });
    expect(created.status, created.body?.message).toBe(200);
    run.planId = created.body.data.id ?? created.body.data.treatmentPlanId;

    await login(page, ACCOUNTS.doctor);
    await startExamination(page);
    await page.getByRole("link", { name: "Lập kế hoạch điều trị", exact: true }).click();
    await page.getByRole("button", { name: "Lưu kế hoạch điều trị" }).click();
    const consent = page.getByRole("dialog", { name: "Bệnh nhân đồng ý làm dịch vụ nào?" });
    await expect(consent.getByRole("checkbox")).toHaveCount(2);
    await consent.getByRole("checkbox").nth(1).uncheck();
    await expect(consent.getByText("500.000 ₫").last()).toBeVisible();
    await consent.getByRole("button", { name: "Lưu kế hoạch điều trị" }).click();
    await expectMessage(page, "Đã lưu kế hoạch điều trị.");

    run.stages = sql(`SELECT Id, StageStatus, ISNULL(Notes, '') FROM TreatmentPlanStages WHERE TreatmentPlanId = ${run.planId} ORDER BY StageNumber`);
    expect(sqlValue(`SELECT Status FROM TreatmentPlans WHERE Id = ${run.planId}`)).toBe("Approved");
    expect(run.stages[0][1]).toBe("Scheduled");
    expect(run.stages[1][1]).toBe("Cancelled");
    expect(run.stages[1][2]).toBe("Bệnh nhân không đồng ý làm dịch vụ này");
    expect(Number(sqlValue(`SELECT EstimatedTotalCost FROM TreatmentPlans WHERE Id = ${run.planId}`))).toBe(500000);

    // Lễ tân chỉ thấy dịch vụ bệnh nhân đồng ý
    const desk = await authHeaders(request, ACCOUNTS.receptionist);
    const pos = await api(request, "GET", `/api/cashier/patients/${run.patientId}/account`, desk);
    expect(pos.status, pos.body?.message).toBe(200);
    const plan = pos.body.data.plans.find((item) => item.id === run.planId);
    expect(plan.planPrice).toBe(500000);
    expect(plan.periods.map((period) => period.name)).toEqual(["Điều trị viêm lợi"]);
});

test("EFIT07 Điều trị dịch vụ trả sau ngay: ghi thủ thuật không có giá, kết quả ghi ngày điều trị", async ({ page }) => {
    await login(page, ACCOUNTS.doctor);
    await startExamination(page);
    await page.getByRole("link", { name: "Điều trị", exact: true }).click();
    // Viêm lợi là dịch vụ trả sau: làm luôn, không phải ra quầy
    const doneToday = page.waitForResponse((r) => /\/do-today$/.test(r.url()));
    await page.getByRole("button", { name: "Thực hiện buổi này hôm nay" }).click();
    expect((await (await doneToday).json()).data.awaitingPayment).toBe(false);

    await page.getByRole("button", { name: "Thêm thủ thuật" }).click();
    const dialog = page.getByRole("dialog", { name: "Thêm thủ thuật" });
    await expect(dialog.getByText("Đơn giá")).toHaveCount(0);
    await expect(dialog.getByText("Thành tiền")).toHaveCount(0);
    // Gõ tên ngoài danh mục thì không lưu được
    await dialog.getByLabel(/^Thủ thuật/).fill("Thủ thuật gõ tay");
    await dialog.getByRole("button", { name: "Thêm thủ thuật" }).click();
    await expect(dialog.getByText("Chọn thủ thuật trong danh mục của phòng khám.")).toBeVisible();
    await dialog.getByLabel(/^Thủ thuật/).fill(PROCEDURE);
    await expect(dialog.getByLabel("Đơn vị tính"), "đơn vị lấy theo danh mục").toHaveValue("Hàm");
    await dialog.getByLabel(/^Số lượng/).fill("2");
    await dialog.getByRole("button", { name: "Thêm thủ thuật" }).click();
    const table = page.getByRole("region", { name: "Thủ thuật đã thực hiện" });
    await expect(table.getByText(PROCEDURE)).toBeVisible();
    await expect(table.getByText("Đơn giá")).toHaveCount(0);

    await page.getByRole("button", { name: "Hoàn thành buổi điều trị" }).click();
    await expectMessage(page, /Đã hoàn thành buổi điều trị/);

    const stageId = run.stages[0][0];
    const [status, actualDate, actualCost] = sql(
        `SELECT StageStatus, CONVERT(varchar(10), ActualDate, 23), ISNULL(CAST(ActualCost AS varchar), 'NULL') FROM TreatmentPlanStages WHERE Id = ${stageId}`,
    )[0];
    expect(status).toBe("Completed");
    expect(actualDate).toBe(sqlValue(`SELECT CONVERT(varchar(10), AppointmentDate, 23) FROM Appointments WHERE Id = ${run.appointmentId}`));
    expect(actualCost, "chi phí không lấy từ thủ thuật").not.toBe("0.00");
    expect(sql(`SELECT Name, Unit, Quantity, ProcedureCatalogItemId FROM TreatmentStageProcedures WHERE TreatmentPlanStageId = ${stageId}`)).toEqual([
        [PROCEDURE, "Hàm", "2", String(procedureId)],
    ]);
});

test("EFIT08 Kê đơn thuốc và hẹn ngày tái khám (chỉ chọn ngày)", async ({ page }) => {
    await login(page, ACCOUNTS.doctor);
    await startExamination(page);
    await page.getByRole("link", { name: "Kê đơn thuốc", exact: true }).click();

    await page.getByRole("button", { name: "+ Thêm thuốc" }).or(page.getByRole("button", { name: "Thêm thuốc" })).first().click();
    const drug = page.getByRole("dialog", { name: "Thêm thuốc" });
    await drug.getByLabel(/^Tên thuốc/).fill("Chlorhexidine");
    await drug.getByLabel("Hàm lượng").fill("0,12%");
    await drug.getByLabel(/^Số lượng/).fill("1");
    await drug.getByLabel("Số lần dùng").fill("Ngày 2 lần");
    await drug.getByLabel("Thời gian dùng").fill("7 ngày");
    await drug.getByLabel("Hướng dẫn").fill("Súc miệng 15 ml trong 30 giây sau khi đánh răng");
    await drug.getByRole("button", { name: "Thêm thuốc" }).click();
    await expect(drug).toBeHidden();
    await expect(page.getByText("Chlorhexidine").first()).toBeVisible();
    await page.getByRole("button", { name: "Lưu đơn thuốc" }).click();
    await expect.poll(() => sqlValue(`SELECT Status FROM Prescriptions WHERE ExaminationId = ${run.examinationId}`)).toBe("Draft");
    expect(sql(`SELECT MedicationName, Frequency, Duration FROM PrescriptionItems i JOIN Prescriptions p ON p.Id = i.PrescriptionId WHERE p.ExaminationId = ${run.examinationId}`)).toEqual([
        ["Chlorhexidine", "Ngày 2 lần", "7 ngày"],
    ]);

    await page.getByRole("radio", { name: /01\/12/ }).check();
    await expectMessage(page, "Đã hẹn ngày tái khám.");
    run.followUpDate = sqlValue(`SELECT CONVERT(varchar(10), FollowUpDate, 23) FROM Examinations WHERE Id = ${run.examinationId}`);
    expect(run.followUpDate).toBe("2026-12-01");
    expect(sqlValue(`SELECT ISNULL(CAST(FollowUpAppointmentId AS varchar), 'NULL') FROM Examinations WHERE Id = ${run.examinationId}`), "chưa có giờ").toBe("NULL");
});

test("EFIT09 Kết thúc lượt khám", async ({ page }) => {
    await login(page, ACCOUNTS.doctor);
    await startExamination(page);
    await page.getByRole("button", { name: "Kết thúc lượt khám" }).first().click();
    const dialog = page.getByRole("dialog", { name: "Kết thúc lượt khám" });
    await expect(dialog.getByText("Ngày hẹn tái khám:")).toBeVisible();
    await dialog.getByRole("button", { name: "Kết thúc lượt khám" }).click();
    await expect(dialog).toBeHidden();
    expect(appointment("Status")).toBe("COMPLETED");
    expect(sqlValue(`SELECT Status FROM Prescriptions WHERE ExaminationId = ${run.examinationId}`)).toBe("Finalized");
});

test("EFIT10 Lễ tân xếp giờ tái khám: lịch chờ xác nhận, chỉ lễ tân xác nhận", async ({ request }) => {
    const desk = await authHeaders(request, ACCOUNTS.receptionist);
    const slots = await api(request, "GET", `/api/appointments/available-slots?date=${run.followUpDate}`, desk);
    expect(slots.status, slots.body?.message).toBe(200);
    const [slot] = slots.body.data;
    expect(slot, "còn giờ trống ngày tái khám").toBeTruthy();
    const booked = await api(request, "POST", `/api/examinations/${run.examinationId}/follow-up/schedule`, desk, {
        date: run.followUpDate,
        slotStart: slot.slotStart,
        doctorId: slot.doctorId,
    });
    expect(booked.status, booked.body?.message).toBe(200);
    const followUpId = booked.body.data.id;
    expect(sqlValue(`SELECT Status FROM Appointments WHERE Id = ${followUpId}`), "chưa được xác nhận").toBe("PENDING");

    const confirmed = await api(request, "POST", `/api/appointments/${followUpId}/confirm`, desk);
    expect(confirmed.status, confirmed.body?.message).toBe(200);
    expect(sqlValue(`SELECT Status FROM Appointments WHERE Id = ${followUpId}`)).toBe("CONFIRMED");
});
