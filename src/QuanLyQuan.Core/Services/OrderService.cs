using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;

namespace QuanLyQuan.Services;

public record MenuEntry(MenuItem Item, List<ItemSize> Sizes, List<ItemOption> Options)
{
    public long PriceFor(int? sizeId, IEnumerable<int> optionIds) =>
        Item.Price + (Sizes.FirstOrDefault(s => s.Id == sizeId)?.Extra ?? 0) + Options.Where(o => optionIds.Contains(o.Id)).Sum(o => o.Extra);
}
public record MenuData(List<Category> Categories, List<MenuEntry> Items);

public record OrderTile(int OrderId, string Code, long Total, int Guests, int Minutes, double ItemCount, int Unsent, bool PrintRequested, string TableName);
public record TableTile(DiningTable Table, string Status, OrderTile? Order, Reservation? Reservation);
public record TableMap(List<Area> Areas, List<TableTile> Tables, List<OrderTile> Takeaway);

public record OrderData(Order Order, List<OrderItem> Items, Totals Totals, ShopSettings Settings)
{
    public bool IsOpen => Order.Status == "open";
    public long Total => Order.Status == "paid" ? Order.Total : Totals.Total;
    public double ItemCount => Items.Sum(i => i.Qty);
    public int Unsent => Items.Count(i => i.Status == "new");
}

public record CancelLineReq(int ItemId, double Qty);
public record CancelResult(OrderData Order, int? CancelLogId, bool Closed);
public record PayResult(OrderData Order, long Change);
public record PhoneLine(int MenuItemId, int? SizeId, List<int>? OptionIds, double Qty, string? Note);
public record PhoneStored(int MenuItemId, int? SizeId, List<int> OptionIds, double Qty, string Note, string Name, string Size, string Options, long Price);
public record PhoneInboxItem(MobileOrder Order, List<PhoneStored> Lines);

