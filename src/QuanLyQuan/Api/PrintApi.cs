using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;
using QuanLyQuan.Services;

namespace QuanLyQuan.Api;

public static class PrintApi
{
    static string H(string? s) => WebUtility.HtmlEncode(s ?? "");

    const string ReceiptCss = @"
*{box-sizing:border-box}body{margin:0;font-family:Arial,Helvetica,sans-serif;color:#000;background:#fff}
.r{width:72mm;margin:0 auto;padding:3mm 0;font-size:12.5px;line-height:1.35}
.c{text-align:center}.b{font-weight:700}.big{font-size:17px}.xl{font-size:22px}
.hr{border-top:1px dashed #000;margin:6px 0}.row{display:flex;justify-content:space-between;gap:6px}
table{width:100%;border-collapse:collapse}td,th{padding:2px 0;vertical-align:top;font-size:12.5px}th{text-align:left;border-bottom:1px solid #000}
.n{text-align:right;white-space:nowrap}.sm{font-size:11px}.qr{display:block;margin:6px auto;width:40mm;height:40mm;image-rendering:pixelated}
.page{page-break-after:always}.page:last-child{page-break-after:auto}
@page{size:80mm auto;margin:0}
@media screen{body{background:#eee}.r{background:#fff;margin:12px auto;padding:4mm;box-shadow:0 1px 4px rgba(0,0,0,.2)}.bar{position:sticky;top:0;background:#1C1B19;color:#fff;padding:10px;text-align:center;font-family:sans-serif}.bar button{font-size:15px;padding:8px 18px;margin:0 4px;border-radius:8px;border:0;cursor:pointer}}
@media print{.bar{display:none}}";

    static string Page(string title, string body, bool autoPrint = true, string css = ReceiptCss) =>
        $"<!doctype html><html lang=vi><head><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><title>{H(title)}</title><style>{css}</style></head><body>" +
        "<div class=bar><button onclick='window.print()'>In</button><button onclick='window.close()'>Đóng</button></div>" +
        body + (autoPrint ? "<script>window.addEventListener('load',()=>setTimeout(()=>window.print(),300))</script>" : "") + "</body></html>";

    public static void MapPrint(this WebApplication app)
    {
        app.MapGet("/print/invoice/{id:int}", async (int id, bool? temp, AppDb db) =>
        {
            var o = await db.Orders.FindAsync(id) ?? throw new ApiError("Không tìm thấy hoá đơn", 404);
            var s = await db.GetSettings();
            var items = await db.OrderItems.Where(i => i.OrderId == o.Id).OrderBy(i => i.Id).ToListAsync();
            var t = o.Status == "paid" ? new Totals(o.Subtotal, o.Discount, o.ServiceFee, o.Vat, o.Rounding, o.Total) : Calc.ComputeTotals(items, o, s);
            var sb = new StringBuilder("<div class=r>");
            sb.Append($"<div class='c b big'>{H(s.ShopName)}</div>");
            if (s.Address != "") sb.Append($"<div class=c>{H(s.Address)}</div>");
            if (s.Phone != "") sb.Append($"<div class=c>ĐT: {H(s.Phone)}</div>");
            sb.Append("<div class=hr></div>");
            bool isTemp = temp == true || o.Status != "paid";
            sb.Append($"<div class='c b big'>{(isTemp ? "PHIẾU TẠM TÍNH" : "HOÁ ĐƠN THANH TOÁN")}</div>");
            sb.Append($"<div class=row><span>Số: {H(o.Code)}</span><span>{H(o.TableName)}</span></div>");
            sb.Append($"<div class=row><span>Vào: {o.OpenedAt:HH:mm}</span><span>{(o.ClosedAt != null ? "Ra: " + o.ClosedAt.Value.ToString("HH:mm") : "In lúc: " + DateTime.Now.ToString("HH:mm"))}</span></div>");
            sb.Append($"<div class=row><span>Ngày: {(o.ClosedAt ?? DateTime.Now):dd/MM/yyyy}</span><span>{(o.Cashier != "" ? "TN: " + H(o.Cashier) : "")}</span></div>");
            sb.Append("<div class=hr></div><table><tr><th>Món</th><th class=n>SL</th><th class=n>Đ.giá</th><th class=n>T.tiền</th></tr>");
            foreach (var g in items.GroupBy(i => (i.Name, i.SizeName, i.Options, i.UnitPrice)))
            {
                var q = g.Sum(x => x.Qty);
                var extra = string.Join(", ", new[] { g.Key.SizeName, g.Key.Options }.Where(x => x != ""));
                sb.Append($"<tr><td>{H(g.Key.Name)}{(extra != "" ? $"<div class=sm>{H(extra)}</div>" : "")}</td><td class=n>{Calc.Qty(q)}</td><td class=n>{Calc.Num(g.Key.UnitPrice)}</td><td class=n>{Calc.Num((long)Math.Round(g.Key.UnitPrice * q))}</td></tr>");
            }
            sb.Append("</table><div class=hr></div>");
            sb.Append($"<div class=row><span>Tạm tính</span><span>{Calc.Num(t.Subtotal)}</span></div>");
            if (t.Discount > 0) sb.Append($"<div class=row><span>Giảm giá{(o.Member ? " thành viên" : "")}{(o.DiscountPct > 0 ? $" ({o.DiscountPct:0.#}%)" : "")}</span><span>−{Calc.Num(t.Discount)}</span></div>");
            if (t.ServiceFee > 0) sb.Append($"<div class=row><span>Phí dịch vụ ({s.ServicePct:0.#}%)</span><span>{Calc.Num(t.ServiceFee)}</span></div>");
            if (t.Vat > 0) sb.Append($"<div class=row><span>VAT ({s.VatPct:0.#}%)</span><span>{Calc.Num(t.Vat)}</span></div>");
            if (t.Rounding != 0) sb.Append($"<div class=row><span>Làm tròn</span><span>{(t.Rounding > 0 ? "+" : "−")}{Calc.Num(Math.Abs(t.Rounding))}</span></div>");
            sb.Append($"<div class='row b xl'><span>TỔNG CỘNG</span><span>{Calc.Money(t.Total)}</span></div>");
            if (o.Status == "paid")
            {
                var m = o.PayMethod switch { "cash" => "Tiền mặt", "transfer" => "Chuyển khoản", "card" => "Thẻ", _ => o.PayMethod };
                sb.Append($"<div class=row><span>Hình thức</span><span>{m}</span></div>");
                if (o.PayMethod == "cash" && o.CashGiven > 0)
                {
                    sb.Append($"<div class=row><span>Tiền khách đưa</span><span>{Calc.Num(o.CashGiven)}</span></div>");
                    sb.Append($"<div class=row><span>Tiền thối lại</span><span>{Calc.Num(o.CashGiven - o.Total)}</span></div>");
                }
            }
            var payload = Qr.VietQrForSettings(s, t.Total, $"{o.Code} {o.TableName}");
            if (payload != null && (o.Status != "paid" || o.PayMethod == "transfer"))
            {
                sb.Append("<div class=hr></div>");
                sb.Append($"<img class=qr src='{Qr.DataUri(payload, 5)}' alt='QR chuyển khoản'>");
                sb.Append($"<div class='c sm'>Quét để chuyển khoản {Calc.Money(t.Total)}<br>{H(s.BankName)} · {H(s.BankAccount)}<br>{H(s.BankOwner)}</div>");
            }
            sb.Append("<div class=hr></div><div class='c b'>Cảm ơn quý khách – hẹn gặp lại!</div>");
            if (s.Wifi != "") sb.Append($"<div class='c sm'>Wi-Fi: {H(s.Wifi)}</div>");
            sb.Append("</div>");
            return Results.Content(Page($"Hoá đơn {o.Code}", sb.ToString()), "text/html; charset=utf-8");
        }).Need();

        app.MapGet("/print/kitchen/{id:int}", async (int id, long? batch, AppDb db) =>
        {
            var o = await db.Orders.FindAsync(id) ?? throw new ApiError("Không tìm thấy hoá đơn", 404);
            var items = await db.OrderItems.Where(i => i.OrderId == o.Id && i.Status == "sent").ToListAsync();
            if (batch != null) items = items.Where(i => i.SentAt != null && Math.Abs(i.SentAt.Value.Ticks - batch.Value) < TimeSpan.TicksPerSecond).ToList();
            var sb = new StringBuilder();
            foreach (var st in items.GroupBy(i => i.Station).OrderBy(g => g.Key))
            {
                sb.Append("<div class='r page'>");
                sb.Append($"<div class='c b xl'>{(st.Key == "kitchen" ? "PHIẾU BẾP" : "PHIẾU PHA CHẾ")}</div>");
                sb.Append($"<div class='c b big'>{H(o.TableName)}</div>");
                sb.Append($"<div class=row><span>{H(o.Code)}</span><span>{DateTime.Now:HH:mm dd/MM}</span></div>");
                if (st.Any(i => i.Source == "qr")) sb.Append("<div class='c b'>(Khách gọi qua điện thoại)</div>");
                sb.Append("<div class=hr></div>");
                foreach (var i in st)
                {
                    var extra = string.Join(" · ", new[] { i.SizeName, i.Options, i.Note }.Where(x => x != ""));
                    sb.Append($"<div class='big'><b>{Calc.Qty(i.Qty)} ×</b> {H(i.Name)}</div>");
                    if (extra != "") sb.Append($"<div style='margin:0 0 6px 18px'>→ {H(extra)}</div>");
                }
                sb.Append("<div class=hr></div></div>");
            }
            if (sb.Length == 0) sb.Append("<div class=r><div class=c>Không có món nào để in.</div></div>");
            return Results.Content(Page($"Phiếu bếp {o.Code}", sb.ToString()), "text/html; charset=utf-8");
        }).Need();

        app.MapGet("/print/cancel/{id:int}", async (int id, AppDb db) =>
        {
            var c = await db.CancelLogs.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            var sb = new StringBuilder("<div class=r>");
            sb.Append("<div class='c b xl'>PHIẾU BÁO HUỶ MÓN</div>");
            sb.Append($"<div class='c b big'>{H(c.TableName)}</div>");
            sb.Append($"<div class=row><span>{H(c.OrderCode)}</span><span>{c.Time:HH:mm dd/MM}</span></div><div class=hr></div>");
            sb.Append($"<div class=big>{H(c.ItemsText)}</div><div class=hr></div>");
            sb.Append($"<div>Lý do: <b>{H(c.Reason)}</b>{(c.Note != "" ? " – " + H(c.Note) : "")}</div>");
            sb.Append($"<div>Người huỷ: {H(c.ByName)}{(c.Approver != "" ? " · Duyệt: " + H(c.Approver) : "")}</div>");
            sb.Append("<div class=hr></div><div class='c b'>NGƯNG LÀM CÁC MÓN TRÊN</div></div>");
            return Results.Content(Page("Phiếu huỷ", sb.ToString()), "text/html; charset=utf-8");
        }).Need();

        app.MapGet("/print/qr-tables", async (int? areaId, int? tableId, AppDb db) =>
        {
            var s = await db.GetSettings();
            var baseUrl = Net.BaseUrl(s);
            var q = db.Tables.Where(t => t.Active);
            if (areaId != null) q = q.Where(t => t.AreaId == areaId);
            if (tableId != null) q = q.Where(t => t.Id == tableId);
            var tables = await q.OrderBy(t => t.AreaId).ThenBy(t => t.Sort).ToListAsync();
            var areas = await db.Areas.ToDictionaryAsync(a => a.Id, a => a.Name);
            var css = @"*{box-sizing:border-box}body{margin:0;font-family:Arial,sans-serif}.grid{display:grid;grid-template-columns:repeat(3,1fr);gap:8mm;padding:8mm}
.card{border:2px solid #000;border-radius:4mm;padding:5mm;text-align:center;page-break-inside:avoid}.card img{width:48mm;height:48mm;image-rendering:pixelated}
.t{font-size:22px;font-weight:700}.s{font-size:13px}.u{font-size:9px;color:#333;word-break:break-all}
@page{size:A4;margin:6mm}@media print{.bar{display:none}}.bar{position:sticky;top:0;background:#1C1B19;color:#fff;padding:10px;text-align:center}.bar button{font-size:15px;padding:8px 18px;border-radius:8px;border:0}";
            var sb = new StringBuilder();
            sb.Append($"<div style='padding:8px 8mm;font-size:13px'>Địa chỉ trong mã QR: <b>{H(baseUrl)}</b> – điện thoại khách phải bắt cùng Wi-Fi với máy này. Nếu IP máy thay đổi, sửa trong Cài đặt rồi in lại.</div><div class=grid>");
            foreach (var t in tables)
            {
                var url = $"{baseUrl}/m/{t.Token}";
                sb.Append($"<div class=card><div class=s>{H(s.ShopName)}</div><div class=t>{H(t.Name)}</div><div class=s>{H(areas.GetValueOrDefault(t.AreaId, ""))}</div><img src='{Qr.DataUri(url, 6)}' alt='QR {H(t.Name)}'><div class=s><b>Quét mã để xem menu & gọi món</b><br>Không cần cài app</div><div class=u>{H(url)}</div></div>");
            }
            sb.Append("</div>");
            return Results.Content(Page("Mã QR các bàn", sb.ToString(), false, css), "text/html; charset=utf-8");
        }).Need();

        app.MapGet("/print/booking-qr", async (AppDb db) =>
        {
            var s = await db.GetSettings();
            var url = $"{Net.BaseUrl(s)}/dat-ban";
            var css = "body{font-family:Arial,sans-serif;text-align:center;padding:20mm}img{width:70mm;image-rendering:pixelated}.bar{display:none}h1{margin:0 0 6mm}";
            return Results.Content(Page("QR đặt bàn", $"<h1>{H(s.ShopName)}</h1><h2>Quét mã để đặt bàn trước</h2><img src='{Qr.DataUri(url, 8)}'><p>{H(url)}</p>", false, css), "text/html; charset=utf-8");
        }).Need();

        app.MapGet("/print/forecast", async (DateTime? date, double? buffer, AppDb db) =>
        {
            var f = await Reports.Forecast(db, (date ?? DateTime.Today.AddDays(1)).Date, buffer);
            var s = await db.GetSettings();
            var sb = new StringBuilder("<div class=r>");
            sb.Append($"<div class='c b big'>DANH SÁCH ĐI CHỢ</div><div class=c>{H(s.ShopName)} · cho {Reports.DayName(f.Date)} {f.Date:dd/MM/yyyy}</div><div class=hr></div>");
            foreach (var g in f.Rows.Where(r => r.Buy > 0).GroupBy(r => r.Supplier))
            {
                sb.Append($"<div class=b>{H(g.Key == "" ? "Khác" : g.Key)}</div><table>");
                foreach (var r in g) sb.Append($"<tr><td>☐ {H(r.Name)}</td><td class=n>{H(r.BuyText)}</td><td class=n>{Calc.Num(r.Cost)}</td></tr>");
                sb.Append("</table><div class=hr></div>");
            }
            sb.Append($"<div class='row b big'><span>Ước tính</span><span>{Calc.Money(f.TotalCost)}</span></div></div>");
            return Results.Content(Page("Danh sách đi chợ", sb.ToString()), "text/html; charset=utf-8");
        }).Need();
    }
}
