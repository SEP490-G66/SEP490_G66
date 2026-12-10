# Kịch bản test Playwright: kiểu thu theo dịch vụ (PTIT)

File test: `oze-clinic-fe/tests/payment-timing.spec.js`. Chạy trên hệ thống thật: BE `http://localhost:5080` với dữ liệu mẫu, FE Vite `http://localhost:5173`, đồng hồ giả lập **29/11/2026 09:00**.

Quy tắc được kiểm (mục 9 của `Test_case_thu_phi_truoc_va_dat_lich_nguoi_than.md`):

| Kiểu thu | Dịch vụ mẫu dùng trong test | Hệ thống chặn |
|---|---|---|
| Trả sau | DV001 khám, Panorama, DV003 điều trị tủy | Không chặn; phí vẫn ghi vào hóa đơn lượt khám |
| Đặt cọc 30% | DV004 nhổ răng khôn (kế hoạch 7, buổi 11, 1.500.000 đ → cọc 450.000 đ) | Buổi đầu chờ ở quầy đến khi đủ cọc |
| Trả theo giai đoạn | DV005 Implant (kế hoạch 2, buổi 5, 8.000.000 đ) | Buổi chờ ở quầy đến khi trả đủ tiền buổi đó |

## Tài khoản

| Vai trò | Tài khoản (mật khẩu mặc định của seed) |
|---|---|
| Quản lý phòng khám (trang dịch vụ) | `lan.tt@oze.vn` |
| Lễ tân | `mai.lt@oze.vn` |
| Bác sĩ (BS. Trần Minh Khoa) | `khoa.tm@oze.vn` |
| Kỹ thuật viên X-quang | `bao.pq@oze.vn` |

## Dữ liệu chuẩn bị (trước khi chạy, tự động trong `beforeAll`)

- Ba lịch hôm nay 09:00 với BS. Khoa, trạng thái CONFIRMED, gắn buổi điều trị: kế hoạch 7 buổi 11 (cọc), kế hoạch 2 buổi 5 (Implant), kế hoạch 3 buổi 7 (trả sau).
- Đợt Implant 1 (buổi 4) đang *InProgress* trong seed → tạm đánh dấu *Completed* để buổi 5 là buổi kế tiếp.
- Lịch khám thường dùng: lịch 475 (bệnh nhân 120, CONFIRMED, 09:00, BS. Khoa).
- `afterAll` xoá toàn bộ dữ liệu test (lịch, hóa đơn, phiếu thu, ca khám, chỉ định chụp, bệnh nhân vãng lai), trả lịch 475 về CONFIRMED và buổi 4 về *InProgress*.

## Kịch bản

