using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;
using QuanLyQuan.Services;

namespace QuanLyQuan.Api;

public record PhoneOrderReq(List<PhoneLine> Items, string? Note, string? PayPref, string ClientKey);
public record PhoneCancelReq(string Key, string? Reason);
public record PhoneCallReq(string? Note);
public record BookingReq(string Date, string Time, int People, string Name, string Phone, string? Note);
public record BookingCancelReq(string Phone);
public record ResvReq(string? Date, string? Time, int? People, string? Name, string? Phone, string? Note, List<int>? TableIds, long? Deposit, string? Source);
public record StatusReq(string Status);
public record PhoneStored(int MenuItemId, int? SizeId, List<int> OptionIds, double Qty, string Note, string Name, string Size, string Options, long Price);

public static class PhoneApi
{
    static async Task<DiningTable> TableByToken(AppDb db, string token)
        => await db.Tables.FirstOrDefaultAsync(t => t.Token == token && t.Active) ?? throw new ApiError("Mã QR không hợp lệ hoặc bàn đã bị xoá. Vui lòng gọi nhân viên.", 404);

    public static void MapPhone(this WebApplication app)
    {
        app.MapGet("/api/m/{token}", async (string token, AppDb db) =>
        {
            var t = await TableByToken(db, token);
            var s = await db.GetSettings();
            var cats = await db.Categories.OrderBy(c => c.Sort).ToListAsync();
            var items = await db.MenuItems.Where(i => i.Active && i.ShowOnQr).OrderBy(i => i.Sort).ToListAsync();
            var sizes = await db.Sizes.OrderBy(x => x.Sort).ToListAsync();
            var opts = await db.Options.ToListAsync();
            return Results.Ok(new
            {
                shopName = s.ShopName, tableName = t.Name, enabled = s.QrOrderEnabled, canCancel = s.CustomerCanCancel,
                hasBank = !string.IsNullOrWhiteSpace(s.BankAccount),
                categories = cats.Where(c => items.Any(i => i.CategoryId == c.Id)),
                items = items.Select(i => new
                {
                    i.Id, i.CategoryId, i.Name, i.Price, i.OutOfStock, i.Image,
                    sizes = sizes.Where(x => x.MenuItemId == i.Id).Select(x => new { x.Id, x.Name, x.Extra }),
                    options = opts.Where(o => o.MenuItemId == i.Id).Select(o => new { o.Id, o.Name, o.Extra })
                })
            });
        });

        app.MapPost("/api/m/{token}/orders", async (string token, PhoneOrderReq req, AppDb db) =>
        {
            var t = await TableByToken(db, token);
            var s = await db.GetSettings();
            if (!s.QrOrderEnabled) throw new ApiError("Quán đang tạm tắt gọi món qua điện thoại. Vui lòng gọi nhân viên.");
            if (string.IsNullOrWhiteSpace(req.ClientKey) || req.ClientKey.Length < 8) throw new ApiError("Thiếu mã thiết bị");
            if (req.Items == null || req.Items.Count == 0) throw new ApiError("Giỏ món đang trống");
            if (req.Items.Count > 40) throw new ApiError("Quá nhiều món trong một lần gửi");
            var recent = await db.MobileOrders.CountAsync(m => m.ClientKey == req.ClientKey && m.CreatedAt > DateTime.Now.AddMinutes(-2));
            if (recent >= 5) throw new ApiError("Bạn gửi quá nhanh, vui lòng đợi một chút");
            long total = 0;
            var stored = new List<PhoneStored>();
            foreach (var l in req.Items)
            {
                if (l.Qty <= 0 || l.Qty > 50 || l.Qty != Math.Floor(l.Qty)) throw new ApiError("Số lượng không hợp lệ");
                var (item, size, opts, price) = await PosApi.ResolveLine(db, l.MenuItemId, l.SizeId, l.OptionIds);
                if (!item.ShowOnQr) throw new ApiError($"Món {item.Name} không gọi qua điện thoại được");
                var note = (l.Note ?? "").Trim();
                if (note.Length > 120) note = note[..120];
                total += price * (long)l.Qty;
                stored.Add(new PhoneStored(item.Id, size?.Id, opts.Select(o => o.Id).ToList(), l.Qty, note, item.Name, size?.Name ?? "", string.Join(", ", opts.Select(o => o.Name)), price));
            }
            var noteAll = (req.Note ?? "").Trim();
            if (noteAll.Length > 300) noteAll = noteAll[..300];
            var m = new MobileOrder
            {
                Code = await db.NextCode("QR"), TableId = t.Id, TableName = t.Name, Note = noteAll,
                PayPref = req.PayPref == "transfer" ? "transfer" : "counter",
                ItemsJson = JsonSerializer.Serialize(stored, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }),
                Total = total, ClientKey = req.ClientKey
            };
            db.MobileOrders.Add(m);
            await db.SaveChangesAsync();
            if (s.QrAutoAccept) await PosApi.AcceptMobile(db, m.Id, "Tự động (QR)");
            return Results.Ok(new { code = m.Code });
        });

