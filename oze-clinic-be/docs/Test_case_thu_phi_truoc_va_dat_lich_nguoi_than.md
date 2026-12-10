# Test case & scenario: thu phí trước, đặt lịch cho người thân, tự xác nhận lịch

Nhánh `fix/book-appointment-logic`, chạy ngày 09/12/2026 (giờ phòng khám giả lập: 29/11/2026 09:00).

## 1. Kết quả chạy lại

| Hạng mục | Lệnh | Kết quả |
|---|---|---|
| Build BE | `dotnet build OZE.sln` | 0 lỗi (34 cảnh báo cũ, không thuộc phần sửa) |
| Unit test BE | `dotnet test OZE.UnitTest` | **1494/1494 pass** (sau khi đổi sang trả trước mới check-in và thêm đóng ngày, mục 8) |
| Lint FE | `npm run lint` | Sạch |
| Build FE | `npm run build` | Thành công |

## 2. Quy tắc nghiệp vụ được kiểm

| Mã | Quy tắc |
|---|---|
| R1 | *(Thay ngày 10/12/2026)* Check-in (đặt trước hoặc vãng lai) → **CHECKED_IN và vào hàng chờ khám ngay**. Phí khám (DV001 = 150.000 đ) được ghi vào hóa đơn lượt khám lúc check-in, **thu sau buổi khám**. |
| R2 | Lễ tân luôn thấy khoản phải thu của bệnh nhân: phí khám mỗi lượt và tiền chụp mỗi lần bác sĩ chỉ định nằm chung hóa đơn lượt khám. Lượt khám đang diễn ra **không** vào "Cần thu ngay"; khám xong mới vào. |
| R3 | Buổi điều trị theo kiểu thu của dịch vụ (bảng ở mục 9): **trả sau** → check-in vào hàng chờ ngay; **đặt cọc** → buổi đầu của kế hoạch chờ ở quầy đến khi đủ cọc, các buổi sau trả sau; **trả theo giai đoạn** (Implant) → mỗi buổi chờ ở quầy đến khi trả đủ tiền buổi đó. Thu đủ thì hệ thống tự check-in, giữ mức ưu tiên. |
| R4 | *(Thay ngày 10/12/2026)* Bác sĩ chỉ định chụp → yêu cầu **Chờ chụp** ngay, vào hàng chờ chụp, KTV được báo. Tiền chụp vào hóa đơn lượt khám, thu sau. Chụp lại cùng chỉ định không tính thêm. |
| R5 | *(Bỏ ngày 10/12/2026)* Không còn trạng thái "Chờ thanh toán" cho chỉ định chụp. |
| R6 | Huỷ chỉ định: tiền chưa thu → bỏ dòng khỏi hóa đơn; đã thu → dòng giữ lại, lễ tân dùng luồng hoàn tiền (huỷ không bị chặn). |
| R7 | Người thân: hồ sơ riêng, bắt buộc họ tên, giới tính, ngày sinh, quan hệ; SĐT không bắt buộc; tối đa 10; không xoá được khi còn lịch chưa xong. |
| R8 | Đặt lịch từ tài khoản (SĐT đã xác thực), cho mình hoặc người thân → **CONFIRMED** ngay. |
| R9 | Khách không đăng nhập: SĐT thuộc tài khoản đã xác thực hoặc thuộc hồ sơ bệnh nhân → **CONFIRMED**; SĐT lạ hoặc tài khoản chưa xác thực → **PENDING**. Lịch vẫn nằm trên hồ sơ tạm, lễ tân gắn hồ sơ lúc check-in. |
| R10 | Bệnh nhân tự đổi lịch → vẫn **PENDING** (giữ như cũ). |
| R11 | **Chốt ngày** (cấu hình *Giờ chốt ngày* `Clinic.EndOfDayTime`, mặc định 21:00; ngày đã qua được xử lý bù): PENDING → huỷ; CONFIRMED không đến → **NO_SHOW**; buổi điều trị đến nhưng không trả cọc/tiền giai đoạn → huỷ, phiếu thu chưa có tiền bị huỷ; đã check-in (đã trả) chưa được khám → huỷ, rời hàng chờ, **lễ tân nhận thông báo để tự xử lý hoàn tiền**. Lịch bác sĩ đã bắt đầu khám không bị đụng. Bệnh nhân có tài khoản nhận thông báo trong app. |

## 3. Unit test mới / sửa

N = luồng bình thường, A = luồng lỗi/chặn.

### 3.1 Phí khám khi check-in — `Services/Appointments/ExamFeeCheckInTests.cs` (mới)

| ID | Test | Điều kiện | Kết quả mong đợi | Loại | Quy tắc |
|---|---|---|---|---|---|
| EF-01 | `CheckIn_ShouldOpenTheExamFee_AndWaitForPayment` | Lịch CONFIRMED hôm nay, phí khám 150.000 đ | CHECKED_IN; `awaitingPayment = true`, `awaitingPaymentFor = EXAM_FEE`; tạo hóa đơn 150.000 đ ghi chú phí khám; **không** vào hàng chờ khám | N | R1 |
| EF-02 | `CheckIn_ShouldEnterTheQueue_WhenTheExamIsFree` | Phí khám 0 đ | Không tạo hóa đơn; vào hàng chờ khám ngay | N | R3 |
| EF-03 | `CheckIn_ShouldEnterTheQueue_WhenTheExamFeeIsPaid` | Đã có hóa đơn phí khám đã thu đủ | Không tạo hóa đơn thứ hai; vào hàng chờ | N | R1 |

