using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;

namespace QuanLyQuan.Services;

public enum PKind { Text, Row, Rule, Qr, Gap }
public enum PAlign { Left, Center, Right }

/// <summary>Một dòng trên phiếu in khổ 80mm. Row = chữ trái + chữ phải; Size = cỡ chữ tương đối (1 = thường).</summary>
public record PLine(PKind Kind, string Left = "", string Right = "", bool Bold = false, double Size = 1, PAlign Align = PAlign.Left, string? QrText = null)
{
    public static PLine T(string text, bool bold = false, double size = 1, PAlign align = PAlign.Left) => new(PKind.Text, text, "", bold, size, align);
    public static PLine C(string text, bool bold = false, double size = 1) => new(PKind.Text, text, "", bold, size, PAlign.Center);
    public static PLine R(string left, string right, bool bold = false, double size = 1) => new(PKind.Row, left, right, bold, size);
    public static PLine Rule() => new(PKind.Rule);
    public static PLine Gap() => new(PKind.Gap);
    public static PLine Qr(string payload) => new(PKind.Qr, QrText: payload);
}

/// <summary>Phiếu cần in. Role: receipt (máy in hoá đơn) | kitchen (bếp) | bar (pha chế).</summary>
public record PrintDoc(string Title, string Role, List<PLine> Lines);
public record QrCard(string Shop, string Table, string Area, string Url);

