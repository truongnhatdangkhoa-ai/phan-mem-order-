# Kế hoạch xây dựng phần mềm quản lý quán cà phê / quán ăn

Bản mẫu giao diện (20 màn hình) đã được duyệt trước khi viết code. Tài liệu này mô tả cách xây dựng.

## 1. Kiến trúc

| Thành phần | Lựa chọn | Lý do |
|---|---|---|
| Ngôn ngữ / nền tảng | **C# – .NET 8 (ASP.NET Core)** | Theo yêu cầu C#, chạy ổn định trên Windows |
| Cơ sở dữ liệu | **SQLite** (1 file `data/quan.db`) | Không cần cài SQL Server, sao lưu chỉ là chép 1 file |
| Giao diện thu ngân & quản trị | Trang web chạy trong trình duyệt (Chrome/Edge) trên máy quầy | Một giao diện dùng chung cho máy quầy, máy tính bảng, điện thoại nhân viên |
| Khách order / đặt bàn | Trang web trên điện thoại qua Wi-Fi quán, **không cần cài app** | Quét mã QR trên bàn là vào |
| Đóng gói | **1 file `QuanLyQuan.exe`** (self-contained, không cần cài .NET) | Chép sang máy là chạy |
| In ấn | In qua hộp thoại in của Windows, mẫu khổ 80mm | Dùng được mọi máy in nhiệt có driver Windows |
| Mã QR | Tạo ngay trong phần mềm (thư viện QRCoder), không cần Internet | QR bàn + QR chuyển khoản VietQR có sẵn số tiền |
| Excel | ClosedXML | Xuất báo cáo, nhập thực đơn từ file .xlsx |

Cách chạy: mở `QuanLyQuan.exe` → phần mềm chạy máy chủ nội bộ ở cổng 5000 và tự mở trình duyệt.
Điện thoại khách bắt cùng Wi-Fi, quét QR → mở `http://<IP máy quầy>:5000/m/<mã bàn>`.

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

## 6. Giới hạn của bản đầu

- In bằng hộp thoại in của Windows (chưa in thẳng ESC/POS không hỏi).
- Nhắn tin xác nhận đặt bàn: phần mềm soạn sẵn nội dung để sao chép gửi Zalo/SMS (chưa tích hợp dịch vụ gửi tự động có phí).
- Chạy trong mạng nội bộ của quán; muốn khách đặt bàn từ ngoài Internet cần thêm tên miền / mở cổng.