### 3.2 Chỉ định chụp chờ thanh toán — `Services/Imaging/ImagingPrepaymentTests.cs` (mới)

| ID | Test | Điều kiện | Kết quả mong đợi | Loại | Quy tắc |
|---|---|---|---|---|---|
| IP-01 | `CreateAsync_ShouldWaitForPayment_AndPutTheChargeOnTheVisit` | Dịch vụ chụp 300.000 đ, đang khám | Trạng thái `AwaitingPayment`; gọi thêm tiền chụp vào hóa đơn và báo bệnh nhân ra quầy; **không** vào hàng chờ chụp, **không** báo KTV; lịch về CHECKED_IN để bác sĩ khám người khác | N | R4 |
| IP-02 | `CancelAsync_ShouldTakeTheChargeOff_WhenNotPaidYet` | Yêu cầu đang `AwaitingPayment` | Trạng thái Cancelled; bỏ dòng tiền chụp | N | R6 |

### 3.3 Cần thu gấp ở màn thu ngân — `Services/Prepayment/UrgentPaymentTests.cs`

| ID | Test | Điều kiện | Kết quả mong đợi | Loại | Quy tắc |
|---|---|---|---|---|---|
| UP-01 (mới) | `UnpaidExamFee_OfAVisitCheckedIn_IsUrgent` | Lượt khám đang diễn ra, chưa có chụp, còn 150.000 đ | Cần thu gấp 150.000 đ, lý do `EXAM_FEE` | N | R1 |
| UP-02 (sửa) | `UnpaidImaging_InAVisitStillGoingOn_IsUrgent` | Lượt khám có chụp, còn 650.000 đ | Lý do `IMAGING` | N | R4 |

### 3.4 Người thân — `Services/Patients/DependentServiceTests.cs`

| ID | Test | Điều kiện | Kết quả mong đợi | Loại | Quy tắc |
|---|---|---|---|---|---|
| DP-01 (sửa) | `CreateAsync_ShouldSaveAProfileManagedByTheAccount_WithNoAccountOrContactOfItsOwn` | Đủ trường, quan hệ "child" | Hồ sơ thuộc tài khoản; mã `TAM-…`, hồ sơ tạm; quan hệ CHILD | N | R7 |
| DP-02 (mới) | `CreateAsync_ShouldKeepTheOptionalPhone` | SĐT `0912345678` | Lưu `+84912345678` | N | R7 |
| DP-03 (mới) | `CreateAsync_ShouldThrow_WhenTheRelationshipIsMissing` | Quan hệ rỗng | Lỗi "Vui lòng chọn quan hệ với người thân." | A | R7 |
| DP-04 (mới) | `CreateAsync_ShouldThrow_WhenTheAccountHasTenAlready` | Đã có 10 người thân | Lỗi "tối đa 10 người thân", không lưu | A | R7 |
| DP-05 | `DeleteAsync_ShouldRefuse_WhenTheProfileHasAnUnfinishedAppointment` | Người thân còn lịch chưa xong | Không xoá được | A | R7 |

### 3.5 Đặt lịch từ tài khoản — `BookingFlowTests.cs` / `BookAsPatientTests`

| ID | Test | Điều kiện | Kết quả mong đợi | Loại | Quy tắc |
|---|---|---|---|---|---|
| BP-01 (sửa) | `BookAsPatientAsync_ShouldCreateConfirmedAppointmentForPatient` | Tài khoản đã xác thực SĐT đặt cho mình | CONFIRMED | N | R8 |
| BP-02 (sửa) | `BookAsPatientAsync_ShouldBookForDependent_WhenTheAccountManagesIt` | Đặt cho người thân | Lịch đứng tên người thân, người tạo là chủ tài khoản, CONFIRMED | N | R8 |
| BP-03 (sửa) | `BookAsPatientAsync_ShouldBeConfirmed_WhenThePhoneIsVerified` | — | Lưu và trả về CONFIRMED | N | R8 |
| BP-04 (sửa) | `BookAsPatientAsync_ShouldSendConfirmedEmail` | Có email | Gửi email "đã xác nhận", không gửi email "đã nhận yêu cầu" | N | R8 |
| BP-05 (sửa) | `BookAsPatientAsync_ShouldTellTheDoctor_AndNotAskReceptionToCall` | — | Báo bác sĩ; không báo lễ tân gọi xác nhận | N | R8 |

### 3.6 Khách đặt lịch không đăng nhập — `BookingFlowTests.cs` / `BookAsGuestTests`