| ID | Vai trò | Bước | Kết quả mong đợi |
|---|---|---|---|
| PTIT01 | Quản lý | Mở sửa dịch vụ DV005 Trồng răng Implant | Khối **Kiểu thu tiền** chọn **Trả theo giai đoạn**; không có ô tỷ lệ cọc |
| PTIT02 | Quản lý | Mở sửa loại dịch vụ Răng sứ Katana (DV012) | Chọn **Đặt cọc**, tỷ lệ 30%, hiện "Tiền cọc: 750.000 ₫". Chuyển sang **Trả theo giai đoạn** thì ô tỷ lệ ẩn (không lưu) |
| PTIT03 | Lễ tân | Màn Check-in: tìm lịch khám thường 475 | Chỉ có nút **Check-in**, không có "Thu phí khám" |
| PTIT04 | Lễ tân | Bấm Check-in lịch 475 | Thông báo đã check-in kèm số thứ tự; dòng chuyển "Đã check-in" |
| PTIT05 | Lễ tân | Mở Thu tiền của bệnh nhân lịch 475 | Có khoản lượt khám **150.000 đ** chưa thu (phí khám luôn được ghi nhận) |
| PTIT06 | Lễ tân | Danh sách Thanh toán | Bệnh nhân lịch 475 **không** ở "Cần thu ngay" (đang khám, thu sau) |
| PTIT07 | Bác sĩ → KTV | Bác sĩ bắt đầu khám lịch 475, chỉ định Panorama; KTV mở hàng chờ chụp | Chỉ định hiện ngay trong hàng chờ của KTV (không chờ thanh toán) |
| PTIT08 | Lễ tân | Mở Thu tiền của bệnh nhân lịch 475 | Khoản lượt khám thành **350.000 đ** (phí khám + Panorama) |
| PTIT09 | Lễ tân | Check-in buổi điều trị tủy (trả sau) | Vào hàng chờ ngay, dòng "Đã check-in" |
| PTIT10 | Lễ tân | Check-in buổi đầu kế hoạch nhổ răng khôn (cọc) | Thông báo cần thu tiền trước, chuyển sang màn Thu tiền của bệnh nhân; dòng ở Check-in là **Chờ thu tiền** |
| PTIT11 | Lễ tân | Danh sách Thanh toán | Bệnh nhân ở "Cần thu ngay" với lý do **Tiền cọc**, số tiền **450.000 đ** |
| PTIT12 | Lễ tân | Thu cọc thiếu 200.000 đ (tiền mặt) | Phiếu thu lưu; lịch vẫn **Chờ thu tiền** |
| PTIT13 | Lễ tân | Thu nốt 250.000 đ | Hệ thống tự check-in: dòng **Đã check-in** |
| PTIT14 | Lễ tân | Check-in buổi Implant | **Chờ thu tiền**; "Cần thu ngay" lý do **Buổi điều trị**, **8.000.000 đ** |
| PTIT15 | Lễ tân | Thu đủ 8.000.000 đ cho buổi Implant | Tự check-in: dòng **Đã check-in** |
| PTIT16 | Lễ tân | Tiếp nhận vãng lai (khám tổng quát) | Thông báo "Đã tiếp nhận …" không nhắc thu phí; bệnh nhân có khoản 150.000 đ chưa thu |

## Kết quả chạy (10/12/2026)

Lệnh: `npx playwright test tests/payment-timing.spec.js` (trong `oze-clinic-fe`). Hai lần chạy liên tiếp: **8/8 test đạt** (16 kịch bản), khoảng 1,5 phút mỗi lần. Sau mỗi lần, dữ liệu test được xoá và lịch 475, các buổi 4/5/7/11, hóa đơn 26 trở về như trước.

| ID | Kết quả |
|---|---|
| PTIT01–02 | Đạt |
| PTIT03–06 | Đạt |
| PTIT07–08 | Đạt (KTV thấy "IR-… · Panorama" ở trang sau của hàng chờ chụp) |
| PTIT09 | Đạt |
| PTIT10–13 | Đạt |
| PTIT14–15 | Đạt |
| PTIT16 | Đạt (nút trong hộp thoại là "Tiếp nhận và check-in") |

Ghi chú khi chạy:

- **Lỗi đã sửa (PTIT01):** dịch vụ có loại nhưng mọi loại đều tắt (DV005 Implant, DV004 răng khôn) không hiện khối "Kiểu thu tiền" trong form sửa dịch vụ, vì form đếm cả loại đã tắt. Form giờ chỉ đếm loại đang bật (`ServiceFormPopup.jsx`).
- **Dữ liệu seed (PTIT15):** phiếu P20 (12.000.000 đ) của kế hoạch Implant không gắn với đợt nào. Khi đợt 1 được đánh dấu xong, màn Thu tiền coi đợt 1 còn nợ đủ 16.000.000 đ và tự chọn sẵn. Test chỉ thu đúng đợt 2.
- **BE local khựng 5–25 giây** khi trang tải nhiều request cùng lúc: mọi endpoint chờ, trong khi câu SQL vẫn nhanh và không có khoá hay rò rỉ kết nối. Gọi thẳng API thì không tái hiện. Nghi do log SQL ra console của BE chạy trong preview. Test chờ tối đa 40 giây cho mỗi lần kiểm tra.

