# Hướng dẫn test trên local (dữ liệu nạp ngày 21/12/2026)

## Chạy hệ thống

| Thành phần | Lệnh / cấu hình | Địa chỉ |
|---|---|---|
| Backend | `dotnet run --project oze-clinic-be/OZE --launch-profile http` (launch.json: `oze-be`) | http://localhost:5080/swagger |
| Frontend | `npm --prefix oze-clinic-fe run dev` (launch.json: `oze-fe`) | http://localhost:5173 |
| Máy chụp giả lập | `dotnet run --project oze-xray-simulator/src/OZE.XRaySimulator --launch-profile http` (launch.json: `oze-xray`) | http://localhost:5026 |

- DB: SQL Server `(local)`, database `OzeDatabase` (chuỗi kết nối trong `OZE/appsettings.Local.json`).
- Dữ liệu do `DemoPatientSeeder` nạp, mọi mốc ngày tính từ ngày nạp. **Muốn nạp lại theo ngày mới**: đổi `DemoPatients:RunId` trong `OZE/appsettings.Local.json` rồi khởi động lại backend. Lần nạp lại sẽ **xóa toàn bộ bệnh nhân, lịch hẹn, ca làm, đơn nghỉ, ca thu ngân** rồi nạp mới.
- Đồng hồ hệ thống đang chạy theo giờ thật (`Clinic:FakeNow` để trống trong `appsettings.Local.json`).

## Tài khoản

| Vai trò | Tài khoản | Mật khẩu |
|---|---|---|
| Quản lý (admin) | admin@oze.com, lan.tt@oze.vn, tuan.hm@oze.vn | admin@oze.com: xem `DatabaseSeeder.cs`; còn lại: `SamplePassword` trong `SampleDataSeeder.cs` |
| Bác sĩ | khoa.tm@oze.vn, ha.lt@oze.vn, duc.nv@oze.vn, anh.pn@oze.vn, huy.dq@oze.vn (phòng tiểu phẫu) | `SamplePassword` |
| Lễ tân | mai.lt@oze.vn, hang.vt@oze.vn | `SamplePassword` |
| Kỹ thuật viên | bao.pq@oze.vn (Phòng chụp chiếu), quan.hm@oze.vn | `SamplePassword` |
| Bệnh nhân | an.nguyen@example.com (BN000001, quản lý 2 người thân), ngoc.tran@example.com (BN000002, 1 người thân), minh.le@, thang.hoang@, bao.dang@, chau.do@, thao.mai@, vinh.ha@, trang.nguyen@, han.vo@ (đuôi @example.com) | `DemoPatients:Password` trong `OZE/appsettings.Local.json` |

Hôm nay (21/12) mọi bác sĩ, lễ tân, KTV đều có ca sáng 08:00–12:00 và chiều 13:30–19:00, đã bắt đầu ca. Ca làm có từ 07/12/2026 đến 20/01/2027.

## Dữ liệu sẵn có theo tính năng

### Bệnh nhân / khách
| Tính năng | Dữ liệu để test |
|---|---|
| Đặt lịch khách (không tài khoản) | Trang `/book-appointment`, ca trống từ ngày mai đến 30 ngày tới (phải đặt trước ≥ 2 giờ). Ngày sinh phải đủ 3 tuổi |
| Đặt lịch bệnh nhân | Dùng tài khoản chưa có lịch chưa xong và không đang trong phác đồ, vd. han.vo@ sau khi lịch PENDING 18:00 hôm nay bị hủy, hoặc tài khoản newcomer trang.nguyen@ sau khi lượt khám hôm nay xong |
| Đặt lịch cho người thân | an.nguyen@: người thân BN000030 (lịch 17:00 hôm nay), BN000012 (đang trong phác đồ); ngoc.tran@: BN000019. Thêm người thân mới ở trang Người thân rồi đặt cho người đó |
| Đổi lịch / hủy lịch | Lịch PENDING/CONFIRMED sắp tới: BN000003 (22/12 10:00), BN000014 (24/12 10:00), BN000002 (22/12 08:00); 2 yêu cầu đổi lịch đang chờ |
| Xem bệnh án, phác đồ, lịch sử thanh toán | Mọi tài khoản BN000001–BN000020 có lịch sử khám, phác đồ đang làm, hóa đơn; có nợ và đơn hoàn tiền |

