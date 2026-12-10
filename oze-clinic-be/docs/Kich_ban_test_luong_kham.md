# Kịch bản test luồng khám (EFIT01–EFIT10)

File test: `oze-clinic-fe/tests/exam-flow.spec.js` (Playwright, chạy với BE, FE và DB thật).

```powershell
npx playwright test tests/exam-flow.spec.js
```

## 1. Luồng nghiệp vụ được test

Bác sĩ gọi bệnh nhân → vắng mặt thì báo vắng và gọi lại → bắt đầu khám (lịch hẹn `IN_SERVICE`, hàng chờ `IN_PROGRESS`)
→ ghi triệu chứng, tình trạng răng → chỉ định chụp X-quang (ghi tiền chụp theo loại chụp) → KTV chụp, tải kết quả, gửi
bác sĩ → bệnh nhân quay lại hàng chờ khám với ưu tiên cao → bác sĩ duyệt phim, ghi nhận xét → chẩn đoán xác định ICD-10
→ tư vấn dịch vụ, bác sĩ tích những dịch vụ bệnh nhân đồng ý → lễ tân chỉ thấy dịch vụ được đồng ý → điều trị (dịch vụ
trả sau làm ngay; đặt cọc / theo đợt thì trả trước) → ghi thủ thuật, không nhập giá → kê đơn thuốc → hẹn ngày tái khám
(chỉ chọn ngày) → kết thúc lượt khám → lễ tân xếp giờ tái khám, lịch ở trạng thái chờ xác nhận, lễ tân xác nhận.

## 2. Quyết định nghiệp vụ áp dụng

| Điểm | Cách hệ thống làm |
|---|---|
| Bệnh nhân đồng ý dịch vụ | Bác sĩ tích từng dịch vụ khi lưu kế hoạch. Dịch vụ không được tích chuyển `Cancelled`, ghi chú "Bệnh nhân không đồng ý làm dịch vụ này", không tính vào tổng kế hoạch và không hiện ở quầy |
| Trả tiền trước khi điều trị | Theo cấu hình dịch vụ: trả sau làm ngay; đặt cọc / trả theo đợt thì ra quầy trả trước rồi vào lại hàng chờ |
| Thủ thuật điều trị | Chỉ ghi tên, đơn vị, số lượng; không còn đơn giá / thành tiền (cột `UnitPrice`, `Amount` đã bỏ). Ngày điều trị ghi khi hoàn thành buổi (`ActualDate`) |
| Quay lại sau khi chụp | Ưu tiên cao (`High` = 1); bệnh nhân đang khẩn cấp giữ khẩn cấp |
| Nhận xét kết quả chụp | Bác sĩ ghi khi duyệt, lưu ở `ImagingResults.DoctorNotes` |
| Hẹn tái khám | Bác sĩ chọn ngày ở bước Kê đơn thuốc. Lễ tân xếp giờ; lịch luôn `PENDING`, bệnh nhân nhận thông báo "Lịch tái khám đang chờ xác nhận"; chỉ lễ tân xác nhận |

## 3. Kịch bản và kết quả

Một bệnh nhân vãng lai mới của BS. Trần Minh Khoa, chạy tuần tự. Ngày giả lập 29/11/2026.

| ID | Kịch bản | Kiểm tra | Kết quả |
|---|---|---|---|
| EFIT01 | Gọi vào khám, báo vắng mặt, gọi lại, bắt đầu khám | Hàng chờ `CALLED` → `WAITING` (SkipCount 1) → `IN_PROGRESS`; lịch hẹn `IN_SERVICE` | Đạt |
| EFIT02 | Chỉ định chụp Panorama trên phiếu chỉ định | Yêu cầu `Pending`; hóa đơn lượt khám có phí khám và 200.000 đ tiền chụp; có dòng hàng chờ chụp | Đạt |
| EFIT03 | KTV tiếp nhận, tải ảnh thủ công, đối chiếu, gửi bác sĩ | Lịch hẹn `CHECKED_IN`, ưu tiên 1; hàng chờ khám `WAITING`, ưu tiên 1 | Đạt |
| EFIT04 | Bác sĩ duyệt kết quả kèm nhận xét | Ảnh `Reviewed`, `DoctorNotes` đúng; trang hiện nhận xét | Đạt |
| EFIT05 | Gọi lại, thêm chẩn đoán K05.1 | `ClinicalDiagnoses` có K05.1 | Đạt |
| EFIT06 | Kế hoạch 2 dịch vụ (viêm lợi 500.000 đ, nhổ răng khôn 1.500.000 đ), bệnh nhân chỉ đồng ý viêm lợi | Kế hoạch `Approved`; buổi nhổ răng khôn `Cancelled` kèm ghi chú; tổng 500.000 đ; màn thu tiền chỉ có buổi viêm lợi | Đạt |
| EFIT07 | Thực hiện buổi viêm lợi hôm nay, thêm thủ thuật, hoàn thành | Không phải ra quầy (trả sau); hộp thủ thuật không có Đơn giá / Thành tiền; buổi `Completed`, `ActualDate` = ngày khám; thủ thuật lưu tên, đơn vị, số lượng | Đạt |
| EFIT08 | Kê đơn Chlorhexidine, lưu đơn, chọn ngày tái khám 01/12 | Đơn `Draft` có 1 thuốc; `FollowUpDate` = 2026-12-01, chưa có lịch hẹn | Đạt |
| EFIT09 | Kết thúc lượt khám | Hộp xác nhận hiện ngày tái khám; lịch hẹn `COMPLETED`; đơn `Finalized` | Đạt |
| EFIT10 | Lễ tân xếp giờ tái khám rồi xác nhận | Lịch mới `PENDING`, sau xác nhận `CONFIRMED` | Đạt |

Lần chạy cuối: 10/10 đạt, khoảng 1,5 phút.

## 4. Lỗi tìm ra khi chạy

| Lỗi | Sửa |
|---|---|
| Không gọi được bệnh nhân: "No free slot is available in this room". Phòng bị tính đầy vì các lượt khám bỏ dở từ ngày trước (19, 26, 27/11) vẫn ở `IN_PROGRESS` | `RoomRepository.CountOccupiedAsync` / `CountOccupiedByRoomIdsAsync` chỉ đếm dòng hàng chờ của hôm nay |
| Màn Điều trị luôn ghi "Buổi điều trị phải được thanh toán trước khi làm", kể cả dịch vụ trả sau | Đổi câu: dịch vụ trả sau làm được ngay; đặt cọc / theo đợt thì ra quầy trả trước |

## 5. Dữ liệu test

Trước khi chạy, test ghi lại Id lớn nhất của các bảng và tạm chuyển bệnh nhân mẫu đang "Đã gọi" ở phòng BS. Khoa về
"Đang chờ". Sau khi chạy, test xoá mọi dòng mới (bệnh nhân, lịch hẹn, hàng chờ, hóa đơn, chỉ định chụp, kết quả chụp,
kế hoạch, thủ thuật, đơn thuốc, thông báo), xoá thư mục ảnh tải lên trong `OZE/App_Data/imaging`, và trả trạng thái
"Đã gọi" cho bệnh nhân mẫu.