| ID | Test | Điều kiện | Kết quả mong đợi | Loại | Quy tắc |
|---|---|---|---|---|---|
| BG-01 | `BookAsGuestAsync_ShouldCreatePatientAndPendingAppointment` | SĐT lạ | PENDING, tạo hồ sơ mới | N | R9 |
| BG-02 (thay test chặn cũ) | `BookAsGuestAsync_ShouldConfirm_WhenPhoneHasVerifiedAccount` | SĐT thuộc tài khoản đã xác thực | CONFIRMED; vẫn là hồ sơ tạm; không báo lễ tân gọi | N | R9 |
| BG-03 (mới) | `BookAsGuestAsync_ShouldConfirm_WhenPhoneIsOnAPatientRecord` | SĐT có trong hồ sơ bệnh nhân | CONFIRMED; không gộp vào hồ sơ cũ | N | R9 |
| BG-04 (mới) | `BookAsGuestAsync_ShouldStayPending_WhenAccountPhoneNotVerified` | SĐT thuộc tài khoản chưa xác thực | PENDING | N | R9 |
| BG-05 (mới) | `BookAsGuestAsync_ShouldThrow_WhenAccountHolderHasOpenBooking` | Chủ tài khoản không đăng nhập, đặt đúng tên mình khi đang có lịch mở | Bị chặn "đang có lịch chưa hoàn tất", không tạo lịch | A | R9 |

### 3.7 Khi nào phí khám tính là đã trả — `Services/Prepayment/ExamFeeRulesTests.cs` (mới)

| ID | Test | Điều kiện | Kết quả mong đợi | Loại | Quy tắc |
|---|---|---|---|---|---|
| EFR-01 | `PartPaid_IsNotPaid` | Thu 100.000 / 150.000 | Chưa đủ → chưa vào hàng chờ | A | R1 |
| EFR-02 | `FullyPaid_IsPaid` | Thu đủ 150.000 | Đủ | N | R1 |
| EFR-03 | `ImagingLinesAdded_DoNotCountForTheExamFee` | Đã đủ phí khám, sau đó thêm dòng chụp | Phí khám vẫn tính là đã trả | N | R5 |
| EFR-04 | `PendingTransfer_IsNotPaid` | Chuyển khoản chưa xác nhận | Chưa đủ | A | R1 |
| EFR-05 | `LineOf_ShouldSkipATreatmentSession` | Lịch là buổi điều trị | Không có dòng phí khám | N | R3 |

## 4. Scenario kiểm thử tay (end-to-end)

Tài khoản test (mật khẩu mặc định của seed): lễ tân `mai.lt@oze.vn`, bác sĩ `khoa.tm@oze.vn`, KTV `quan.hm@oze.vn`, bệnh nhân `patient.test@oze.vn`.

Cột **Đã chạy**: ✅ = đã chạy ngày 09/12 (ghi rõ qua API hay giao diện), ⬜ = chưa chạy, cần kiểm khi review.

### 4.1 Phí khám trước khi vào hàng chờ

| ID | Tiền điều kiện | Các bước | Kết quả mong đợi | Đã chạy |
|---|---|---|---|---|
| SC-A1 | Lịch CONFIRMED hôm nay (không phải buổi điều trị) | Lễ tân → Check-in → bấm check-in | Toast "Đã check-in … Thu phí khám tại quầy, trả xong bệnh nhân mới vào hàng chờ khám."; bệnh nhân chưa có số thứ tự; màn Thu tiền có khoản 150.000 đ | ✅ API (lịch 621) |
| SC-A2 | Sau SC-A1 | Thu tiền → chọn khoản → Tiền mặt → xác nhận | Phiếu thu ghi nhận; hóa đơn PAID; bệnh nhân vào hàng chờ khám đúng bác sĩ | ✅ API (số 44) |
| SC-A3 | Như SC-A1 nhưng chọn mức **Ưu tiên** lúc check-in | Check-in → thu phí khám | Sau khi trả, số trong hàng chờ vẫn ở mức Ưu tiên | ✅ API (K3: số 45, ưu tiên 1) |
| SC-A4 | — | Tiếp nhận bệnh nhân vãng lai | Toast nhắc thu phí khám; chưa vào hàng chờ đến khi trả | ✅ API (K5: trả xong vào số 46) |
| SC-A5 | Lịch là buổi điều trị theo phác đồ | Check-in | Không tạo phí khám; nếu buổi chưa trả thì báo thu tiền buổi điều trị (như cũ) | ⬜ (có unit test luồng buổi điều trị) |
| SC-A6 | Lịch tái khám | Check-in | Phải trả phí khám như lịch thường | ⬜ |
| SC-A7 | Danh sách thanh toán | Mở Thu ngân → Danh sách thanh toán | Bệnh nhân chờ phí khám nằm trong nhóm cần thu gấp, nhãn "Phí khám" | ⬜ |
| SC-A8 | Đã thu phí khám, khám xong có dịch vụ khác đã đặt | Bác sĩ kết thúc lượt khám → lễ tân mở Thu tiền | Dịch vụ còn lại được cộng vào cùng hóa đơn lượt khám, chỉ thu phần còn thiếu | ⬜ |
| SC-A9 | Đã thu phí khám, bệnh nhân bỏ về | Lễ tân tạo yêu cầu hoàn tiền | Theo luồng hoàn tiền hiện có | ⬜ |