        app.MapGet("/api/m/{token}/orders", async (string token, string key, AppDb db) =>
        {
            var t = await TableByToken(db, token);
            var s = await db.GetSettings();
            var list = await db.MobileOrders.Where(m => m.TableId == t.Id && m.ClientKey == key && m.CreatedAt > DateTime.Now.AddHours(-12)).OrderByDescending(m => m.CreatedAt).ToListAsync();
            return Results.Ok(list.Select(m => new
            {
                m.Code, m.Status, m.CreatedAt, m.Total, m.Reason, m.Note, m.PayPref,
                items = JsonSerializer.Deserialize<List<JsonElement>>(m.ItemsJson),
                canCancel = s.CustomerCanCancel && m.Status == "pending",
                qr = m.PayPref == "transfer" && m.Status != "cancelled" && m.Status != "rejected" ? QrFor(s, m.Total, $"{t.Name} {m.Code}") : null,
                bank = m.PayPref == "transfer" ? new { s.BankName, s.BankAccount, s.BankOwner } : null
            }));
        });

        app.MapPost("/api/m/{token}/orders/{code}/cancel", async (string token, string code, PhoneCancelReq req, AppDb db) =>
        {
            var t = await TableByToken(db, token);
            var s = await db.GetSettings();
            var m = await db.MobileOrders.FirstOrDefaultAsync(x => x.Code == code && x.TableId == t.Id && x.ClientKey == req.Key) ?? throw new ApiError("Không tìm thấy đơn", 404);
            if (!s.CustomerCanCancel) throw new ApiError("Quán không cho tự huỷ, vui lòng gọi nhân viên");
            if (m.Status != "pending") throw new ApiError("Quán đã xác nhận đơn nên không tự huỷ được. Vui lòng gọi nhân viên.");
            m.Status = "cancelled"; m.Reason = string.IsNullOrWhiteSpace(req.Reason) ? "Khách huỷ" : req.Reason!;
            var items = JsonSerializer.Deserialize<List<JsonElement>>(m.ItemsJson) ?? new();
            db.CancelLogs.Add(new CancelLog
            {
                OrderCode = m.Code, TableName = t.Name, Amount = m.Total, Reason = m.Reason, ByName = "Khách (điện thoại)", Source = "phone",
                ItemsText = string.Join(", ", items.Select(i => $"{i.GetProperty("qty").GetDouble()} {i.GetProperty("name").GetString()}"))
            });
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });

