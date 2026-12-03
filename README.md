# Quản Lý Quán – phần mềm C# cho quán cà phê / quán ăn

Ứng dụng Windows viết bằng **C# (.NET 8, Avalonia)**, dữ liệu **SQLite**, đóng gói **1 file `QuanLyQuan.exe`**, không cần cài .NET.
Order, tính tiền, in hoá đơn, đặt bàn, kho, định lượng, nhân viên, lợi nhuận. Khách gọi món và đặt bàn bằng điện thoại qua mã QR, **không cần cài app**.

| Đăng nhập PIN | Sơ đồ bàn + order điện thoại | Gọi món & tính tiền |
|---|---|---|
| ![](docs/anh/00-dang-nhap.png) | ![](docs/anh/01-so-do-ban.png) | ![](docs/anh/02-goi-mon.png) |
| **Đặt bàn** | **Kho nguyên liệu** | **Lợi nhuận** |
| ![](docs/anh/03-dat-ban.png) | ![](docs/anh/06-kho.png) | ![](docs/anh/11-loi-nhuan.png) |

## Tải & chạy

- Tải `QuanLyQuan.exe` ở mục **Releases** của repo (bản mới nhất), hoặc file `release/QuanLyQuan.exe`.
- Chép vào một thư mục cố định (ví dụ `C:\QuanLyQuan\`) → bấm đúp. Hướng dẫn: [HUONG_DAN.txt](HUONG_DAN.txt).
- PIN mẫu: chủ quán **1234**, quản lý 2222, thu ngân 1111, phục vụ 3333.

## Chức năng

| Nhóm | Chức năng |
|---|---|
| Thu ngân | Sơ đồ bàn theo khu vực (trống / có khách / chờ tính tiền / đặt trước), gọi món theo tên/mã, size, topping, ghi chú, gửi bếp (phiếu bếp & pha chế riêng), chuyển / gộp bàn, tách món, mang về |
| Thanh toán | Giảm giá (thẻ thành viên, %, số tiền), phí dịch vụ, VAT, làm tròn, tiền mặt / chuyển khoản / thẻ, tiền thối, hoá đơn 80mm có **QR VietQR** tự điền số tiền |
| In | In thẳng ra máy in Windows (máy in nhiệt 80mm hoặc máy thường), chọn máy in hoá đơn / bếp / pha chế, xem trước, in QR các bàn trên A4 |
| Huỷ món | Bắt buộc lý do; món đã gửi bếp cần quyền hoặc **PIN quản lý**; in phiếu báo huỷ; nhật ký huỷ |
| Điện thoại khách | Quét QR trên bàn → menu → giỏ → gửi order → theo dõi → tự huỷ khi quán chưa xác nhận, gọi nhân viên, QR chuyển khoản. Quầy có chuông báo order mới |
| Đặt bàn | Trang đặt bàn online + quản lý (gán/ghép bàn, cọc, xác nhận + soạn tin nhắn, khách đến → mở bàn, không đến) |
| Quản trị | Thực đơn & giá (ảnh, nhập/xuất Excel), cài đặt quán, khu vực & bàn, sao lưu tự động hằng ngày |
| Nhân viên | PIN, phân quyền, lịch ca, chấm công vào/ra ca, bảng lương theo giờ |
| Kho | Tồn kho & cảnh báo, phiếu nhập, xuất huỷ, kiểm kho, nhà cung cấp, lịch sử |
| Định lượng | Công thức từng món (theo size) → giá vốn, % lãi, bán món tự trừ kho |
| Sản lượng & dự trù | Món bán trong ngày, nguyên liệu theo công thức vs thực tế (hao hụt); dự trù ngày mai → danh sách đi chợ, phiếu nhập nháp |
| Báo cáo | Doanh thu, lợi nhuận ngày/tháng, sổ chi phí – bảng số, xuất Excel |

## Cấu trúc (theo mô hình `kholanh-csharp`)

```
src/QuanLyQuan.Core/     lõi: dữ liệu SQLite (EF Core), tính tiền, kho, báo cáo, VietQR, mẫu phiếu in – không phụ thuộc giao diện
src/QuanLyQuan.Server/   máy chủ nhỏ chạy ngầm cho ĐIỆN THOẠI KHÁCH (wwwroot/m: trang gọi món, đặt bàn)
src/QuanLyQuan.App/      ứng dụng Windows Avalonia: Views/* (giao diện viết bằng code), Printing/ (in Windows)
tests/QuanLyQuan.Tests/  kiểm thử xUnit (tính tiền, huỷ, kho, dự trù, lợi nhuận, đặt bàn, máy chủ điện thoại)
tools/Screenshots/       tạo dữ liệu mẫu + mở thử & chụp ảnh mọi màn hình (không cần màn hình thật)
.github/workflows/       build + test + chụp màn hình + đóng gói .exe + tự kiểm trên Windows + tạo Release
```

## Phát triển

```bash
dotnet test tests/QuanLyQuan.Tests
```

```bash
dotnet run --project tools/Screenshots -- anh-chup
```

```bash
dotnet run --project src/QuanLyQuan.App
```

```bash
./build.sh
```

`QuanLyQuan.exe --tu-kiem`: kiểm tra nhanh bản đóng gói (mở dữ liệu, máy chủ điện thoại, bán 1 hoá đơn, in ra PDF) – ghi kết quả vào `tu-kiem.log`.
Biến môi trường: `QLQ_DATA` (thư mục dữ liệu, mặc định `data` cạnh .exe), `QLQ_PORT` (cổng cho điện thoại, mặc định 5000 – lưu ở `data/port.txt`).