### 4.2 Chỉ định chụp phải trả trước

| ID | Tiền điều kiện | Các bước | Kết quả mong đợi | Đã chạy |
|---|---|---|---|---|
| SC-B1 | Bệnh nhân đang khám (đã trả phí khám) | Bác sĩ → Chỉ định chụp (CBCT 750.000 đ) | Yêu cầu `AwaitingPayment`; toast bác sĩ "Đã tạo phiếu thu …"; hàng chờ bác sĩ hiện "Chờ thanh toán chụp"; KTV **không** thấy yêu cầu; hóa đơn lượt khám có thêm dòng 750.000 đ | ✅ API (toast bác sĩ chưa xem trên giao diện) |
| SC-B2 | Sau SC-B1 | Lễ tân → Thu tiền → thu 750.000 đ | Yêu cầu chuyển `Pending`; bệnh nhân vào hàng chờ chụp; KTV thấy yêu cầu | ✅ Giao diện + API |
| SC-B3 | Sau SC-B1 | Thu **thiếu** (ví dụ 500.000 đ) | Yêu cầu vẫn chờ thanh toán; chưa vào hàng chờ chụp | ✅ API (X4) |
| SC-B4 | Sau SC-B1, chưa trả | Bác sĩ huỷ chỉ định | Yêu cầu Cancelled; dòng tiền chụp bị bỏ khỏi hóa đơn | ✅ API |
| SC-B5 | Đã trả tiền chụp | Bác sĩ huỷ chỉ định | Huỷ được; tiền xử lý qua luồng hoàn tiền | ✅ API (X6: dòng tiền vẫn ở hóa đơn, cần lễ tân tạo hoàn tiền) |
| SC-B6 | Đang khám | Chỉ định 2 loại chụp cùng lúc, thu đủ | Cả hai cùng một hóa đơn; trả đủ thì cả hai vào hàng chờ chụp | ✅ API (X3–X5) |
| SC-B7 | KTV chụp xong | KTV hoàn tất | Bệnh nhân quay lại đầu hàng chờ bác sĩ (luồng cũ) | ⬜ |

### 4.3 Người thân

| ID | Tiền điều kiện | Các bước | Kết quả mong đợi | Đã chạy |
|---|---|---|---|---|
| SC-C1 | Bệnh nhân đăng nhập | Đặt lịch → "Đặt lịch cho" → "+ Thêm người thân" → điền đủ → Lưu | Toast "Đã thêm người thân"; người thân được chọn ngay; thẻ bệnh nhân hiện thông tin người thân | ✅ Giao diện |
| SC-C2 | Form thêm người thân | Để trống quan hệ / nhập SĐT sai / ngày sinh tương lai | Báo lỗi đúng trường, không lưu | ⬜ (thiếu quan hệ đã kiểm qua API: 400) |
| SC-C3 | Tài khoản có 10 người thân | Mở bộ chọn | "+ Thêm người thân" bị vô hiệu | ⬜ (BE có unit test DP-04) |
| SC-C4 | Đã có người thân | Chọn người thân → chọn ca → Đặt lịch | Lịch CONFIRMED, đứng tên người thân; màn thành công ghi "đã được xác nhận" | ✅ API |
| SC-C5 | Có lịch của người thân | Lịch hẹn của tôi → chọn hồ sơ người thân | Xem / đổi / huỷ được lịch của người thân | ⬜ |
| SC-C6 | Người thân còn lịch chưa xong | Trang Người thân → Xoá | Bị chặn, báo lý do | ⬜ (có unit test DP-05) |
| SC-C7 | Trang Người thân | Xem danh sách, sửa quan hệ/SĐT | Hiện quan hệ (Con, Mẹ, …); sửa lưu được | ⬜ |
| SC-C8 | Lịch của người thân đến ngày khám | Lễ tân check-in, chọn gắn hồ sơ | Chỉ gợi ý hồ sơ **không có tài khoản**; gắn xong lịch chuyển sang hồ sơ thật, vẫn thuộc chủ tài khoản | ⬜ |
| SC-C9 | Người thân không có SĐT | Lễ tân tìm bệnh nhân theo SĐT chủ tài khoản | Không trả nhầm hồ sơ người thân | ⬜ |

### 4.4 Tự xác nhận lịch

