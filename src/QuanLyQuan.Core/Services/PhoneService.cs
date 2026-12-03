using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;

namespace QuanLyQuan.Services;

public record CustomerOrderView(MobileOrder Order, List<PhoneStored> Lines, bool CanCancel);

/// <summary>Khách gọi món bằng điện thoại (quét QR trên bàn).</summary>
public static class PhoneService
{
    public static DiningTable TableByToken(AppDb db, string token)
        => db.Tables.FirstOrDefault(t => t.Token == token && t.Active) ?? throw new BusinessException("Mã QR không hợp lệ hoặc bàn đã bị xoá. Vui lòng gọi nhân viên.", 404);

    public static string PlaceOrder(AppDb db, string token, List<PhoneLine> items, string? note, string? payPref, string clientKey)
    {
        var t = TableByToken(db, token);
        var s = db.GetSettings();
        if (!s.QrOrderEnabled) throw new BusinessException("Quán đang tạm tắt gọi món qua điện thoại. Vui lòng gọi nhân viên.");
        if (string.IsNullOrWhiteSpace(clientKey) || clientKey.Length < 8) throw new BusinessException("Thiếu mã thiết bị");
        if (items == null || items.Count == 0) throw new BusinessException("Giỏ món đang trống");
        if (items.Count > 40) throw new BusinessException("Quá nhiều món trong một lần gửi");
        if (db.MobileOrders.Count(m => m.ClientKey == clientKey && m.CreatedAt > DateTime.Now.AddMinutes(-2)) >= 5) throw new BusinessException("Bạn gửi quá nhanh, vui lòng đợi một chút");
        long total = 0;
        var stored = new List<PhoneStored>();
        foreach (var l in items)
        {
            if (l.Qty <= 0 || l.Qty > 50 || l.Qty != Math.Floor(l.Qty)) throw new BusinessException("Số lượng không hợp lệ");
            var (item, size, opts, price) = OrderService.ResolveLine(db, l.MenuItemId, l.SizeId, l.OptionIds);
            if (!item.ShowOnQr) throw new BusinessException($"Món {item.Name} không gọi qua điện thoại được");
            var n = (l.Note ?? "").Trim(); if (n.Length > 120) n = n[..120];
            total += price * (long)l.Qty;
            stored.Add(new PhoneStored(item.Id, size?.Id, opts.Select(o => o.Id).ToList(), l.Qty, n, item.Name, size?.Name ?? "", string.Join(", ", opts.Select(o => o.Name)), price));
        }
        var noteAll = (note ?? "").Trim(); if (noteAll.Length > 300) noteAll = noteAll[..300];
        var m = new MobileOrder
        {
            Code = db.NextCode("QR"), TableId = t.Id, TableName = t.Name, Note = noteAll, PayPref = payPref == "transfer" ? "transfer" : "counter",
            ItemsJson = JsonSerializer.Serialize(stored, OrderService.Json), Total = total, ClientKey = clientKey
        };
        db.MobileOrders.Add(m);
        db.SaveChanges();
        if (s.QrAutoAccept) OrderService.AcceptMobile(db, m.Id, "Tự động (QR)");
        return m.Code;
    }

    public static List<CustomerOrderView> MyOrders(AppDb db, string token, string key)
    {
        var t = TableByToken(db, token);
        var s = db.GetSettings();
        return db.MobileOrders.AsNoTracking().Where(m => m.TableId == t.Id && m.ClientKey == key && m.CreatedAt > DateTime.Now.AddHours(-12)).OrderByDescending(m => m.CreatedAt).ToList()
            .Select(m => new CustomerOrderView(m, JsonSerializer.Deserialize<List<PhoneStored>>(m.ItemsJson, OrderService.Json) ?? new(), s.CustomerCanCancel && m.Status == "pending")).ToList();
    }

    public static void CustomerCancel(AppDb db, string token, string code, string key, string? reason)
    {
        var t = TableByToken(db, token);
        var s = db.GetSettings();
        var m = db.MobileOrders.FirstOrDefault(x => x.Code == code && x.TableId == t.Id && x.ClientKey == key) ?? throw new BusinessException("Không tìm thấy đơn", 404);
        if (!s.CustomerCanCancel) throw new BusinessException("Quán không cho tự huỷ, vui lòng gọi nhân viên");
        if (m.Status != "pending") throw new BusinessException("Quán đã xác nhận đơn nên không tự huỷ được. Vui lòng gọi nhân viên.");
        m.Status = "cancelled"; m.Reason = string.IsNullOrWhiteSpace(reason) ? "Khách huỷ" : reason!;
        var lines = JsonSerializer.Deserialize<List<PhoneStored>>(m.ItemsJson, OrderService.Json) ?? new();
        db.CancelLogs.Add(new CancelLog
        {
            OrderCode = m.Code, TableName = t.Name, Amount = m.Total, Reason = m.Reason, ByName = "Khách (điện thoại)", Source = "phone",
            ItemsText = string.Join(", ", lines.Select(i => $"{Calc.Qty(i.Qty)} {i.Name}"))
        });
        db.SaveChanges();
    }
}
