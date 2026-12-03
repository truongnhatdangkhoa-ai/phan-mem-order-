# Kế hoạch xây dựng phần mềm quản lý quán cà phê / quán ăn

Bản mẫu giao diện (20 màn hình) đã được duyệt trước khi viết code. Tài liệu này mô tả cách xây dựng.

## 1. Kiến trúc (bản 2 – ứng dụng Windows C#, theo mô hình repo `kholanh-csharp`)

| Thành phần | Lựa chọn | Lý do |
|---|---|---|
| Ngôn ngữ / nền tảng | **C# – .NET 8** | Theo yêu cầu C# |
| Giao diện thu ngân & quản trị | **Ứng dụng Windows Avalonia** (cửa sổ, nút, bảng, hộp thoại – viết bằng code) | App thật trên máy quầy, không mở trình duyệt |
| Cơ sở dữ liệu | **SQLite** (`data/quan.db`), EF Core, tự thêm cột khi nâng cấp | Không cần cài SQL Server, sao lưu = chép 1 file |
| Khách order / đặt bàn | Máy chủ nhỏ chạy NGẦM trong app (ASP.NET Core) phục vụ trang web cho điện thoại khách | Khách không phải cài app, chỉ quét QR |
| In | In thẳng ra máy in Windows (System.Drawing.Printing), khổ 80mm; máy in hoá đơn / bếp / pha chế riêng | Dùng được mọi máy in nhiệt có driver Windows |
| Mã QR | QRCoder, VietQR (chuẩn NAPAS) tự điền số tiền | Không cần Internet |
| Excel | ClosedXML | Xuất báo cáo, nhập thực đơn |
| Đóng gói | **1 file `QuanLyQuan.exe`** self-contained | Chép sang máy là chạy |
| Kiểm thử | xUnit (lõi + máy chủ điện thoại), công cụ chụp màn hình headless, tự kiểm `--tu-kiem` trên Windows (GitHub Actions) | Mỗi lần sửa đều kiểm tra lại |

Dự án: `src/QuanLyQuan.Core` (lõi), `src/QuanLyQuan.Server` (trang điện thoại), `src/QuanLyQuan.App` (app Windows),
`tests/QuanLyQuan.Tests`, `tools/Screenshots`.

## 2. Dữ liệu chính

- **Cài đặt quán**: thông tin quán, VAT, phí dịch vụ, làm tròn, giảm giá thành viên, ngân hàng VietQR, tuỳ chọn order QR/đặt bàn.
- **Khu vực, bàn** (mỗi bàn có mã QR riêng).
- **Nhóm món, món, size (cộng tiền), topping/tuỳ chọn**, nơi làm món (bếp / pha chế), hiện trên menu QR, tạm hết.
- **Nhân viên**: vai trò, mã PIN, quyền, lương theo giờ, lịch ca, chấm công.
- **Hoá đơn (order)** + **dòng món** (trạng thái: chưa gửi / đã gửi bếp / đã huỷ), **order điện thoại**, **nhật ký huỷ**.
- **Đặt bàn** (chờ xác nhận → đã xác nhận → đã đến / không đến / huỷ).
- **Nguyên liệu, nhà cung cấp, phiếu nhập kho, định lượng món, sổ biến động kho** (nhập, bán, huỷ, kiểm kho).
- **Chi phí** cố định hàng tháng và phát sinh.

## 3. Các module (khớp với 20 màn mẫu)

1. Đăng nhập bằng PIN + chấm công vào/ra ca.
2. Sơ đồ bàn theo khu vực (trống / có khách / chờ tính tiền / đặt trước) + cột "Order từ điện thoại".
3. Gọi món: tìm theo tên/mã, nhóm món, size, topping, ghi chú, gửi bếp (in phiếu theo bếp/pha chế), chuyển bàn, gộp bàn, tách món sang bàn khác.
4. Thanh toán: giảm giá, VAT, phí dịch vụ, làm tròn, tiền mặt/chuyển khoản QR/thẻ, tiền thối, in hoá đơn 80mm có QR VietQR.
5. Huỷ món / huỷ đơn: bắt buộc lý do; món đã gửi bếp cần quyền hoặc PIN quản lý; in phiếu báo huỷ; nhật ký huỷ.
6. Điện thoại: menu QR → giỏ → gửi order → theo dõi trạng thái → tự huỷ khi quán chưa xác nhận.
7. Đặt bàn: trang đặt bàn online + quản lý đặt bàn (gán bàn, xác nhận, khách đến → mở bàn, không đến). Sơ đồ bàn hiện "Đặt trước".
8. Quản trị thực đơn & giá (nhập/xuất Excel), cài đặt quán, in QR tất cả bàn, sao lưu dữ liệu.
9. Nhân viên: danh sách, quyền, lịch ca, chấm công, bảng lương.
10. Kho nguyên liệu: tồn kho, cảnh báo sắp hết, nhập kho, xuất huỷ, kiểm kho, nhà cung cấp.
11. Định lượng món → tự tính giá vốn, % lãi; bán món tự trừ kho.
12. Sản lượng trong ngày: món đã bán, nguyên liệu dùng theo công thức so với thực tế (hao hụt).
13. Dự trù ngày mai: trung bình cùng thứ 4 tuần gần nhất + khách đặt bàn + % dự phòng → danh sách cần mua.
14. Báo cáo doanh thu (bảng số, không biểu đồ), lợi nhuận theo ngày/tháng, sổ chi phí. Xuất Excel.

## 4. Quy tắc tính toán

- Tạm tính = Σ (đơn giá + size + topping) × số lượng (không tính món đã huỷ).
- Giảm giá (% hoặc số tiền) → phí dịch vụ % → VAT % → làm tròn (500đ / 1.000đ / không).
- Giá vốn món = Σ định lượng × giá nhập gần nhất; chốt tại thời điểm thanh toán.
- Thanh toán → trừ kho theo định lượng. Món đã gửi bếp rồi huỷ → ghi hao hụt.
- Kiểm kho: chênh lệch giữa tồn trên sổ và tồn thực tế = hao hụt.
- Lợi nhuận ròng = Doanh thu − Giá vốn − Hao hụt − Lương (giờ công × lương giờ) − Chi phí cố định (chia đều theo ngày) − Chi phát sinh.

## 5. Các bước thực hiện

1. Khung dự án, CSDL, dữ liệu mẫu ban đầu (thực đơn, bàn, nguyên liệu, định lượng như bản mẫu).
2. API cho từng module.
3. Giao diện thu ngân/quản trị, trang điện thoại, mẫu in.
4. Kiểm thử tự động (xUnit gọi API thật + chạy trình duyệt tự động bấm qua các luồng chính).
5. Đóng gói `QuanLyQuan.exe` cho Windows 64-bit, viết hướng dẫn sử dụng.

## 6. Giới hạn

- Nhắn tin xác nhận đặt bàn: phần mềm soạn sẵn nội dung để sao chép gửi Zalo/SMS (chưa tích hợp dịch vụ gửi tự động có phí).
- Chạy trong mạng nội bộ của quán; muốn khách đặt bàn từ ngoài Internet cần thêm tên miền / mở cổng.