| ID | Tiền điều kiện | Các bước | Kết quả mong đợi | Đã chạy |
|---|---|---|---|---|
| SC-D1 | Tài khoản đã xác thực SĐT, không có lịch mở | Đặt lịch cho mình | CONFIRMED; email "đã xác nhận"; bác sĩ được báo | ⬜ (unit BP-01/04/05; tài khoản test đang có lịch mở nên bị chặn đúng quy tắc 1 lịch) |
| SC-D2 | Khách, SĐT lạ | Đặt lịch không đăng nhập | PENDING; lễ tân nhận việc gọi xác nhận | ✅ API |
| SC-D3 | Khách dùng SĐT của tài khoản đã xác thực | Đặt lịch không đăng nhập | CONFIRMED; màn thành công ghi "đã được xác nhận" | ✅ API |
| SC-D4 | Khách dùng SĐT có trong hồ sơ bệnh nhân | Đặt lịch không đăng nhập | CONFIRMED | ✅ API |
| SC-D5 | Khách dùng SĐT của tài khoản **chưa** xác thực | Đặt lịch không đăng nhập | PENDING | ⬜ (unit BG-04) |
| SC-D6 | Lịch CONFIRMED từ SC-D3/D4 | Check-in | Lễ tân gắn vào hồ sơ có sẵn hoặc tạo hồ sơ mới; sau đó thu phí khám như SC-A1 | ✅ API (K6) |
| SC-D7 | Bệnh nhân có lịch CONFIRMED | Tự đổi lịch | Lịch về PENDING chờ lễ tân xác nhận | ⬜ (luồng cũ, giữ nguyên) |

## 5. Dữ liệu và migration

| Mục | Nội dung | Trạng thái |
|---|---|---|
| Giá khám | DV001 "Khám tổng quát & tư vấn" = 150.000 đ (DB + `SampleDataSeeder`); cập nhật giá phần khám của 53 lịch đang mở | ✅ |
| Migration `AddPatientDependents` | Cột `ManagedByUserId` cho người thân | ✅ đã áp |
| Migration `AddDependentRelationshipAndImagingPrepay` | Cột `Relationship`; thêm `AwaitingPayment` vào `CK_ImagingRequests_Status` | ✅ đã áp |
| Dữ liệu sau test | Đã xoá hồ sơ/lịch E2E. Lịch 621 (Nguyễn Văn An) giữ trạng thái đã trả phí khám + tiền chụp, đang chờ chụp | Ghi chú |

## 6. Điểm cần bạn xác nhận khi review

| # | Điểm | Hiện tại |
|---|---|---|
| 1 | Ai biết SĐT của bệnh nhân cũ cũng đặt được lịch **đã xác nhận** (luồng khách không có OTP) | Chấp nhận theo quyết định giữ không OTP |
| 2 | Lịch khách đặt bằng SĐT có tài khoản không hiện trong app của tài khoản cho đến khi lễ tân gắn hồ sơ lúc check-in | Theo quy tắc không tự gộp hồ sơ theo SĐT |
| 3 | Bệnh nhân tự đổi lịch vẫn về PENDING | Giữ theo quyết định |
| 4 | Phí khám 0 đ (giá lúc đặt) thì không chặn vào hàng chờ | Theo thiết kế |

## 7. Kết quả test logic hệ thống (09/12/2026, BE + DB thật)

Đối chiếu với 2 sơ đồ "Book Appointment" và "Reception & Check-in". Bỏ qua luồng khám chi tiết.

### 7.1 Nhiều người đặt cùng một khung giờ

| ID | Tình huống | Kết quả mong đợi | Kết quả thực tế | Đạt |
|---|---|---|---|---|
| T1 | 8 khách mới gửi **cùng lúc**, cùng bác sĩ, cùng khung 16:30 ngày 04/12 | Chỉ 1 người được | 1 thành công, 7 nhận "khung giờ không còn trống" | ✅ |
| T2 | 8 khách mới gửi cùng lúc, cùng khung, **không chọn bác sĩ** (khung còn 2 bác sĩ trống, 1 vừa bị T1 lấy) | Chỉ số người bằng số bác sĩ còn trống | 1 thành công (bác sĩ còn lại), 7 bị từ chối | ✅ |
| T3 | Sau T1, T2: kiểm DB có bác sĩ nào bị 2 lịch trùng giờ | Không có | Không có | ✅ |
| T4 | **Một người** bấm gửi 8 lần cùng lúc vào 8 khung khác nhau | Chỉ 1 lịch | 1 lịch, 1 hồ sơ tạm; 7 lượt bị "đang có lịch chưa hoàn tất" | ✅ |

### 7.2 Bệnh nhân có tài khoản / đã từng khám đặt như khách

| ID | Tình huống | Kết quả mong đợi | Kết quả thực tế | Đạt |
|---|---|---|---|---|
| G1 | Chủ tài khoản (SĐT đã xác thực) **đang có lịch mở**, không đăng nhập, đặt đúng tên mình | Bị chặn (mỗi người 1 lịch chưa xong) | **Lần đầu: được đặt và còn CONFIRMED → lỗi.** Đã sửa, chạy lại: bị chặn | ✅ sau khi sửa |
| G2 | Người thân dùng SĐT của chủ tài khoản, tên khác | Đặt được, CONFIRMED, hồ sơ tạm riêng | Đúng | ✅ |
| G3 | Bệnh nhân cũ (có hồ sơ, đang có lịch mở) đặt đúng tên | Bị chặn | Bị chặn | ✅ |
| G4 | Bệnh nhân cũ không có lịch mở đặt đúng tên | CONFIRMED, không gộp vào hồ sơ cũ | CONFIRMED, hồ sơ tạm | ✅ |
| K6 | Bệnh nhân cũ đặt như khách trong ngày → check-in | Lễ tân thấy gợi ý hồ sơ cùng SĐT; gắn xong hồ sơ tạm bị xoá mềm, phí khám về hồ sơ thật | Gợi ý đúng hồ sơ (cùng tên, không có tài khoản); gắn xong lịch và hóa đơn thuộc hồ sơ thật | ✅ |

