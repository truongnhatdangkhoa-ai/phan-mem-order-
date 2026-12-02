using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;
using QuanLyQuan.Services;

namespace QuanLyQuan.Api;

public record OpenReq(int? TableId, int Guests);
public record AddItemReq(int MenuItemId, int? SizeId, List<int>? OptionIds, double Qty, string? Note);
public record EditItemReq(double Qty, string? Note);
public record CancelLine(int ItemId, double Qty);
public record CancelReq(List<CancelLine>? Lines, bool All, string Reason, string? Note, string? ApproverPin);
public record DiscountReq(bool Member, double Pct, long Amount, string? ApproverPin);
public record PayReq(string Method, long CashGiven);
public record MoveReq(int TableId);
public record SplitReq(List<CancelLine> Lines, int? TableId);
public record GuestsReq(int Guests, string? Note);
public record RejectReq(string? Reason);
public record PhoneLine(int MenuItemId, int? SizeId, List<int>? OptionIds, double Qty, string? Note);

public static class PosApi
{
    public static async Task<(MenuItem item, ItemSize? size, List<ItemOption> opts, long unitPrice)> ResolveLine(AppDb db, int menuItemId, int? sizeId, List<int>? optionIds)
    {
        var item = await db.MenuItems.FindAsync(menuItemId) ?? throw new ApiError("Không tìm thấy món");
        if (!item.Active) throw new ApiError($"Món {item.Name} đã ngừng bán");
        if (item.OutOfStock) throw new ApiError($"Món {item.Name} đang tạm hết");
        ItemSize? size = null;
        if (sizeId != null)
        {
            size = await db.Sizes.FirstOrDefaultAsync(s => s.Id == sizeId && s.MenuItemId == item.Id) ?? throw new ApiError("Size không hợp lệ");
        }
        else
        {
            size = await db.Sizes.Where(s => s.MenuItemId == item.Id).OrderBy(s => s.Sort).FirstOrDefaultAsync();
        }
        var ids = optionIds ?? new List<int>();
        var opts = await db.Options.Where(o => o.MenuItemId == item.Id && ids.Contains(o.Id)).ToListAsync();
        var price = item.Price + (size?.Extra ?? 0) + opts.Sum(o => o.Extra);
        return (item, size, opts, price);
    }

    public static object ItemDto(OrderItem i) => new
    {
        i.Id, i.MenuItemId, i.SizeId, i.Name, i.SizeName, i.Options, i.UnitPrice, i.Qty, i.Note, i.Status, i.Station, i.Source,
        amount = (long)Math.Round(i.UnitPrice * i.Qty), createdAt = i.CreatedAt, sentAt = i.SentAt
    };

    public static async Task<object> OrderDto(AppDb db, Order o)
    {
        var items = await db.OrderItems.Where(i => i.OrderId == o.Id).OrderBy(i => i.Id).ToListAsync();
        var s = await db.GetSettings();
        var t = Calc.ComputeTotals(items, o, s);
        return new
        {
            o.Id, o.Code, o.TableId, o.TableName, o.Status, o.Guests, o.OpenedAt, o.ClosedAt, o.OpenedBy, o.Cashier, o.Member,
            o.DiscountPct, o.DiscountAmount, o.PayMethod, o.CashGiven, o.Note, o.PrintRequested,
            subtotal = t.Subtotal, discount = t.Discount, serviceFee = t.ServiceFee, vat = t.Vat, rounding = t.Rounding,
            total = o.Status == "paid" ? o.Total : t.Total,
            itemCount = items.Sum(i => i.Qty),
            items = items.Select(ItemDto),
            settings = new { s.VatPct, s.ServicePct, s.RoundTo, s.MemberDiscountPct }
        };
    }

    static async Task<Order> GetOpen(AppDb db, int id)
    {
        var o = await db.Orders.FindAsync(id) ?? throw new ApiError("Không tìm thấy hoá đơn", 404);
        if (o.Status != "open") throw new ApiError("Hoá đơn đã đóng");
        return o;
    }

