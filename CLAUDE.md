# Quản Lý Quán C# — hướng dẫn cho các phiên làm việc

App quản lý quán cà phê / quán ăn viết bằng **C# (.NET 8, Avalonia, SQLite)**, theo mô hình repo `truongnhatdangkhoa-ai/kholanh-csharp`.
Giao diện, chú thích, thông báo: **tiếng Việt**. Người dùng muốn app Windows thật (KHÔNG làm giao diện thu ngân bằng web);
chỉ trang cho điện thoại khách (gọi món QR, đặt bàn) là web, do `QuanLyQuan.Server` chạy ngầm trong app.

## Cấu trúc & quy ước
- `src/QuanLyQuan.Core/Services/*Service.cs` — nghiệp vụ (hàm tĩnh nhận `AppDb` + `Staff me`, kiểm quyền bằng `me.Require(Perm.X)`, lỗi cho người dùng = `BusinessException`).
- `src/QuanLyQuan.Core/Data/` — bảng dữ liệu (EF Core SQLite, `EnsureCreated` + `SchemaUpgrade` tự thêm cột mới), dữ liệu mẫu `Seed.cs`.
- `src/QuanLyQuan.App/Views/*View.cs` — màn hình viết bằng code (helper ở `Ui.cs`, `Views/PageKit.cs`); menu ở `MainWindow.cs`.
- In: nội dung phiếu ở `Core/Services/PrintDocs.cs` (`PrintDoc` = danh sách `PLine`), in thật ở `App/Printing/Printer.cs`.
- Mỗi lần xong một phần: `dotnet test tests/QuanLyQuan.Tests` phải đạt hết; `dotnet run --project tools/Screenshots -- <thư mục>` phải báo "không lỗi"
  (thêm màn mới vào danh sách trang trong `tools/Screenshots/Program.cs`), xem ảnh; nâng `<Version>` trong `Directory.Build.props`.
- Đóng gói: `./build.sh` → `dist/QuanLyQuan.exe`. GitHub Actions (`.github/workflows/build.yml`) build + test + tự kiểm exe trên Windows + tạo Release.
- Môi trường cloud chưa có .NET: `apt-get install -y dotnet-sdk-8.0`.