### 7.3 Khách mới đặt lịch

| ID | Tình huống | Kết quả mong đợi | Kết quả thực tế | Đạt |
|---|---|---|---|---|
| G5 | Khách SĐT lạ đặt lịch | PENDING, lễ tân nhận việc gọi xác nhận | PENDING | ✅ |
| G5b | Lễ tân bấm xác nhận | CONFIRMED | CONFIRMED | ✅ |

### 7.4 Lễ tân trước và khi check-in

| ID | Tình huống | Kết quả mong đợi | Kết quả thực tế | Đạt |
|---|---|---|---|---|
| K1 | Check-in lịch còn PENDING | Bị chặn, phải xác nhận trước | "Lịch chưa được xác nhận" | ✅ |
| K2 | Check-in quá sớm (14:00, giờ hiện tại 09:00) | Bị chặn | "Quá sớm, mở check-in trước 30 phút" | ✅ |
| K3 | Check-in kèm mức Ưu tiên → thu thiếu 100.000 → thu nốt 50.000 | Thiếu: chưa vào hàng chờ; đủ: vào hàng chờ, giữ ưu tiên | Đúng (số 45, ưu tiên 1). Ưu tiên bắt buộc nhập lý do | ✅ |
| K4 | Check-in lại lịch đã check-in | Bị chặn | "Chỉ check-in được lịch đã xác nhận" | ✅ |
| K5 | Tiếp nhận vãng lai → thu phí khám | Chưa vào hàng chờ đến khi trả | Đúng (số 46). **Thông báo cũ ghi "đã thêm vào hàng chờ" → đã sửa** thành "vào hàng chờ khi trả phí khám" | ✅ sau khi sửa |

### 7.5 Bác sĩ chỉ định chụp X-quang

| ID | Tình huống | Kết quả mong đợi | Kết quả thực tế | Đạt |
|---|---|---|---|---|
| X1 | Chỉ định phim 200.000 đ | Chờ thanh toán; KTV không thấy; lịch về CHECKED_IN; phòng bác sĩ hiện "Chờ thanh toán chụp" | Đúng | ✅ |
| X2 | Chỉ định thêm phim 1.000.000 đ | Cùng hóa đơn lượt khám | Đúng | ✅ |
| X3 | Thu 200.000 | Chỉ phim 200.000 được chụp | Phim 1 → Chờ chụp, vào hàng chờ chụp, KTV thấy; phim 2 vẫn chờ | ✅ |
| X4 | Thu 500.000 (thiếu cho phim 2) | Phim 2 vẫn chờ | Đúng | ✅ |
| X5 | Thu nốt 500.000 | Phim 2 được chụp, hóa đơn PAID | Đúng | ✅ |
| X6 | Huỷ phim đã trả | Huỷ được; tiền xử lý bằng hoàn tiền | Huỷ được; dòng tiền vẫn trong hóa đơn (1.350.000 đ, PAID). Lễ tân phải tự tạo yêu cầu hoàn tiền | ✅ theo thiết kế |

### 7.6 Lỗi đã sửa và điểm cần lưu ý

| # | Loại | Nội dung | Xử lý |
|---|---|---|---|
| 1 | Lỗi | Chủ tài khoản đăng xuất rồi đặt như khách thì lách được quy tắc "1 lịch chưa xong" (lịch còn tự CONFIRMED) | Đã sửa: kiểm tra cả hồ sơ có tài khoản cùng SĐT, cùng tên. Thêm test BG-05 |
| 2 | Lỗi nhỏ | API vãng lai báo "đã thêm vào hàng chờ" dù bệnh nhân còn phải trả phí khám | Đã sửa câu thông báo |
| 3 | Đã sửa theo sơ đồ | Thu phí khám trước, trả đủ mới check-in | Xem mục 8 |
| 4 | Luồng thay thế | Có tài khoản/hồ sơ nhưng đặt như khách → tự CONFIRMED | Sơ đồ chỉ vẽ luồng chính; đây là luồng thay thế, giữ nguyên |
| 5 | Lưu ý | Mỗi yêu cầu chụp đã trả tạo một dòng hàng chờ chụp riêng (2 phim → 2 dòng) | Hành vi có từ trước; xem có cần gộp không |
| 6 | Đã xử lý | Không còn trường hợp check-in mà chưa trả; người đến mà không trả được tác vụ chốt ngày huỷ (R11) | Xem mục 8 |

### 7.7 Dữ liệu còn lại sau test

Đã xoá các lịch và hồ sơ tạm chỉ dùng để đặt thử. Còn lại (đã có phiếu thu, ngày 29/11): lịch 621, 622 (chưa trả phí khám), 623 (đã trả, 1 phim chờ chụp, 1 phim huỷ), 674 và 677 (vãng lai E2E), 675 (bệnh nhân Test 6590 đã gắn hồ sơ, chưa trả phí khám). Đồng hồ giả lập đã trả về 29/11/2026 09:00. Dữ liệu thêm sau mục 8: xem 8.4.