# Kịch bản PTIM: 3 kiểu thu × có/không chụp X-quang

File test: `oze-clinic-fe/tests/payment-timing-imaging.spec.js`. Mỗi trường hợp là một buổi điều trị theo kế hoạch, hôm nay 09:00, BS. Trần Minh Khoa. Dữ liệu được trả về như cũ sau **mỗi** trường hợp, nên hai trường hợp cùng kiểu thu dùng chung một kế hoạch.

| Kiểu thu | Kế hoạch / buổi | Bệnh nhân | Tiền phải thu trước khi check-in |
|---|---|---|---|
| Trả sau | KH 3, buổi 7, điều trị tủy 500.000 đ | Trịnh Văn Khải (BN000151) | Không |
| Đặt cọc 30% | KH 7, buổi 11 (buổi đầu), nhổ răng khôn 1.500.000 đ | Bệnh nhân Test 3420 (BN900019) | Cọc 450.000 đ |
| Trả theo đợt | KH 2, buổi 5 (đợt 2), Implant 8.000.000 đ | Lê Hoàng Yến (BN000150) | Tiền đợt 8.000.000 đ |

Các bước chung: lễ tân check-in ở màn Check-in → (nếu phải thu trước) thu đủ ở màn Thu tiền → bác sĩ bắt đầu khám → (nếu có chụp) bác sĩ chỉ định Panorama → kiểm tra.

| ID | Kiểu thu | Chụp | Kết quả mong đợi |
|---|---|---|---|
| PTIM01 | Trả sau | Không | Check-in vào hàng chờ ngay (không qua quầy). Bắt đầu khám được. Không có chỉ định chụp, không có hóa đơn lượt khám nào cho buổi này |
| PTIM02 | Trả sau | Có | Như PTIM01; chỉ định Panorama vào hàng chờ chụp của KTV ngay (trạng thái chờ chụp). Hóa đơn lượt khám của buổi có dòng Panorama 200.000 đ, chưa thu; màn Thu tiền hiện khoản này |
| PTIM03 | Đặt cọc | Không | Check-in → chờ thu tiền. Thu đủ cọc 450.000 đ → tự check-in. Bắt đầu khám được. Không có chỉ định chụp, không có hóa đơn lượt khám |
| PTIM04 | Đặt cọc | Có | Như PTIM03; chỉ định Panorama vào hàng chờ chụp ngay (không phải trả trước), tiền chụp 200.000 đ vào hóa đơn lượt khám, tách khỏi tiền cọc |
| PTIM05 | Trả theo đợt | Không | Check-in → chờ thu tiền. Thu đủ 8.000.000 đ → tự check-in. Bắt đầu khám được. Không có chỉ định chụp, không có hóa đơn lượt khám |
| PTIM06 | Trả theo đợt | Có | Như PTIM05; chỉ định Panorama vào hàng chờ chụp ngay, tiền chụp 200.000 đ vào hóa đơn lượt khám, tách khỏi tiền đợt |

## Kết quả chạy PTIM (10/12/2026)

Lệnh: `npx playwright test tests/payment-timing-imaging.spec.js`. Chạy 2 lần: **6/6 đạt** mỗi lần, khoảng 1,2 phút. Lần thứ hai chạy chung với `payment-timing.spec.js`: **14/14 đạt**.