### Lễ tân
| Tính năng | Dữ liệu để test |
|---|---|
| Xác nhận lịch hẹn | 4 lịch PENDING: BN000025 (hôm nay 18:00), BN000019 (22/12 09:00), BN000003 (22/12 10:00), BN000014 (24/12 10:00) |
| Check-in | Lịch CONFIRMED hôm nay: BN000001 14:00, BN000012 15:00, BN000015 16:00, BN000030 17:00 (check-in mở trước giờ hẹn 30 phút) |
| Hàng chờ, đổi ưu tiên, đổi phòng / bác sĩ | 5 bệnh nhân đang chờ khám: BN000024, BN000029 (ưu tiên: thai phụ), BN000026, BN000027 (cấp cứu), BN000008 |
| Tiếp nhận vãng lai | Nhập SĐT mới bất kỳ (ngày sinh nếu nhập phải đủ 3 tuổi) |
| Thanh toán, in hóa đơn | BN000028 vừa khám xong chưa trả (phí khám + phim Cephalometric); BN000004, BN000013, BN000016 làm buổi điều trị sáng nay; BN000011 vừa tiểu phẫu; 9 hóa đơn chưa thu, 29 trả một phần |
| Hoàn tiền | 3 đơn đã duyệt chờ chi, 5 đơn chờ quản lý duyệt |
| Ca thu ngân, bàn giao, đối soát | Ca hôm nay đang mở; 4 ca đã đóng 3 ngày trước, ngày hôm qua chờ quản lý chốt |

### Bác sĩ
| Tính năng | Dữ liệu để test |
|---|---|
| Gọi vào khám, báo vắng, gọi vượt | Hàng chờ của khoa.tm@ (BN000024, BN000027 cấp cứu), anh.pn@ (BN000026, BN000008), duc.nv@ (BN000029). Bác sĩ đang có bệnh nhân trong phòng thì không gọi được người mới |
| Đang khám, chẩn đoán, lập phác đồ, kê đơn | khoa.tm@: BN000021 đang khám. Bệnh nhân mới gọi vào cũng làm được từ đầu |
| Xem hồ sơ bệnh nhân cũ, phác đồ hiện tại | BN000001–BN000020 (đang trong phác đồ, có lịch sử khám và phim) |
| Điều trị (buổi phác đồ) | BN000001 (khoa.tm@, 14:00), BN000012 (ha.lt@, 15:00), BN000015 (huy.dq@, phòng tiểu phẫu, 16:00): check-in xong là vào hàng chờ điều trị |
| Chỉ định chụp chiếu | Trong lúc khám bất kỳ bệnh nhân nào |
| Review phim, yêu cầu chụp lại | Hiện **không còn phim chờ review**: BN000023 đã được duc.nv@ yêu cầu chụp lại. Sau khi KTV chụp phim của BN000022, ha.lt@ sẽ có phim để review |
| Chuyển phòng tiểu phẫu | Trong lúc khám, chọn chuyển sang phòng tiểu phẫu (huy.dq@ trực) |
| Lịch làm việc, đơn xin nghỉ | Ca đến 20/01/2027. Đơn nghỉ phải gửi trước ≥ 24 giờ |

### Kỹ thuật viên
| Tính năng | Dữ liệu để test |
|---|---|
| Hàng chờ chụp | BN000022 (chỉ định Panorama, chờ chụp), BN000023 (**chụp lại**, ưu tiên trong hàng) |
| Chụp với máy giả lập | Bật simulator trước (cổng 5026). Bảng điều khiển máy: http://localhost:5026 |
| Lịch sử chụp | 19 phim đã hoàn tất |

### Quản lý
| Tính năng | Dữ liệu để test |
|---|---|
| Duyệt / từ chối đơn nghỉ | Đơn #1 duc.nv@ nghỉ sáng 29/12 (đang chờ; ca đó có lịch thì phải chọn người thay); có sẵn 1 đơn đã duyệt, 1 đơn bị từ chối |
| Đơn hoàn tiền | 5 đơn chờ duyệt |
| Phân ca | Ca từ 07/12/2026 đến 20/01/2027, có thể thêm/sửa ca trống |
| Thống kê doanh thu, báo cáo cuối ngày | Hơn 3.000 hóa đơn đã thu từ 01/2025; ngày hôm qua chờ chốt đối soát |
| Nhân viên, phòng, mã ICD, thủ thuật, cấu hình, nhật ký hệ thống | Dữ liệu danh mục có sẵn; nhật ký hệ thống ghi lại các thao tác thật khi test |