/// <summary>Tạo nội dung hoá đơn, phiếu bếp, phiếu huỷ, danh sách đi chợ.</summary>
public static class PrintDocs
{
    public static PrintDoc Invoice(AppDb db, int orderId, bool temp = false)
    {
        var v = OrderService.View(db, orderId);
        var o = v.Order; var s = v.Settings; var t = v.Totals;
        var L = new List<PLine> { PLine.C(s.ShopName, true, 1.4) };
        if (s.Address != "") L.Add(PLine.C(s.Address));
        if (s.Phone != "") L.Add(PLine.C("ĐT: " + s.Phone));
        L.Add(PLine.Rule());
        bool isTemp = temp || o.Status != "paid";
        L.Add(PLine.C(isTemp ? "PHIẾU TẠM TÍNH" : "HOÁ ĐƠN THANH TOÁN", true, 1.3));
        L.Add(PLine.R("Số: " + o.Code, o.TableName));
        L.Add(PLine.R($"Vào: {o.OpenedAt:HH:mm}", o.ClosedAt != null ? $"Ra: {o.ClosedAt:HH:mm}" : $"In lúc: {DateTime.Now:HH:mm}"));
        L.Add(PLine.R($"Ngày: {(o.ClosedAt ?? DateTime.Now):dd/MM/yyyy}", o.Cashier != "" ? "TN: " + o.Cashier : ""));
        L.Add(PLine.Rule());
        foreach (var g in v.Items.GroupBy(i => (i.Name, i.SizeName, i.Options, i.UnitPrice)))
        {
            var q = g.Sum(x => x.Qty);
            L.Add(PLine.R(g.Key.Name, Calc.Num((long)Math.Round(g.Key.UnitPrice * q)), true));
            var extra = string.Join(", ", new[] { g.Key.SizeName, g.Key.Options }.Where(x => x != ""));
            L.Add(PLine.R($"   {Calc.Qty(q)} x {Calc.Num(g.Key.UnitPrice)}{(extra != "" ? "  · " + extra : "")}", "", false, 0.9));
        }
        L.Add(PLine.Rule());
        L.Add(PLine.R("Tạm tính", Calc.Num(t.Subtotal)));
        if (t.Discount > 0) L.Add(PLine.R($"Giảm giá{(o.Member ? " thành viên" : "")}{(o.DiscountPct > 0 ? $" ({o.DiscountPct:0.#}%)" : "")}", "−" + Calc.Num(t.Discount)));
        if (t.ServiceFee > 0) L.Add(PLine.R($"Phí dịch vụ ({s.ServicePct:0.#}%)", Calc.Num(t.ServiceFee)));
        if (t.Vat > 0) L.Add(PLine.R($"VAT ({s.VatPct:0.#}%)", Calc.Num(t.Vat)));
        if (t.Rounding != 0) L.Add(PLine.R("Làm tròn", (t.Rounding > 0 ? "+" : "−") + Calc.Num(Math.Abs(t.Rounding))));
        L.Add(PLine.R("TỔNG CỘNG", Calc.Money(t.Total), true, 1.4));
        if (o.Status == "paid")
        {
            L.Add(PLine.R("Hình thức", o.PayMethod switch { "cash" => "Tiền mặt", "transfer" => "Chuyển khoản", "card" => "Thẻ", _ => o.PayMethod }));
            if (o.PayMethod == "cash" && o.CashGiven > 0)
            {
                L.Add(PLine.R("Tiền khách đưa", Calc.Num(o.CashGiven)));
                L.Add(PLine.R("Tiền thối lại", Calc.Num(o.CashGiven - o.Total)));
            }
        }
        var payload = Qr.VietQrForSettings(s, t.Total, $"{o.Code} {o.TableName}");
        if (payload != null && (o.Status != "paid" || o.PayMethod == "transfer"))
        {
            L.Add(PLine.Rule());
            L.Add(PLine.Qr(payload));
            L.Add(PLine.C($"Quét để chuyển khoản {Calc.Money(t.Total)}", false, 0.9));
            L.Add(PLine.C($"{s.BankName} · {s.BankAccount}", false, 0.9));
            L.Add(PLine.C(s.BankOwner, false, 0.9));
        }
        L.Add(PLine.Rule());
        L.Add(PLine.C("Cảm ơn quý khách – hẹn gặp lại!", true));
        if (s.Wifi != "") L.Add(PLine.C("Wi-Fi: " + s.Wifi, false, 0.9));
        return new PrintDoc($"Hoá đơn {o.Code}", "receipt", L);
    }

    /// <summary>Phiếu bếp / pha chế cho các món gửi cùng lúc (batch = mốc gửi; null = mọi món đã gửi).</summary>
    public static List<PrintDoc> Kitchen(AppDb db, int orderId, DateTime? batch)
    {
        var o = db.Orders.AsNoTracking().First(x => x.Id == orderId);
        var items = db.OrderItems.AsNoTracking().Where(i => i.OrderId == orderId && i.Status == "sent").ToList();
        if (batch != null) items = items.Where(i => i.SentAt != null && Math.Abs((i.SentAt.Value - batch.Value).TotalSeconds) < 1).ToList();
        var docs = new List<PrintDoc>();
        foreach (var st in items.GroupBy(i => i.Station).OrderBy(g => g.Key))
        {
            var L = new List<PLine>
            {
                PLine.C(st.Key == "kitchen" ? "PHIẾU BẾP" : "PHIẾU PHA CHẾ", true, 1.5),
                PLine.C(o.TableName, true, 1.3),
                PLine.R(o.Code, DateTime.Now.ToString("HH:mm dd/MM")),
            };
            if (st.Any(i => i.Source == "qr")) L.Add(PLine.C("(Khách gọi qua điện thoại)", true));
            L.Add(PLine.Rule());
            foreach (var i in st)
            {
                L.Add(PLine.T($"{Calc.Qty(i.Qty)} x {i.Name}", true, 1.3));
                var extra = string.Join(" · ", new[] { i.SizeName, i.Options, i.Note }.Where(x => x != ""));
                if (extra != "") L.Add(PLine.T("   → " + extra, false, 1.1));
            }
            L.Add(PLine.Rule());
            docs.Add(new PrintDoc($"{(st.Key == "kitchen" ? "Phiếu bếp" : "Phiếu pha chế")} {o.Code}", st.Key == "kitchen" ? "kitchen" : "bar", L));
        }
        return docs;
    }

    public static PrintDoc CancelTicket(AppDb db, int logId)
    {
        var c = db.CancelLogs.AsNoTracking().First(x => x.Id == logId);
        var L = new List<PLine>
        {
            PLine.C("PHIẾU BÁO HUỶ MÓN", true, 1.5), PLine.C(c.TableName, true, 1.3), PLine.R(c.OrderCode, c.Time.ToString("HH:mm dd/MM")), PLine.Rule(),
            PLine.T(c.ItemsText, true, 1.2), PLine.Rule(),
            PLine.T($"Lý do: {c.Reason}{(c.Note != "" ? " – " + c.Note : "")}"),
            PLine.T($"Người huỷ: {c.ByName}{(c.Approver != "" ? " · Duyệt: " + c.Approver : "")}"),
            PLine.Rule(), PLine.C("NGƯNG LÀM CÁC MÓN TRÊN", true),
        };
        return new PrintDoc("Phiếu huỷ " + c.OrderCode, "kitchen", L);
    }

    public static PrintDoc ShoppingList(AppDb db, DateTime date, double? buffer)
    {
        var f = Reports.Forecast(db, date, buffer);
        var s = db.GetSettings();
        var L = new List<PLine> { PLine.C("DANH SÁCH ĐI CHỢ", true, 1.3), PLine.C($"{s.ShopName} · cho {Reports.DayName(f.Date)} {f.Date:dd/MM/yyyy}"), PLine.Rule() };
        foreach (var g in f.Rows.Where(r => r.Buy > 0).GroupBy(r => r.Supplier))
        {
            L.Add(PLine.T(g.Key == "" ? "Khác" : g.Key, true));
            foreach (var r in g) L.Add(PLine.R($"[ ] {r.Name}  {r.BuyText}", Calc.Num(r.Cost)));
            L.Add(PLine.Rule());
        }
        L.Add(PLine.R("Ước tính", Calc.Money(f.TotalCost), true, 1.2));
        return new PrintDoc("Danh sách đi chợ", "receipt", L);
    }

    public static List<QrCard> TableQrCards(AppDb db, int? areaId = null, int? tableId = null)
    {
        var s = db.GetSettings();
        var baseUrl = Net.BaseUrl(s);
        var areas = db.Areas.ToDictionary(a => a.Id, a => a.Name);
        return db.Tables.Where(t => t.Active && (areaId == null || t.AreaId == areaId) && (tableId == null || t.Id == tableId)).OrderBy(t => t.AreaId).ThenBy(t => t.Sort).ToList()
            .Select(t => new QrCard(s.ShopName, t.Name, areas.GetValueOrDefault(t.AreaId, ""), $"{baseUrl}/m/{t.Token}")).ToList();
    }
}