/// <summary>Bàn, hoá đơn, gọi món, gửi bếp, huỷ, giảm giá, thanh toán, order điện thoại.</summary>
public static class OrderService
{
    internal static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };

    public static MenuData Menu(AppDb db, bool onlyQr = false)
    {
        var cats = db.Categories.OrderBy(c => c.Sort).ToList();
        var items = db.MenuItems.Where(i => i.Active && (!onlyQr || i.ShowOnQr)).OrderBy(i => i.Sort).ThenBy(i => i.Name).ToList();
        var sizes = db.Sizes.OrderBy(s => s.Sort).ToList();
        var opts = db.Options.ToList();
        return new MenuData(cats, items.Select(i => new MenuEntry(i, sizes.Where(s => s.MenuItemId == i.Id).ToList(), opts.Where(o => o.MenuItemId == i.Id).ToList())).ToList());
    }

    public static (MenuItem item, ItemSize? size, List<ItemOption> opts, long unitPrice) ResolveLine(AppDb db, int menuItemId, int? sizeId, IEnumerable<int>? optionIds)
    {
        var item = db.MenuItems.Find(menuItemId) ?? throw new BusinessException("Không tìm thấy món");
        if (!item.Active) throw new BusinessException($"Món {item.Name} đã ngừng bán");
        if (item.OutOfStock) throw new BusinessException($"Món {item.Name} đang tạm hết");
        ItemSize? size = sizeId != null
            ? db.Sizes.FirstOrDefault(s => s.Id == sizeId && s.MenuItemId == item.Id) ?? throw new BusinessException("Size không hợp lệ")
            : db.Sizes.Where(s => s.MenuItemId == item.Id).OrderBy(s => s.Sort).FirstOrDefault();
        var ids = (optionIds ?? Array.Empty<int>()).ToList();
        var opts = db.Options.Where(o => o.MenuItemId == item.Id && ids.Contains(o.Id)).ToList();
        return (item, size, opts, item.Price + (size?.Extra ?? 0) + opts.Sum(o => o.Extra));
    }

    public static OrderData View(AppDb db, int id)
    {
        var o = db.Orders.Find(id) ?? throw new BusinessException("Không tìm thấy hoá đơn", 404);
        db.Entry(o).Reload();
        var items = db.OrderItems.AsNoTracking().Where(i => i.OrderId == o.Id).OrderBy(i => i.Id).ToList();
        var s = db.GetSettings();
        var t = o.Status == "paid" ? new Totals(o.Subtotal, o.Discount, o.ServiceFee, o.Vat, o.Rounding, o.Total) : Calc.ComputeTotals(items, o, s);
        return new OrderData(o, items, t, s);
    }

    static Order GetOpen(AppDb db, int id)
    {
        var o = db.Orders.Find(id) ?? throw new BusinessException("Không tìm thấy hoá đơn", 404);
        if (o.Status != "open") throw new BusinessException("Hoá đơn đã đóng");
        return o;
    }

    public static TableMap Map(AppDb db)
    {
        var s = db.GetSettings();
        var areas = db.Areas.OrderBy(a => a.Sort).ToList();
        var tables = db.Tables.Where(t => t.Active).OrderBy(t => t.AreaId).ThenBy(t => t.Sort).ThenBy(t => t.Id).ToList();
        var open = db.Orders.AsNoTracking().Where(o => o.Status == "open").ToList();
        var ids = open.Select(o => o.Id).ToList();
        var items = db.OrderItems.AsNoTracking().Where(i => ids.Contains(i.OrderId)).ToList();
        var now = DateTime.Now;
        var resv = db.Reservations.AsNoTracking().Where(r => (r.Status == "pending" || r.Status == "confirmed") && r.Time >= now.AddMinutes(-s.HoldMinutes) && r.Time <= now.AddHours(3)).ToList();
        OrderTile Tile(Order o)
        {
            var its = items.Where(i => i.OrderId == o.Id).ToList();
            var t = Calc.ComputeTotals(its, o, s);
            return new OrderTile(o.Id, o.Code, t.Total, o.Guests, (int)(now - o.OpenedAt).TotalMinutes, its.Sum(i => i.Qty), its.Count(i => i.Status == "new"), o.PrintRequested, o.TableName);
        }
        var list = tables.Select(t =>
        {
            var o = open.FirstOrDefault(x => x.TableId == t.Id);
            var r = resv.Where(x => x.TableIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Contains(t.Id.ToString())).OrderBy(x => x.Time).FirstOrDefault();
            var status = o != null ? (o.PrintRequested ? "pay" : "busy") : r != null ? "res" : "free";
            return new TableTile(t, status, o == null ? null : Tile(o), r);
        }).ToList();
        return new TableMap(areas, list, open.Where(o => o.TableId == null).OrderBy(o => o.OpenedAt).Select(Tile).ToList());
    }

    public static Order OpenForTable(AppDb db, int? tableId, int guests, string byName)
    {
        if (tableId != null)
        {
            var existing = db.Orders.FirstOrDefault(o => o.TableId == tableId && o.Status == "open");
            if (existing != null) return existing;
            var table = db.Tables.Find(tableId.Value) ?? throw new BusinessException("Không tìm thấy bàn");
            var area = db.Areas.Find(table.AreaId);
            var o = new Order { Code = db.NextCode("HD"), TableId = table.Id, TableName = $"{table.Name}{(area != null ? " · " + area.Name : "")}", Guests = guests, OpenedBy = byName };
            db.Orders.Add(o); db.SaveChanges();
            return o;
        }
        var code = db.NextCode("HD");
        var t = new Order { Code = code, TableName = "Mang về " + code[3..], Guests = guests, OpenedBy = byName };
        db.Orders.Add(t); db.SaveChanges();
        return t;
    }

    public static void AddLine(AppDb db, Order o, int menuItemId, int? sizeId, IEnumerable<int>? optionIds, double qty, string? note, string source, string status)
    {
        if (qty <= 0) throw new BusinessException("Số lượng phải lớn hơn 0");
        var (item, size, opts, price) = ResolveLine(db, menuItemId, sizeId, optionIds);
        var optText = string.Join(", ", opts.Select(x => x.Name));
        note = (note ?? "").Trim();
        if (status == "new")
        {
            var sid = size?.Id;
            var same = db.OrderItems.Local.Concat(db.OrderItems).FirstOrDefault(i => i.OrderId == o.Id && i.Status == "new" && i.MenuItemId == item.Id && i.SizeId == sid && i.Options == optText && i.Note == note && i.Source == source);
            if (same != null) { same.Qty += qty; return; }
        }
        db.OrderItems.Add(new OrderItem
        {
            OrderId = o.Id, MenuItemId = item.Id, SizeId = size?.Id, Name = item.Name, SizeName = size?.Name ?? "", Options = optText,
            UnitPrice = price, Qty = qty, Note = note, Status = status, Station = item.Station, Source = source,
            SentAt = status == "sent" ? DateTime.Now : null
        });
    }

    public static OrderData AddItem(AppDb db, Staff me, int orderId, int menuItemId, int? sizeId, IEnumerable<int>? optionIds, double qty, string? note)
    {
        me.Require(Perm.Order);
        var o = GetOpen(db, orderId);
        AddLine(db, o, menuItemId, sizeId, optionIds, qty <= 0 ? 1 : qty, note, "pos", "new");
        o.PrintRequested = false;
        db.SaveChanges();
        return View(db, o.Id);
    }

    public static OrderData SetQty(AppDb db, Staff me, int orderId, int itemId, double qty, string? note = null)
    {
        me.Require(Perm.Order);
        var o = GetOpen(db, orderId);
        var it = db.OrderItems.FirstOrDefault(i => i.Id == itemId && i.OrderId == o.Id) ?? throw new BusinessException("Không tìm thấy món");
        if (it.Status != "new")
        {
            if (qty < it.Qty) throw new BusinessException("Món đã gửi bếp: dùng nút Huỷ để huỷ và ghi lý do");
            if (qty > it.Qty)
                db.OrderItems.Add(new OrderItem { OrderId = o.Id, MenuItemId = it.MenuItemId, SizeId = it.SizeId, Name = it.Name, SizeName = it.SizeName, Options = it.Options, UnitPrice = it.UnitPrice, Qty = qty - it.Qty, Note = it.Note, Station = it.Station, Status = "new" });
        }
        else if (qty <= 0) db.OrderItems.Remove(it);
        else { it.Qty = qty; if (note != null) it.Note = note.Trim(); }
        db.SaveChanges();
        return View(db, o.Id);
    }

    public static OrderData SetInfo(AppDb db, Staff me, int orderId, int guests, string? note)
    {
        me.Require(Perm.Order);
        var o = GetOpen(db, orderId);
        o.Guests = Math.Max(0, guests); if (note != null) o.Note = note;
        db.SaveChanges();
        return View(db, o.Id);
    }

    /// <summary>Gửi bếp các món mới. Trả về mốc gửi để in phiếu bếp.</summary>
    public static (OrderData order, DateTime batch) Send(AppDb db, Staff me, int orderId)
    {
        me.Require(Perm.Order);
        var o = GetOpen(db, orderId);
        var news = db.OrderItems.Where(i => i.OrderId == o.Id && i.Status == "new").ToList();
        if (news.Count == 0) throw new BusinessException("Không có món mới để gửi bếp");
        var now = DateTime.Now;
        foreach (var i in news) { i.Status = "sent"; i.SentAt = now; }
        db.SaveChanges();
        return (View(db, o.Id), now);
    }

    public static CancelResult Cancel(AppDb db, Staff me, int orderId, List<CancelLineReq>? lines, bool all, string reason, string? note, string? approverPin)
    {
        me.Require(Perm.Order);
        var o = GetOpen(db, orderId);
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Vui lòng chọn lý do huỷ");
        var items = db.OrderItems.Where(i => i.OrderId == o.Id).ToList();
        var ls = (all ? items.Select(i => new CancelLineReq(i.Id, i.Qty)).ToList() : (lines ?? new())).Where(l => l.Qty > 0).ToList();
        if (ls.Count == 0 && !all) throw new BusinessException("Chọn món cần huỷ");
        var chosen = ls.Select(l => (line: l, item: items.FirstOrDefault(i => i.Id == l.ItemId) ?? throw new BusinessException("Món không thuộc hoá đơn này"))).ToList();
        bool anySent = chosen.Any(c => c.item.Status == "sent");
        string approver = "";
        if (anySent && !me.Has(Perm.CancelSent))
        {
            var mgr = Security.ByPin(db, approverPin);
            if (mgr == null || !mgr.Has(Perm.CancelSent)) throw new BusinessException("Có món đã gửi bếp: cần mã PIN của quản lý", 403);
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
            ItemsText = all ? $"Cả hoá đơn ({chosen.Count} món): " + string.Join(", ", text) : string.Join(", ", text),
            Amount = amount, Reason = reason, Note = note ?? "", ByName = me.Name, Approver = approver, WasSent = anySent, Source = "pos"
        };
        db.CancelLogs.Add(log);
        if (waste.Count > 0) Calc.Deduct(db, waste, "waste", $"Huỷ món {o.Code}", me.Name);
        bool emptied = items.All(i => db.Entry(i).State == EntityState.Deleted);
        if (all || emptied)
        {
            o.Status = "cancelled"; o.ClosedAt = DateTime.Now;
            foreach (var m in db.MobileOrders.Where(m => m.OrderId == o.Id && m.Status == "accepted").ToList()) m.Status = "done";
        }
        db.SaveChanges();
        return new CancelResult(View(db, o.Id), anySent ? log.Id : null, o.Status == "cancelled");
    }

    public static OrderData Discount(AppDb db, Staff me, int orderId, bool member, double pct, long amount, string? approverPin)
    {
        me.Require(Perm.Order);
        var o = GetOpen(db, orderId);
        var s = db.GetSettings();
        bool manual = (!member && pct > 0) || amount > 0;
        if (manual && !me.Has(Perm.CancelSent))
        {
            var mgr = Security.ByPin(db, approverPin);
            if (mgr == null || !mgr.Has(Perm.CancelSent)) throw new BusinessException("Giảm giá tuỳ chọn cần mã PIN của quản lý", 403);
        }
        if (pct < 0 || pct > 100 || amount < 0) throw new BusinessException("Mức giảm giá không hợp lệ");
        o.Member = member;
        o.DiscountPct = member ? s.MemberDiscountPct : pct;
        o.DiscountAmount = amount;
        db.SaveChanges();
        return View(db, o.Id);
    }

    public static OrderData RequestBill(AppDb db, Staff me, int orderId)
    {
        me.Require(Perm.Order);
        var o = GetOpen(db, orderId);
        o.PrintRequested = true;
        db.SaveChanges();
        return View(db, o.Id);
    }

    public static PayResult Pay(AppDb db, Staff me, int orderId, string method, long cashGiven)
    {
        me.Require(Perm.Pay);
        var o = GetOpen(db, orderId);
        var items = db.OrderItems.Where(i => i.OrderId == o.Id).ToList();
        if (items.Count == 0) throw new BusinessException("Hoá đơn chưa có món");
        if (method is not ("cash" or "transfer" or "card")) throw new BusinessException("Chọn hình thức thanh toán");
        var t = Calc.Recompute(db, o);
        if (method == "cash" && cashGiven > 0 && cashGiven < t.Total) throw new BusinessException("Tiền khách đưa chưa đủ");
        var now = DateTime.Now;
        foreach (var i in items.Where(i => i.Status == "new")) { i.Status = "sent"; i.SentAt = now; }
        var recipes = db.Recipes.ToList();
        var ings = db.Ingredients.ToDictionary(x => x.Id);
        foreach (var i in items) i.UnitCost = Calc.UnitCost(i.MenuItemId, i.SizeId, recipes, ings);
        o.Cost = items.Sum(i => (long)Math.Round(i.UnitCost * i.Qty));
        o.PayMethod = method; o.CashGiven = method == "cash" ? (cashGiven > 0 ? cashGiven : t.Total) : 0;
        o.Status = "paid"; o.ClosedAt = now; o.Cashier = me.Name;
        Calc.Deduct(db, items.Select(i => (i.MenuItemId, i.SizeId, i.Qty)), "sale", o.Code, me.Name);
        foreach (var m in db.MobileOrders.Where(m => m.OrderId == o.Id && m.Status == "accepted").ToList()) m.Status = "done";
        db.SaveChanges();
        var v = View(db, o.Id);
        return new PayResult(v, o.CashGiven - o.Total);
    }

    /// <summary>Chuyển bàn; bàn đích đang có khách thì gộp hoá đơn. Trả về hoá đơn còn lại.</summary>
    public static (int orderId, bool merged) Move(AppDb db, Staff me, int orderId, int tableId)
    {
        me.Require(Perm.Order);
        var o = GetOpen(db, orderId);
        if (o.TableId == tableId) throw new BusinessException("Đang ở bàn này rồi");
        var table = db.Tables.Find(tableId) ?? throw new BusinessException("Không tìm thấy bàn");
        var target = db.Orders.FirstOrDefault(x => x.TableId == tableId && x.Status == "open");
        if (target != null)
        {
            foreach (var i in db.OrderItems.Where(i => i.OrderId == o.Id).ToList()) i.OrderId = target.Id;
            target.Guests += o.Guests;
            foreach (var m in db.MobileOrders.Where(m => m.OrderId == o.Id).ToList()) m.OrderId = target.Id;
            o.Status = "cancelled"; o.ClosedAt = DateTime.Now; o.Note = $"Đã gộp vào {target.Code}";
            db.SaveChanges();
            return (target.Id, true);
        }
        var area = db.Areas.Find(table.AreaId);
        o.TableId = table.Id; o.TableName = $"{table.Name}{(area != null ? " · " + area.Name : "")}";
        db.SaveChanges();
        return (o.Id, false);
    }

    /// <summary>Tách món sang bàn khác (null = đơn mang về mới).</summary>
    public static int Split(AppDb db, Staff me, int orderId, List<CancelLineReq> lines, int? tableId)
    {
        me.Require(Perm.Order);
        var o = GetOpen(db, orderId);
        if (tableId == o.TableId && tableId != null) throw new BusinessException("Chọn bàn khác để tách");
        if (!lines.Any(l => l.Qty > 0)) throw new BusinessException("Chọn món cần tách");
        var target = OpenForTable(db, tableId, 0, me.Name);
        foreach (var l in lines.Where(l => l.Qty > 0))
        {
            var it = db.OrderItems.FirstOrDefault(i => i.Id == l.ItemId && i.OrderId == o.Id) ?? throw new BusinessException("Món không thuộc hoá đơn");
            var q = Math.Min(l.Qty, it.Qty);
            if (q >= it.Qty) it.OrderId = target.Id;
            else
            {
                it.Qty -= q;
                db.OrderItems.Add(new OrderItem { OrderId = target.Id, MenuItemId = it.MenuItemId, SizeId = it.SizeId, Name = it.Name, SizeName = it.SizeName, Options = it.Options, UnitPrice = it.UnitPrice, Qty = q, Note = it.Note, Station = it.Station, Status = it.Status, Source = it.Source, SentAt = it.SentAt, CreatedAt = it.CreatedAt });
            }
        }
        db.SaveChanges();
        if (!db.OrderItems.Any(i => i.OrderId == o.Id)) { o.Status = "cancelled"; o.ClosedAt = DateTime.Now; o.Note = $"Đã tách hết sang {target.Code}"; db.SaveChanges(); }
        return target.Id;
    }

    public static List<Order> List(AppDb db, string status, DateTime? from = null, DateTime? to = null)
    {
        var q = db.Orders.AsNoTracking().Where(o => o.Status == status);
        if (status == "open") return q.OrderBy(o => o.OpenedAt).ToList();
        var f = (from ?? DateTime.Today).Date; var t = (to ?? f).Date.AddDays(1);
        return q.Where(o => (o.ClosedAt ?? o.OpenedAt) >= f && (o.ClosedAt ?? o.OpenedAt) < t).OrderByDescending(o => o.ClosedAt ?? o.OpenedAt).ToList();
    }

    // ================= Order điện thoại (phía quầy) =================
    public static List<PhoneInboxItem> PhoneInbox(AppDb db)
    {
        var since = DateTime.Now.AddMinutes(-90);
        return db.MobileOrders.AsNoTracking().Where(m => m.Status == "pending" || (m.CreatedAt >= since && m.Status != "pending"))
            .OrderByDescending(m => m.CreatedAt).Take(30).ToList()
            .Select(m => new PhoneInboxItem(m, JsonSerializer.Deserialize<List<PhoneStored>>(m.ItemsJson, Json) ?? new())).ToList();
    }

    public static (int orderId, DateTime batch) AcceptMobile(AppDb db, int id, string byName)
    {
        var m = db.MobileOrders.Find(id) ?? throw new BusinessException("Không tìm thấy order", 404);
        if (m.Status != "pending") throw new BusinessException("Order này đã được xử lý (khách có thể đã huỷ)");
        var o = OpenForTable(db, m.TableId, 0, byName);
        var lines = JsonSerializer.Deserialize<List<PhoneLine>>(m.ItemsJson, Json) ?? new();
        foreach (var l in lines) AddLine(db, o, l.MenuItemId, l.SizeId, l.OptionIds, l.Qty, l.Note, "qr", "sent");
        var now = DateTime.Now;
        foreach (var e in db.ChangeTracker.Entries<OrderItem>().Where(e => e.State == EntityState.Added)) e.Entity.SentAt = now;
        m.Status = "accepted"; m.OrderId = o.Id;
        o.PrintRequested = false;
        db.SaveChanges();
        return (o.Id, now);
    }

    public static void RejectMobile(AppDb db, int id, string? reason)
    {
        var m = db.MobileOrders.Find(id) ?? throw new BusinessException("Không tìm thấy order", 404);
        if (m.Status != "pending") throw new BusinessException("Order này đã được xử lý");
        m.Status = "rejected"; m.Reason = string.IsNullOrWhiteSpace(reason) ? "Quán từ chối" : reason!;
        db.SaveChanges();
    }
}