    public static async Task<Order> OpenForTable(AppDb db, int? tableId, int guests, string byName)
    {
        if (tableId != null)
        {
            var existing = await db.Orders.FirstOrDefaultAsync(o => o.TableId == tableId && o.Status == "open");
            if (existing != null) return existing;
            var table = await db.Tables.FindAsync(tableId.Value) ?? throw new ApiError("Không tìm thấy bàn");
            var area = await db.Areas.FindAsync(table.AreaId);
            var o = new Order { Code = await db.NextCode("HD"), TableId = table.Id, TableName = $"{table.Name}{(area != null ? " · " + area.Name : "")}", Guests = guests, OpenedBy = byName };
            db.Orders.Add(o); await db.SaveChangesAsync();
            return o;
        }
        var code = await db.NextCode("HD");
        var t = new Order { Code = code, TableId = null, TableName = "Mang về " + code[3..], Guests = guests, OpenedBy = byName };
        db.Orders.Add(t); await db.SaveChangesAsync();
        return t;
    }

    public static async Task AddLine(AppDb db, Order o, int menuItemId, int? sizeId, List<int>? optionIds, double qty, string? note, string source, string status)
    {
        if (qty <= 0) throw new ApiError("Số lượng phải lớn hơn 0");
        var (item, size, opts, price) = await ResolveLine(db, menuItemId, sizeId, optionIds);
        var optText = string.Join(", ", opts.Select(x => x.Name));
        note = (note ?? "").Trim();
        if (status == "new")
        {
            var same = await db.OrderItems.FirstOrDefaultAsync(i => i.OrderId == o.Id && i.Status == "new" && i.MenuItemId == item.Id && i.SizeId == (size == null ? null : size.Id) && i.Options == optText && i.Note == note && i.Source == source);
            if (same != null) { same.Qty += qty; return; }
        }
        db.OrderItems.Add(new OrderItem
        {
            OrderId = o.Id, MenuItemId = item.Id, SizeId = size?.Id, Name = item.Name, SizeName = size?.Name ?? "", Options = optText,
            UnitPrice = price, Qty = qty, Note = note, Status = status, Station = item.Station, Source = source,
            SentAt = status == "sent" ? DateTime.Now : null
        });
    }