        app.MapPost("/api/m/{token}/call", async (string token, PhoneCallReq req, AppDb db, CallBell bell) =>
        {
            var t = await TableByToken(db, token);
            bell.Ring(t.Name, (req.Note ?? "").Trim());
            return Results.Ok(new { ok = true });
        });
    }

    static string? QrFor(ShopSettings s, long amount, string info)
    {
        var payload = Qr.VietQrForSettings(s, amount, info);
        return payload == null ? null : Qr.DataUri(payload, 6);
    }

    // ================= ĐẶT BÀN =================
    static readonly string[] Slots = { "07:00", "08:00", "09:00", "10:00", "11:00", "11:30", "12:00", "13:00", "17:00", "17:30", "18:00", "18:30", "19:00", "19:30", "20:00", "20:30" };

    static DateTime ParseDT(string date, string time)
    {
        if (!DateTime.TryParseExact($"{date} {time}", "yyyy-MM-dd HH:mm", null, System.Globalization.DateTimeStyles.None, out var dt))
            throw new ApiError("Ngày giờ không hợp lệ");
        return dt;
    }

    static object ResvDto(Reservation r, Dictionary<int, string> tableNames) => new
    {
        r.Id, r.Code, time = r.Time, r.People, r.Name, r.Phone, r.Note, r.Source, r.Status, r.Deposit, r.CreatedAt, r.OrderId,
        tableIds = r.TableIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList(),
        tables = string.Join(" + ", r.TableIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(id => tableNames.GetValueOrDefault(int.Parse(id), "?")))
    };

    public static void MapBooking(this WebApplication app)
    {
        app.MapGet("/api/booking/info", async (string? date, AppDb db) =>
        {
            var s = await db.GetSettings();
            var day = DateTime.TryParse(date, out var d) ? d.Date : DateTime.Today;
            var seats = await db.Tables.Where(t => t.Active).SumAsync(t => t.Seats);
            var resv = await db.Reservations.Where(r => r.Time >= day && r.Time < day.AddDays(1) && (r.Status == "pending" || r.Status == "confirmed")).ToListAsync();
            var slots = Slots.Select(t =>
            {
                var dt = ParseDT(day.ToString("yyyy-MM-dd"), t);
                var people = resv.Where(r => Math.Abs((r.Time - dt).TotalMinutes) < 60).Sum(r => r.People);
                return new { time = t, full = people >= seats * 0.6, past = dt < DateTime.Now.AddMinutes(30) };
            });
            return Results.Ok(new { shopName = s.ShopName, enabled = s.OnlineBooking, holdMinutes = s.HoldMinutes, slots });
        });

        app.MapPost("/api/booking", async (BookingReq req, AppDb db) =>
        {
            var s = await db.GetSettings();
            if (!s.OnlineBooking) throw new ApiError("Quán đang tạm ngưng nhận đặt bàn online");
            var dt = ParseDT(req.Date, req.Time);
            if (dt < DateTime.Now) throw new ApiError("Giờ đặt đã qua");
            if (dt > DateTime.Now.AddDays(60)) throw new ApiError("Chỉ nhận đặt trước tối đa 60 ngày");
            if (req.People < 1 || req.People > 100) throw new ApiError("Số người không hợp lệ");
            var name = (req.Name ?? "").Trim();
            var phone = new string((req.Phone ?? "").Where(char.IsDigit).ToArray());
            if (name.Length < 2) throw new ApiError("Vui lòng nhập họ tên");
            if (phone.Length < 9 || phone.Length > 12) throw new ApiError("Số điện thoại không hợp lệ");
            var r = new Reservation { Code = await db.NextCode("DB"), Time = dt, People = req.People, Name = name, Phone = phone, Note = (req.Note ?? "").Trim(), Source = "Website" };
            db.Reservations.Add(r);
            await db.SaveChangesAsync();
            return Results.Ok(new { r.Code, time = r.Time, r.People, r.Status, holdMinutes = s.HoldMinutes });
        });

        app.MapGet("/api/booking/{code}", async (string code, string phone, AppDb db) =>
        {
            var digits = new string((phone ?? "").Where(char.IsDigit).ToArray());
            var r = await db.Reservations.FirstOrDefaultAsync(x => x.Code == code && x.Phone == digits) ?? throw new ApiError("Không tìm thấy lượt đặt bàn", 404);
            return Results.Ok(new { r.Code, time = r.Time, r.People, r.Status, r.Name, r.Note });
        });

        app.MapPost("/api/booking/{code}/cancel", async (string code, BookingCancelReq req, AppDb db) =>
        {
            var digits = new string((req.Phone ?? "").Where(char.IsDigit).ToArray());
            var r = await db.Reservations.FirstOrDefaultAsync(x => x.Code == code && x.Phone == digits) ?? throw new ApiError("Không tìm thấy lượt đặt bàn", 404);
            if (r.Status is "arrived" or "noshow") throw new ApiError("Lượt đặt này đã kết thúc");
            r.Status = "cancelled";
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });

        // ----- Quản lý đặt bàn (quầy) -----
        app.MapGet("/api/reservations", async (string? date, AppDb db) =>
        {
            var day = DateTime.TryParse(date, out var d) ? d.Date : DateTime.Today;
            var names = await db.Tables.ToDictionaryAsync(t => t.Id, t => t.Name);
            var list = await db.Reservations.Where(r => r.Time >= day && r.Time < day.AddDays(1)).OrderBy(r => r.Time).ToListAsync();
            var pendingAll = await db.Reservations.CountAsync(r => r.Status == "pending" && r.Time >= DateTime.Today);
            return Results.Ok(new { date = day, list = list.Select(r => ResvDto(r, names)), pendingAll });
        }).Need();

        app.MapGet("/api/reservations/pending-count", async (AppDb db) =>
            Results.Ok(new { count = await db.Reservations.CountAsync(r => r.Status == "pending" && r.Time >= DateTime.Today) })).Need();

        app.MapPost("/api/reservations", async (ResvReq req, AppDb db) =>
        {
            if (req.Date == null || req.Time == null) throw new ApiError("Chọn ngày giờ");
            var dt = ParseDT(req.Date, req.Time);
            var name = (req.Name ?? "").Trim();
            if (name.Length < 1) throw new ApiError("Nhập tên khách");
            var r = new Reservation
            {
                Code = await db.NextCode("DB"), Time = dt, People = Math.Max(1, req.People ?? 2), Name = name,
                Phone = new string((req.Phone ?? "").Where(char.IsDigit).ToArray()), Note = req.Note ?? "",
                Source = string.IsNullOrWhiteSpace(req.Source) ? "Điện thoại" : req.Source!, Status = "confirmed",
                TableIds = string.Join(",", req.TableIds ?? new()), Deposit = req.Deposit ?? 0
            };
            db.Reservations.Add(r);
            await db.SaveChangesAsync();
            return Results.Ok(new { r.Id, r.Code });
        }).Need(Perm.Order);

        app.MapPut("/api/reservations/{id:int}", async (int id, ResvReq req, AppDb db) =>
        {
            var r = await db.Reservations.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            if (req.Date != null && req.Time != null) r.Time = ParseDT(req.Date, req.Time);
            if (req.People != null) r.People = Math.Max(1, req.People.Value);
            if (req.Name != null) r.Name = req.Name.Trim();
            if (req.Phone != null) r.Phone = new string(req.Phone.Where(char.IsDigit).ToArray());
            if (req.Note != null) r.Note = req.Note;
            if (req.TableIds != null) r.TableIds = string.Join(",", req.TableIds.Distinct());
            if (req.Deposit != null) r.Deposit = Math.Max(0, req.Deposit.Value);
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.Order);

        app.MapPost("/api/reservations/{id:int}/status", async (int id, StatusReq req, AppDb db) =>
        {
            var r = await db.Reservations.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            if (req.Status is not ("confirmed" or "noshow" or "cancelled" or "pending")) throw new ApiError("Trạng thái không hợp lệ");
            r.Status = req.Status;
            await db.SaveChangesAsync();
            var s = await db.GetSettings();
            var names = await db.Tables.ToDictionaryAsync(t => t.Id, t => t.Name);
            var tables = string.Join(" + ", r.TableIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => names.GetValueOrDefault(int.Parse(x), "")));
            var msg = req.Status == "confirmed"
                ? $"{s.ShopName} xác nhận đặt bàn {r.Code}: {r.Time:HH:mm} ngày {r.Time:dd/MM/yyyy}, {r.People} người{(tables != "" ? ", " + tables : "")}. Quán giữ bàn {s.HoldMinutes} phút sau giờ hẹn. Cảm ơn {r.Name}!"
                : req.Status == "cancelled" ? $"{s.ShopName} xin thông báo lượt đặt bàn {r.Code} lúc {r.Time:HH:mm} {r.Time:dd/MM} đã được huỷ." : "";
            return Results.Ok(new { ok = true, message = msg, phone = r.Phone });
        }).Need(Perm.Order);

        app.MapPost("/api/reservations/{id:int}/arrive", async (int id, AppDb db, HttpContext ctx) =>
        {
            var r = await db.Reservations.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            var ids = r.TableIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
            var o = await PosApi.OpenForTable(db, ids.Count > 0 ? ids[0] : null, r.People, ctx.Me()!.Name);
            if (o.Guests == 0) o.Guests = r.People;
            o.ReservationId = r.Id;
            if (ids.Count > 1) o.Note = $"Đặt bàn {r.Code} ({r.Name}) – ghép {ids.Count} bàn";
            r.Status = "arrived"; r.OrderId = o.Id;
            await db.SaveChangesAsync();
            return Results.Ok(new { orderId = o.Id });
        }).Need(Perm.Order);

        app.MapGet("/api/reservations/{id:int}/tables", async (int id, AppDb db) =>
        {
            var r = await db.Reservations.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            var tables = await db.Tables.Where(t => t.Active).OrderBy(t => t.AreaId).ThenBy(t => t.Sort).ToListAsync();
            var areas = await db.Areas.ToDictionaryAsync(a => a.Id, a => a.Name);
            var others = await db.Reservations.Where(x => x.Id != r.Id && (x.Status == "pending" || x.Status == "confirmed") && x.Time > r.Time.AddHours(-2) && x.Time < r.Time.AddHours(2)).ToListAsync();
            var taken = others.SelectMany(x => x.TableIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse)).ToHashSet();
            var mine = r.TableIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToHashSet();
            return Results.Ok(tables.Select(t => new { t.Id, t.Name, t.Seats, area = areas.GetValueOrDefault(t.AreaId, ""), taken = taken.Contains(t.Id), selected = mine.Contains(t.Id) }));
        }).Need();
    }
}