## 8. Trả trước mới check-in và chốt ngày (09/12/2026)

### 8.1 Unit test mới / sửa

| ID | Test | Kết quả mong đợi | Loại |
|---|---|---|---|
| EF-01 (sửa) | `ExamFeeCheckInTests.CheckIn_ShouldOpenTheExamFee_AndWaitForPayment` | Bấm Thu phí khám: tạo phiếu, lịch vẫn CONFIRMED, ghi giờ đến, không vào hàng chờ | N |
| EF-04 | `CheckIn_ShouldKeepThePriority_WhileWaitingForPayment` | Mức ưu tiên + lý do được lưu ngay lúc thu | N |
| EF-05 | `EnterQueueAfterPayment_ShouldCheckInTheArrivedPatient_WithTheirPriority` | Trả đủ → CHECKED_IN, vào hàng chờ với mức ưu tiên đã chọn | N |
| EF-06 | `EnterQueueAfterPayment_ShouldDoNothing_WhenThePatientHasNotArrived` | Tiền trả trước cho lịch mà bệnh nhân chưa đến quầy → không tự check-in | A |
| EOD-01 | `EndOfDayCloseTests.Close_ShouldCancel_WhenStillPending` | PENDING → huỷ | N |
| EOD-02 | `Close_ShouldMarkNoShow_WhenConfirmedAndNeverCame` | CONFIRMED không đến → NO_SHOW, báo bệnh nhân | N |
| EOD-03 | `Close_ShouldCancelVisitAndInvoice_WhenCameButDidNotPay` | Đến không trả → huỷ lịch + huỷ phiếu thu | N |
| EOD-04 | `Close_ShouldCancelAndAskForRefund_WhenPaidButNotSeen` | Đã trả chưa khám → huỷ, rời hàng chờ, báo lễ tân hoàn tiền | N |
| EOD-05 | `Close_ShouldLeaveVisit_WhenDoctorStarted` | Bác sĩ đã bắt đầu khám → không đụng | B |
| EOD-06 | `Close_ShouldDoNothing_WhenAlreadyFinished` | Lịch đã xong → không đụng | B |
| EOD-07 | `VisitsToClose_ShouldIncludeToday_AfterClosingTime` | Qua giờ chốt → xử lý cả hôm nay | N |

### 8.2 E2E với BE thật

| ID | Tình huống | Kết quả thực tế | Đạt |
|---|---|---|---|
| P1 | Bấm Thu phí khám lịch 624 → thu 100.000 → thu nốt 50.000 | Sau bấm: CONFIRMED, có giờ đến, chưa có số. Thu thiếu: vẫn vậy. Thu đủ: CHECKED_IN, số 47 | ✅ |
| P2 | Lịch 625 chọn ưu tiên 1 + lý do → thu 150.000 | CHECKED_IN, số 48, ưu tiên 1 | ✅ |
| P3 | Bấm Thu phí khám 2 lần cho cùng lịch | Chỉ 1 phiếu thu | ✅ |
| P4 | Lễ tân huỷ lịch đang chờ thu phí | Lịch huỷ, phiếu thu chưa có tiền bị huỷ | ✅ |
| P5 | Vãng lai → thu 150.000 | Trước khi trả: CONFIRMED; trả xong: CHECKED_IN, số 49 | ✅ |
| P6 | Giao diện: nút "Thu phí khám" → trạng thái "Chờ thu phí" → nút "Thu tiền" | Mở màn Thu tiền của bệnh nhân, đã tích sẵn phí khám 150.000 đ | ✅ |
| D1 | Khởi động BE (09:00 ngày 29/11): xử lý bù các ngày 18–28/11 | Đóng 89 lịch: 26 NO_SHOW, 63 huỷ "Hết giờ làm việc, chưa được khám"; 29 lịch bác sĩ đã bắt đầu khám giữ nguyên; không còn số trong hàng chờ của lịch đã huỷ | ✅ |
| D2 | Vãng lai ngày 28/11 đến nhưng không trả | Huỷ "Không thanh toán phí khám trong ngày", phiếu thu bị huỷ | ✅ |
| D3 | Vãng lai ngày 28/11 đã trả 150.000 nhưng chưa khám | Huỷ "Hết giờ làm việc, chưa được khám", phiếu thu vẫn PAID, rời hàng chờ; lễ tân nhận "Cần hoàn tiền … đã trả 150.000 đ" | ✅ |

### 8.3 Điểm cần lưu ý

| # | Nội dung |
|---|---|
| 1 | Nút trên màn Check-in ghi "Thu phí khám" cho mọi lịch không phải buổi điều trị; lịch có phí khám 0 đ thì bấm xong được check-in luôn. |
| 2 | Buổi điều trị chưa trả: màn Thu tiền mở theo bệnh nhân, lễ tân tự chọn buổi cần thu (FE không biết mã đợt). |
| 3 | Bệnh nhân vãng lai không có tài khoản nên không nhận thông báo trong app khi bị huỷ/không đến. |
| 4 | Tiếp nhận vãng lai ở Tổng quan và ở Hồ sơ bệnh nhân: chỉ đổi câu thông báo, chưa tự mở màn Thu tiền như màn Check-in. |