    public static void MapPos(this WebApplication app)
    {
        // ---------- Sơ đồ bàn ----------
        app.MapGet("/api/tables/map", async (AppDb db) =>
        {
            var s = await db.GetSettings();
            var areas = await db.Areas.OrderBy(a => a.Sort).ToListAsync();
            var tables = await db.Tables.Where(t => t.Active).OrderBy(t => t.AreaId).ThenBy(t => t.Sort).ThenBy(t => t.Id).ToListAsync();
            var open = await db.Orders.Where(o => o.Status == "open").ToListAsync();
            var openIds = open.Select(o => o.Id).ToList();
            var items = await db.OrderItems.Where(i => openIds.Contains(i.OrderId)).ToListAsync();
            var now = DateTime.Now;
            var resv = await db.Reservations.Where(r => (r.Status == "pending" || r.Status == "confirmed") && r.Time >= now.AddMinutes(-s.HoldMinutes) && r.Time <= now.AddHours(3)).ToListAsync();
            object OrderInfo(Order o)
            {
                var its = items.Where(i => i.OrderId == o.Id).ToList();
                var t = Calc.ComputeTotals(its, o, s);
                return new { orderId = o.Id, code = o.Code, total = t.Total, guests = o.Guests, minutes = (int)(now - o.OpenedAt).TotalMinutes, itemCount = its.Sum(i => i.Qty), unsent = its.Count(i => i.Status == "new"), printRequested = o.PrintRequested, tableName = o.TableName };
            }
            var list = tables.Select(t =>
            {
                var o = open.FirstOrDefault(x => x.TableId == t.Id);
                var r = resv.Where(x => x.TableIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Contains(t.Id.ToString())).OrderBy(x => x.Time).FirstOrDefault();
                string status = o != null ? (o.PrintRequested ? "pay" : "busy") : r != null ? "res" : "free";
                return new
                {
                    t.Id, t.AreaId, t.Name, t.Seats, status,
                    order = o == null ? null : OrderInfo(o),
                    reservation = r == null ? null : new { r.Id, r.Code, time = r.Time, r.Name, r.People, r.Status }
                };
            }).ToList();
            var takeaway = open.Where(o => o.TableId == null).OrderBy(o => o.OpenedAt).Select(OrderInfo).ToList();
            return Results.Ok(new { areas, tables = list, takeaway });
        }).Need();

        // ---------- Thực đơn cho màn gọi món ----------
        app.MapGet("/api/menu", async (AppDb db) =>
        {
            var cats = await db.Categories.OrderBy(c => c.Sort).ToListAsync();
            var items = await db.MenuItems.Where(i => i.Active).OrderBy(i => i.Sort).ThenBy(i => i.Name).ToListAsync();
            var sizes = await db.Sizes.OrderBy(s => s.Sort).ToListAsync();
            var opts = await db.Options.ToListAsync();
            return Results.Ok(new
            {
                categories = cats,
                items = items.Select(i => new
                {
                    i.Id, i.CategoryId, i.Code, i.Name, i.Price, i.Station, i.OutOfStock, i.Image, i.ShowOnQr, i.Takeaway,
                    sizes = sizes.Where(s => s.MenuItemId == i.Id).Select(s => new { s.Id, s.Name, s.Extra }),
                    options = opts.Where(o => o.MenuItemId == i.Id).Select(o => new { o.Id, o.Name, o.Extra })
                })
            });
        }).Need();

        // ---------- Hoá đơn ----------
        app.MapPost("/api/orders/open", async (OpenReq req, AppDb db, HttpContext ctx) =>
        {
            var o = await OpenForTable(db, req.TableId, req.Guests, ctx.Me()!.Name);
            return Results.Ok(await OrderDto(db, o));
        }).Need(Perm.Order);

        app.MapGet("/api/orders/{id:int}", async (int id, AppDb db) =>
        {
            var o = await db.Orders.FindAsync(id) ?? throw new ApiError("Không tìm thấy hoá đơn", 404);
            return Results.Ok(await OrderDto(db, o));
        }).Need();

        app.MapGet("/api/orders", async (string? status, DateTime? from, DateTime? to, AppDb db) =>
        {
            var q = db.Orders.AsQueryable();
            if (!string.IsNullOrEmpty(status)) q = q.Where(o => o.Status == status);
            if (status == "open")
                return Results.Ok(await q.OrderBy(o => o.OpenedAt).ToListAsync());
            var f = (from ?? DateTime.Today).Date; var t = (to ?? f).Date.AddDays(1);
            q = q.Where(o => (o.ClosedAt ?? o.OpenedAt) >= f && (o.ClosedAt ?? o.OpenedAt) < t);
            return Results.Ok(await q.OrderByDescending(o => o.ClosedAt ?? o.OpenedAt).ToListAsync());
        }).Need();

        app.MapGet("/api/orders/{id:int}/vietqr", async (int id, AppDb db) =>
        {
            var o = await db.Orders.FindAsync(id) ?? throw new ApiError("Không tìm thấy hoá đơn", 404);
            var s = await db.GetSettings();
            var items = await db.OrderItems.Where(i => i.OrderId == o.Id).ToListAsync();
            var t = o.Status == "paid" ? o.Total : Calc.ComputeTotals(items, o, s).Total;
            var payload = Qr.VietQrForSettings(s, t, $"{o.Code} {o.TableName}");
            return Results.Ok(new { qr = payload == null ? null : Qr.DataUri(payload, 6), amount = t, s.BankName, s.BankAccount, s.BankOwner });
        }).Need();

        app.MapPut("/api/orders/{id:int}/info", async (int id, GuestsReq req, AppDb db) =>
        {
            var o = await GetOpen(db, id);
            o.Guests = Math.Max(0, req.Guests); if (req.Note != null) o.Note = req.Note;
            await db.SaveChangesAsync();
            return Results.Ok(await OrderDto(db, o));
        }).Need(Perm.Order);

        app.MapPost("/api/orders/{id:int}/items", async (int id, AddItemReq req, AppDb db) =>
        {
            var o = await GetOpen(db, id);
            await AddLine(db, o, req.MenuItemId, req.SizeId, req.OptionIds, req.Qty <= 0 ? 1 : req.Qty, req.Note, "pos", "new");
            o.PrintRequested = false;
            await db.SaveChangesAsync();
            return Results.Ok(await OrderDto(db, o));
        }).Need(Perm.Order);

        app.MapPut("/api/orders/{id:int}/items/{itemId:int}", async (int id, int itemId, EditItemReq req, AppDb db) =>
        {
            var o = await GetOpen(db, id);
            var it = await db.OrderItems.FirstOrDefaultAsync(i => i.Id == itemId && i.OrderId == o.Id) ?? throw new ApiError("Không tìm thấy món");
            if (it.Status != "new")
            {
                if (req.Qty < it.Qty) throw new ApiError("Món đã gửi bếp: dùng nút Huỷ để huỷ và ghi lý do");
                if (req.Qty > it.Qty)
                {
                    // gọi thêm món đã gửi → thêm dòng mới chưa gửi
                    db.OrderItems.Add(new OrderItem { OrderId = o.Id, MenuItemId = it.MenuItemId, SizeId = it.SizeId, Name = it.Name, SizeName = it.SizeName, Options = it.Options, UnitPrice = it.UnitPrice, Qty = req.Qty - it.Qty, Note = it.Note, Station = it.Station, Status = "new" });
                }
            }
            else
            {
                if (req.Qty <= 0) db.OrderItems.Remove(it);
                else { it.Qty = req.Qty; if (req.Note != null) it.Note = req.Note.Trim(); }
            }
            await db.SaveChangesAsync();
            return Results.Ok(await OrderDto(db, o));
        }).Need(Perm.Order);

        // gửi bếp
        app.MapPost("/api/orders/{id:int}/send", async (int id, AppDb db) =>
        {
            var o = await GetOpen(db, id);
            var news = await db.OrderItems.Where(i => i.OrderId == o.Id && i.Status == "new").ToListAsync();
            if (news.Count == 0) throw new ApiError("Không có món mới để gửi bếp");
            var now = DateTime.Now;
            foreach (var i in news) { i.Status = "sent"; i.SentAt = now; }
            await db.SaveChangesAsync();
            return Results.Ok(new { order = await OrderDto(db, o), printUrl = $"/print/kitchen/{o.Id}?batch={now.Ticks}" });
        }).Need(Perm.Order);

        // huỷ món / huỷ đơn
        app.MapPost("/api/orders/{id:int}/cancel", async (int id, CancelReq req, AppDb db, HttpContext ctx) =>
        {
            var me = ctx.Me()!;
            var o = await GetOpen(db, id);
            if (string.IsNullOrWhiteSpace(req.Reason)) throw new ApiError("Vui lòng chọn lý do huỷ");
            var items = await db.OrderItems.Where(i => i.OrderId == o.Id).ToListAsync();
            var lines = req.All ? items.Select(i => new CancelLine(i.Id, i.Qty)).ToList() : (req.Lines ?? new());
            lines = lines.Where(l => l.Qty > 0).ToList();
            if (lines.Count == 0 && !req.All) throw new ApiError("Chọn món cần huỷ");
            var chosen = lines.Select(l => (line: l, item: items.FirstOrDefault(i => i.Id == l.ItemId) ?? throw new ApiError("Món không thuộc hoá đơn này"))).ToList();
            bool anySent = chosen.Any(c => c.item.Status == "sent");
            string approver = "";
            if (anySent && !me.Has(Perm.CancelSent))
            {
                var mgr = await Auth.ByPin(db, req.ApproverPin);
                if (mgr == null || !mgr.Has(Perm.CancelSent)) throw new ApiError("Có món đã gửi bếp: cần mã PIN của quản lý", 403);
                approver = mgr.Name;
            }
            else if (anySent) approver = me.Name;

            long amount = 0;
            var text = new List<string>();
            var waste = new List<(int, int?, double)>();
            foreach (var (line, item) in chosen)
            {
                var q = Math.Min(line.Qty, item.Qty);
                amount += (long)Math.Round(item.UnitPrice * q);
                text.Add($"{Calc.Qty(q)} {item.Name}{(item.SizeName != "" ? " (" + item.SizeName + ")" : "")}");
                if (item.Status == "sent") waste.Add((item.MenuItemId, item.SizeId, q));
                item.Qty = Math.Round(item.Qty - q, 6);
                if (item.Qty <= 0) db.OrderItems.Remove(item);
            }
            var log = new CancelLog
            {
                OrderId = o.Id, OrderCode = o.Code, TableName = o.TableName,
                ItemsText = req.All ? $"Cả hoá đơn ({chosen.Count} món): " + string.Join(", ", text) : string.Join(", ", text),
                Amount = amount, Reason = req.Reason, Note = req.Note ?? "", ByName = me.Name, Approver = approver, WasSent = anySent, Source = "pos"
            };
            db.CancelLogs.Add(log);
            if (waste.Count > 0) await Calc.Deduct(db, waste, "waste", $"Huỷ món {o.Code}", me.Name);
            bool emptied = items.All(i => db.Entry(i).State == EntityState.Deleted);
            if (req.All || emptied)
            {
                o.Status = "cancelled"; o.ClosedAt = DateTime.Now;
                var mos = await db.MobileOrders.Where(m => m.OrderId == o.Id && m.Status == "accepted").ToListAsync();
                foreach (var m in mos) m.Status = "done";
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { order = await OrderDto(db, o), printUrl = anySent ? $"/print/cancel/{log.Id}" : null, closed = o.Status == "cancelled" });
        }).Need(Perm.Order);

        app.MapPost("/api/orders/{id:int}/discount", async (int id, DiscountReq req, AppDb db, HttpContext ctx) =>
        {
            var me = ctx.Me()!;
            var o = await GetOpen(db, id);
            var s = await db.GetSettings();
            bool manual = (!req.Member && req.Pct > 0) || req.Amount > 0;
            if (manual && !me.Has(Perm.CancelSent))
            {
                var mgr = await Auth.ByPin(db, req.ApproverPin);
                if (mgr == null || !mgr.Has(Perm.CancelSent)) throw new ApiError("Giảm giá tuỳ chọn cần mã PIN của quản lý", 403);
            }
            if (req.Pct < 0 || req.Pct > 100 || req.Amount < 0) throw new ApiError("Mức giảm giá không hợp lệ");
            o.Member = req.Member;
            o.DiscountPct = req.Member ? s.MemberDiscountPct : req.Pct;
            o.DiscountAmount = req.Amount;
            await db.SaveChangesAsync();
            return Results.Ok(await OrderDto(db, o));
        }).Need(Perm.Order);

        app.MapPost("/api/orders/{id:int}/request-bill", async (int id, AppDb db) =>
        {
            var o = await GetOpen(db, id);
            o.PrintRequested = true;
            await db.SaveChangesAsync();
            return Results.Ok(new { printUrl = $"/print/invoice/{o.Id}?temp=1" });
        }).Need(Perm.Order);

        app.MapPost("/api/orders/{id:int}/pay", async (int id, PayReq req, AppDb db, HttpContext ctx) =>
        {
            var me = ctx.Me()!;
            var o = await GetOpen(db, id);
            var items = await db.OrderItems.Where(i => i.OrderId == o.Id).ToListAsync();
            if (items.Count == 0) throw new ApiError("Hoá đơn chưa có món");
            var method = req.Method is "cash" or "transfer" or "card" ? req.Method : throw new ApiError("Chọn hình thức thanh toán");
            var t = await Calc.Recompute(db, o);
            if (method == "cash" && req.CashGiven > 0 && req.CashGiven < t.Total) throw new ApiError("Tiền khách đưa chưa đủ");
            var now = DateTime.Now;
            foreach (var i in items.Where(i => i.Status == "new")) { i.Status = "sent"; i.SentAt = now; }
            var recipes = await db.Recipes.ToListAsync();
            var ings = await db.Ingredients.ToDictionaryAsync(x => x.Id);
            foreach (var i in items) i.UnitCost = Calc.UnitCost(i.MenuItemId, i.SizeId, recipes, ings);
            o.Cost = items.Sum(i => (long)Math.Round(i.UnitCost * i.Qty));
            o.PayMethod = method; o.CashGiven = method == "cash" ? (req.CashGiven > 0 ? req.CashGiven : t.Total) : 0;
            o.Status = "paid"; o.ClosedAt = now; o.Cashier = me.Name;
            await Calc.Deduct(db, items.Select(i => (i.MenuItemId, i.SizeId, i.Qty)), "sale", o.Code, me.Name);
            var mos = await db.MobileOrders.Where(m => m.OrderId == o.Id && m.Status == "accepted").ToListAsync();
            foreach (var m in mos) m.Status = "done";
            await db.SaveChangesAsync();
            return Results.Ok(new { order = await OrderDto(db, o), change = o.CashGiven - o.Total, printUrl = $"/print/invoice/{o.Id}" });
        }).Need(Perm.Pay);

        // chuyển bàn / gộp bàn
        app.MapPost("/api/orders/{id:int}/move", async (int id, MoveReq req, AppDb db) =>
        {
            var o = await GetOpen(db, id);
            if (o.TableId == req.TableId) throw new ApiError("Đang ở bàn này rồi");
            var table = await db.Tables.FindAsync(req.TableId) ?? throw new ApiError("Không tìm thấy bàn");
            var target = await db.Orders.FirstOrDefaultAsync(x => x.TableId == req.TableId && x.Status == "open");
            if (target != null)
            {
                var its = await db.OrderItems.Where(i => i.OrderId == o.Id).ToListAsync();
                foreach (var i in its) i.OrderId = target.Id;
                target.Guests += o.Guests;
                var mos = await db.MobileOrders.Where(m => m.OrderId == o.Id).ToListAsync();
                foreach (var m in mos) m.OrderId = target.Id;
                o.Status = "cancelled"; o.ClosedAt = DateTime.Now; o.Note = $"Đã gộp vào {target.Code}";
                await db.SaveChangesAsync();
                return Results.Ok(new { orderId = target.Id, merged = true });
            }
            var area = await db.Areas.FindAsync(table.AreaId);
            o.TableId = table.Id; o.TableName = $"{table.Name}{(area != null ? " · " + area.Name : "")}";
            await db.SaveChangesAsync();
            return Results.Ok(new { orderId = o.Id, merged = false });
        }).Need(Perm.Order);

        // tách món sang bàn khác
        app.MapPost("/api/orders/{id:int}/split", async (int id, SplitReq req, AppDb db, HttpContext ctx) =>
        {
            var o = await GetOpen(db, id);
            if (req.TableId == o.TableId && req.TableId != null) throw new ApiError("Chọn bàn khác để tách");
            var target = await OpenForTable(db, req.TableId, 0, ctx.Me()!.Name);
            foreach (var l in req.Lines.Where(l => l.Qty > 0))
            {
                var it = await db.OrderItems.FirstOrDefaultAsync(i => i.Id == l.ItemId && i.OrderId == o.Id) ?? throw new ApiError("Món không thuộc hoá đơn");
                var q = Math.Min(l.Qty, it.Qty);
                if (q >= it.Qty) it.OrderId = target.Id;
                else
                {
                    it.Qty -= q;
                    db.OrderItems.Add(new OrderItem { OrderId = target.Id, MenuItemId = it.MenuItemId, SizeId = it.SizeId, Name = it.Name, SizeName = it.SizeName, Options = it.Options, UnitPrice = it.UnitPrice, Qty = q, Note = it.Note, Station = it.Station, Status = it.Status, Source = it.Source, SentAt = it.SentAt, CreatedAt = it.CreatedAt });
                }
            }
            await db.SaveChangesAsync();
            if (!await db.OrderItems.AnyAsync(i => i.OrderId == o.Id)) { o.Status = "cancelled"; o.ClosedAt = DateTime.Now; o.Note = $"Đã tách hết sang {target.Code}"; await db.SaveChangesAsync(); }
            return Results.Ok(new { orderId = target.Id });
        }).Need(Perm.Order);

        // ---------- Order từ điện thoại ----------
        app.MapGet("/api/phone-orders", async (AppDb db, CallBell bell) =>
        {
            var since = DateTime.Now.AddMinutes(-90);
            var list = await db.MobileOrders.Where(m => m.Status == "pending" || (m.CreatedAt >= since && m.Status != "pending")).OrderByDescending(m => m.CreatedAt).Take(30).ToListAsync();
            return Results.Ok(new
            {
                orders = list.Select(m => new { m.Id, m.Code, m.TableId, m.TableName, m.Status, m.CreatedAt, m.Note, m.PayPref, m.Total, m.Reason, items = JsonSerializer.Deserialize<List<JsonElement>>(m.ItemsJson) }),
                calls = bell.All()
            });
        }).Need();

        app.MapPost("/api/phone-orders/{id:int}/accept", async (int id, AppDb db, HttpContext ctx) =>
        {
            var r = await AcceptMobile(db, id, ctx.Me()!.Name);
            return Results.Ok(r);
        }).Need(Perm.Order);

        app.MapPost("/api/phone-orders/{id:int}/reject", async (int id, RejectReq req, AppDb db) =>
        {
            var m = await db.MobileOrders.FindAsync(id) ?? throw new ApiError("Không tìm thấy order", 404);
            if (m.Status != "pending") throw new ApiError("Order này đã được xử lý");
            m.Status = "rejected"; m.Reason = string.IsNullOrWhiteSpace(req.Reason) ? "Quán từ chối" : req.Reason!;
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.Order);

        app.MapPost("/api/calls/{id:int}/done", (int id, CallBell bell) => { bell.Done(id); return Results.Ok(new { ok = true }); }).Need();
    }

    public static async Task<object> AcceptMobile(AppDb db, int id, string byName)
    {
        var m = await db.MobileOrders.FindAsync(id) ?? throw new ApiError("Không tìm thấy order", 404);
        if (m.Status != "pending") throw new ApiError("Order này đã được xử lý (khách có thể đã huỷ)");
        var o = await OpenForTable(db, m.TableId, 0, byName);
        var lines = JsonSerializer.Deserialize<List<PhoneLine>>(m.ItemsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        var now = DateTime.Now;
        foreach (var l in lines)
        {
            await AddLine(db, o, l.MenuItemId, l.SizeId, l.OptionIds, l.Qty, l.Note, "qr", "sent");
        }
        await db.SaveChangesAsync();
        // các dòng vừa thêm có SentAt ~ now: gom lại 1 mốc để in phiếu bếp
        var fresh = await db.OrderItems.Where(i => i.OrderId == o.Id && i.Source == "qr" && i.SentAt >= now.AddSeconds(-1)).ToListAsync();
        foreach (var i in fresh) i.SentAt = now;
        m.Status = "accepted"; m.OrderId = o.Id;
        o.PrintRequested = false;
        await db.SaveChangesAsync();
        return new { orderId = o.Id, printUrl = $"/print/kitchen/{o.Id}?batch={now.Ticks}" };
    }
}