| ID | Kiểu thu | Chụp | Kết quả |
|---|---|---|---|
| PTIM01 | Trả sau | Không | Đạt: check-in vào hàng chờ ngay; không có chỉ định chụp, không có hóa đơn lượt khám |
| PTIM02 | Trả sau | Có | Đạt: Panorama ở trạng thái chờ chụp, có trong hàng chờ của KTV; hóa đơn lượt khám 200.000 đ chưa thu, hiện ở màn Thu tiền |
| PTIM03 | Đặt cọc | Không | Đạt: chờ thu tiền → thu cọc 450.000 đ → tự check-in; không có hóa đơn lượt khám |
| PTIM04 | Đặt cọc | Có | Đạt: như PTIM03; Panorama vào hàng chờ ngay, 200.000 đ ở hóa đơn lượt khám; tiền đã thu cho kế hoạch vẫn đúng 450.000 đ |
| PTIM05 | Trả theo đợt | Không | Đạt: chờ thu tiền → thu đợt 2 8.000.000 đ → tự check-in; không có hóa đơn lượt khám |
| PTIM06 | Trả theo đợt | Có | Đạt: như PTIM05; Panorama vào hàng chờ ngay, 200.000 đ ở hóa đơn lượt khám; tiền đã thu cho kế hoạch vẫn đúng 8.000.000 đ |

Trạng thái hàng chờ chụp của KTV được kiểm qua API `/api/imaging-requests/queue`; giao diện hàng chờ chụp đã được kiểm ở PTIT07.

# Cấu hình lại theo bảng thời điểm thanh toán (10/12/2026)

Không thêm kiểu thu mới: dùng 3 kiểu thu đã có, chỉ cấu hình lại từng dịch vụ (migration `ConfigureServicesByPaymentTable`, seeder `ServiceDepositPolicySeeder` cho DB mới). Ô "Thu khi nào" của dịch vụ ghi đúng cột "Thời điểm thanh toán" của bảng.

Luồng: khám xong, bác sĩ chốt dịch vụ và chi phí; phí khám, tiền chụp và dịch vụ trả sau thu một lần ở quầy. Dịch vụ cần đặt cọc / thu trước thì trả tiền trước khi làm buổi đó.

| Kiểu thu | Dịch vụ |
|---|---|
| Đặt cọc 30% trước buổi đầu | Niềng răng (mắc cài kim loại, sứ, khay trong, trẻ em), Implant (cả toàn hàm), bọc răng sứ (Katana, Cercon HT, Emax, Nacera, Emax Press, Lava Esthetic), dán sứ Veneer, cầu răng sứ, hàm tháo lắp, inlay/onlay/overlay |
| Trả theo giai đoạn (thu trước từng buổi) | Nhổ răng thường, trám, hàn, lấy cao răng, điều trị tủy, tẩy trắng, đính đá, điều trị viêm nha chu |
| Trả sau | Khám, mọi dịch vụ chụp, nhổ răng khôn, cắt lợi, điều trị viêm lợi, phục hồi tủy nhân tạo |

Thay đổi so với lần trước: Implant từ "theo giai đoạn" sang "đặt cọc"; răng khôn từ "đặt cọc" sang "trả sau"; nhổ thường, trám, hàn, lấy cao, tủy, tẩy trắng, đính đá, viêm nha chu từ "trả sau" sang "theo giai đoạn".

Dữ liệu test PTIT/PTIM đổi theo (tạm đổi dịch vụ / trạng thái buổi rồi trả lại sau test):

| Kiểu thu | Buổi dùng để test |
|---|---|
| Trả sau | KH 3, buổi 7, tạm đổi sang nhổ răng khôn (Trịnh Văn Khải, BN000151) |
| Đặt cọc | KH 7, buổi 11, tạm đổi sang bọc răng sứ 1.500.000 đ, cọc 450.000 đ (Bệnh nhân Test 3420, BN900019) |
| Theo giai đoạn | KH 22, buổi 43, trám răng 400.000 đ, tạm đặt về "đã lên lịch" (Huỳnh Ngọc Mai, BN000311) |

Kết quả: `payment-timing.spec.js` + `payment-timing-imaging.spec.js` **14/14 đạt**; DB trả về như trước sau khi chạy. PTIT01 nay kiểm Implant là "Đặt cọc" 30%. Ở PTIT14, "Cần thu ngay" của BN000311 là 800.000 đ vì bệnh nhân còn một lượt khám xong hôm nay chưa trả 400.000 đ.
