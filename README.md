# Phần mềm quản lý quán cà phê / quán ăn (C#)

Phần mềm order, tính tiền, xuất hoá đơn, quản lý kho – nhân viên – lợi nhuận cho quán cà phê, quán ăn.
Khách gọi món và đặt bàn bằng điện thoại qua website, **không cần cài app**.

- Chạy trên **Windows 10/11 64-bit**: chỉ một file `QuanLyQuan.exe`, không cần cài .NET hay SQL Server.
- Máy quầy chạy máy chủ nội bộ; máy quầy, máy tính bảng, điện thoại nhân viên và điện thoại khách cùng dùng qua trình duyệt trong mạng Wi-Fi của quán.
- Hướng dẫn sử dụng: [HUONG_DAN.txt](HUONG_DAN.txt) · Kế hoạch & thiết kế: [KE_HOACH.md](KE_HOACH.md)

## Chức năng

| Nhóm | Chức năng |
|---|---|
| Thu ngân | Sơ đồ bàn theo khu vực (trống / có khách / chờ tính tiền / đặt trước), gọi món theo tên/mã, size, topping, ghi chú, gửi bếp (phiếu bếp & phiếu pha chế riêng), chuyển / gộp bàn, tách món, đơn mang về |
| Thanh toán | Giảm giá (thẻ thành viên, %, số tiền), phí dịch vụ, VAT, làm tròn, tiền mặt / chuyển khoản / thẻ, tiền thối, hoá đơn 80mm có **QR VietQR** tự điền số tiền |
| Huỷ món | Bắt buộc lý do; món đã gửi bếp cần quyền hoặc **PIN quản lý**; in phiếu báo huỷ; nhật ký huỷ (ai huỷ, ai duyệt) |
| Điện thoại khách | Quét QR trên bàn → menu → giỏ → gửi order → theo dõi trạng thái → tự huỷ khi quán chưa xác nhận, gọi nhân viên, xem QR chuyển khoản |
| Đặt bàn | Trang đặt bàn online, quản lý đặt bàn (gán/ghép bàn, tiền cọc, xác nhận + soạn tin nhắn, khách đến → mở bàn, không đến) |
| Quản trị | Thực đơn & giá (nhập/xuất Excel, ảnh món), cài đặt quán, khu vực & bàn, in QR bàn, sao lưu tự động |
| Nhân viên | PIN đăng nhập, phân quyền, lịch ca, chấm công vào/ra ca, bảng lương theo giờ |
| Kho | Tồn kho & cảnh báo sắp hết, phiếu nhập, xuất huỷ, kiểm kho, nhà cung cấp, lịch sử kho |
| Định lượng | Công thức từng món (theo size) → giá vốn, % lãi, bán món tự trừ kho |
| Sản lượng & dự trù | Món đã bán trong ngày, nguyên liệu theo công thức so với thực tế (hao hụt); dự trù ngày mai → danh sách đi chợ, phiếu nhập nháp |
| Báo cáo | Doanh thu (theo giờ, hình thức thanh toán, món), lợi nhuận theo ngày/tháng, sổ chi phí – **bảng số**, in & xuất Excel |

## Cấu trúc

```
src/QuanLyQuan/          ứng dụng ASP.NET Core 8 + SQLite (EF Core)
  Data/                  bảng dữ liệu, dữ liệu mẫu ban đầu
  Services/              tính tiền, trừ kho, báo cáo, VietQR, sao lưu
  Api/                   API cho từng module + mẫu in
  wwwroot/               giao diện (nhúng vào file .exe): js/pages/* màn quầy, m/* trang điện thoại
tests/QuanLyQuan.Tests/  kiểm thử API & tính toán (xUnit)
tests/e2e/smoke.cjs      kiểm thử giao diện bằng trình duyệt (Playwright)
build.sh                 đóng gói dist/QuanLyQuan-win-x64.zip
```

## Phát triển

```bash
dotnet run --project src/QuanLyQuan
```

```bash
dotnet test tests/QuanLyQuan.Tests
```

```bash
QLQ_PORT=5055 QLQ_DATA=/tmp/qlq dotnet run --project src/QuanLyQuan -- --no-browser
```

```bash
node tests/e2e/smoke.cjs http://localhost:5055
```

```bash
./build.sh
```

Biến môi trường: `QLQ_PORT` (cổng, mặc định 5000 – lưu ở `data/port.txt`), `QLQ_DATA` (thư mục dữ liệu, mặc định `data` cạnh file .exe).