### 8.4 Dữ liệu thêm khi test

Đã trả lịch 473 về như cũ. Còn lại (đã có phiếu thu): lịch 624, 625 (đã trả, đang chờ khám), 626 (đã huỷ), vãng lai "E2E Vang Lai 3" (ngày 29/11) và "E2E Bo Ve", "E2E Da Tra" (ngày 28/11, đã bị chốt ngày huỷ). Migration `AddEndOfDayTimeConfig` đã chạy.

## 9. Kiểu thu theo dịch vụ, bỏ thu phí khám/chụp trước (10/12/2026)

Thay cho R1–R6 cũ (mục 2 đã sửa). Cấu hình ở trang dịch vụ, khối **Kiểu thu tiền** (cột `DepositPolicy` của `Services` / `ServiceVariants`, thêm giá trị `STAGED`). Migration `ConfigurePaymentTimingByService` đặt lại dữ liệu theo bảng dưới.

| Kiểu thu | Dịch vụ | Hệ thống chặn ở đâu |
|---|---|---|
| Trả sau (`NONE`) | Khám & tư vấn, mọi dịch vụ chụp, DV024 (lấy cao, nhổ thường, trám, hàn, đính đá, tẩy trắng, điều trị tủy, cắt lợi, viêm lợi, viêm nha chu) | Không chặn |
| Đặt cọc 30% (`REQUIRED`) | DV004 nhổ răng khôn; DV012 bọc sứ + veneer; DV009-03, DV022 inlay/onlay/overlay; DV024-08 cầu sứ, DV024-09 hàm tháo lắp; DV006, DV014 niềng | Buổi **đầu** của kế hoạch chờ ở quầy đến khi đủ cọc |
| Trả theo giai đoạn (`STAGED`) | DV005 Implant (gồm Implant toàn hàm = phục hình toàn hàm) | **Mỗi** buổi chờ ở quầy đến khi trả đủ tiền buổi đó |

Kế hoạch có dịch vụ đặt cọc tự dùng phương án `DEPOSIT` với tiền cọc = % cọc × giá buổi (khi chưa chọn phương án nào trước đó).

### 9.1 Unit test mới / sửa (1473/1473 pass)

| File | Test | Kiểm |
|---|---|---|
| `Prepayment/PaymentTimingTests.cs` (mới) | UTCID01–08 | Trả sau làm ngay; giai đoạn thiếu 1 đ vẫn chặn, đủ thì làm; cọc thiếu chặn buổi đầu, đủ thì làm; buổi sau của kế hoạch cọc trả sau; buổi trả sau không hiện "phải thu" trước |
| `Appointments/ExamFeeCheckInTests.cs` | UTCID01, 04 | Check-in ghi phí khám vào hóa đơn và vào hàng chờ ngay, giữ ưu tiên |
| `Imaging/ImagingPrepaymentTests.cs` | 2 test | Chỉ định chụp: ghi tiền vào hóa đơn, vào hàng chờ chụp, KTV được báo; huỷ bỏ dòng tiền |
| `Prepayment/UrgentPaymentTests.cs` | 4 test sửa/mới | Lượt đang khám không "Cần thu ngay"; buổi trả sau chờ ở quầy không "Cần thu ngay"; cọc buổi đầu → "Tiền cọc" (`dep:<kế hoạch>`) |

### 9.2 E2E với BE thật (ngày giả lập 29/11/2026)

| # | Kịch bản | Kết quả |
|---|---|---|
| T1 | Check-in lịch khám 475 | CHECKED_IN, hàng chờ khám số 53; hóa đơn có phí khám 150.000 đ, chưa trả |
| T2 | Bác sĩ chỉ định Panorama | Yêu cầu *Pending*, hàng chờ chụp số 29, KTV thấy ngay; hóa đơn lượt khám thành 350.000 đ; bệnh nhân không vào "Cần thu ngay" khi còn đang khám |
| T3 | Vãng lai | CHECKED_IN, hàng chờ số 54, hóa đơn phí khám 150.000 đ |
| T4 | Buổi đầu kế hoạch nhổ răng khôn (cọc 450.000 đ) | Chờ ở quầy, "Cần thu ngay: Tiền cọc 450.000 đ"; thu 200.000 đ vẫn chờ; thu thêm 250.000 đ → tự check-in, số 51 |
| T5 | Buổi Implant (8.000.000 đ) | Chờ ở quầy, "Cần thu ngay: Buổi điều trị"; thu thiếu 1 đ vẫn chờ; đủ → tự check-in, số 52 |
| T6 | Buổi điều trị tủy (trả sau) | Check-in vào hàng chờ ngay, số 50 |

Dữ liệu test T1–T6 đã xoá; lịch 475 trả về CONFIRMED; đợt Implant 1 (stage 4) trả về *InProgress* (khi test tạm đánh dấu xong).

