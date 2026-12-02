using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;

namespace QuanLyQuan.Services;

public record SoldRow(int MenuItemId, string Name, double Qty, double PrevQty, long Amount);
public record UsageRow(int IngredientId, string Name, string Unit, double Theory, double Actual, double Diff, double? DiffPct, bool Over, double Left);
public record UsageResult(DateTime Date, List<SoldRow> Sold, double TotalQty, List<UsageRow> Rows, double AllowPct);

public record ForecastItem(int MenuItemId, string Name, double Avg, double Forecast);
public record ForecastRow(int IngredientId, string Name, string Unit, double Need, double Stock, double Buy, string BuyText, long Cost, string Supplier);
public record ForecastResult(DateTime Date, int Weeks, int ResvCount, int ResvPeople, double BufferPct, List<ForecastItem> Items, List<ForecastRow> Rows, long TotalCost);

public record PLLine(string Label, long Value, string Kind);
public record ProfitCore(long Revenue, long Cogs, long Waste, long Wages, List<(string name, long amount)> Fixed, List<(string name, long amount)> Extras)
{
    public long Gross => Revenue - Cogs - Waste;
    public long Opex => Wages + Fixed.Sum(x => x.amount) + Extras.Sum(x => x.amount);
    public long Net => Gross - Opex;
    public long TotalCost => Cogs + Waste + Opex;
}

public static class Reports
{
    static List<OrderItem> ItemsOf(AppDb db, List<int> orderIds) => db.OrderItems.Where(i => orderIds.Contains(i.OrderId)).ToList();

    static async Task<List<Order>> PaidBetween(AppDb db, DateTime f, DateTime t)
        => await db.Orders.Where(o => o.Status == "paid" && o.ClosedAt >= f && o.ClosedAt < t).ToListAsync();

    // ================= SẢN LƯỢNG & NGUYÊN LIỆU TRONG NGÀY =================
    public static async Task<UsageResult> Usage(AppDb db, DateTime day)
    {
        var s = await db.GetSettings();
        var f = day.Date; var t = f.AddDays(1);
        var orders = await PaidBetween(db, f, t);
        var items = ItemsOf(db, orders.Select(o => o.Id).ToList());
        var prevOrders = await PaidBetween(db, f.AddDays(-7), t.AddDays(-7));
        var prevItems = ItemsOf(db, prevOrders.Select(o => o.Id).ToList());
        var sold = items.GroupBy(i => i.MenuItemId).Select(g => new SoldRow(g.Key, g.First().Name, g.Sum(x => x.Qty),
                prevItems.Where(p => p.MenuItemId == g.Key).Sum(p => p.Qty), g.Sum(x => (long)Math.Round(x.UnitPrice * x.Qty))))
            .OrderByDescending(x => x.Qty).ToList();

        var ings = await db.Ingredients.ToDictionaryAsync(i => i.Id);
        var moves = await db.StockMoves.Where(m => m.Time >= f && m.Time < t).ToListAsync();
        var after = await db.StockMoves.Where(m => m.Time >= t).GroupBy(m => m.IngredientId).Select(g => new { g.Key, q = g.Sum(x => x.Qty) }).ToListAsync();
        var rows = new List<UsageRow>();
        foreach (var g in moves.GroupBy(m => m.IngredientId))
        {
            if (!ings.TryGetValue(g.Key, out var ing)) continue;
            double theory = -g.Where(m => m.Type == "sale").Sum(m => m.Qty);
            double waste = -g.Where(m => m.Type == "waste").Sum(m => m.Qty);
            double adjust = g.Where(m => m.Type == "adjust" && m.Ref != "Tồn ban đầu").Sum(m => m.Qty);
            double actual = theory + waste - adjust;
            double diff = actual - theory;
            double? pct = theory > 0 ? diff / theory * 100 : null;
            bool over = pct != null ? pct > s.WasteAllowPct : diff > 0.000001;
            double left = ing.Stock - (after.FirstOrDefault(a => a.Key == ing.Id)?.q ?? 0);
            if (theory == 0 && waste == 0 && adjust == 0) continue;
            rows.Add(new UsageRow(ing.Id, ing.Name, ing.Unit, Math.Round(theory, 4), Math.Round(actual, 4), Math.Round(diff, 4), pct == null ? null : Math.Round(pct.Value, 1), over, Math.Round(left, 4)));
        }
        return new UsageResult(f, sold, sold.Sum(x => x.Qty), rows.OrderByDescending(r => r.Over).ThenBy(r => r.Name).ToList(), s.WasteAllowPct);
    }

    // ================= DỰ TRÙ =================
    public static async Task<ForecastResult> Forecast(AppDb db, DateTime day, double? bufferPct)
    {
        var s = await db.GetSettings();
        var buffer = bufferPct ?? s.ForecastBufferPct;
        var f = day.Date;
        // số phần theo (món, size) của 4 ngày cùng thứ gần nhất
        var hist = new List<OrderItem>();
        int weeks = 0;
        for (int k = 1; k <= 4; k++)
        {
            var d = f.AddDays(-7 * k);
            var os = await PaidBetween(db, d, d.AddDays(1));
            if (os.Count == 0) continue;
            weeks++;
            hist.AddRange(ItemsOf(db, os.Select(o => o.Id).ToList()));
        }
        double divisor = weeks;
        if (weeks == 0)
        {
            // chưa đủ lịch sử cùng thứ → dùng trung bình 7 ngày gần nhất
            var end = DateTime.Today.AddDays(1);
            var os = await PaidBetween(db, end.AddDays(-7), end);
            var days = os.Select(o => o.ClosedAt!.Value.Date).Distinct().Count();
            if (days > 0) { hist.AddRange(ItemsOf(db, os.Select(o => o.Id).ToList())); divisor = days; }
        }
        var resv = await db.Reservations.Where(r => r.Time >= f && r.Time < f.AddDays(1) && (r.Status == "pending" || r.Status == "confirmed")).ToListAsync();
        int people = resv.Sum(r => r.People);
        // số phần trung bình / khách (28 ngày)
        var last = await db.Orders.Where(o => o.Status == "paid" && o.ClosedAt >= DateTime.Today.AddDays(-28) && o.Guests > 0).ToListAsync();
        double ppg = 0;
        if (last.Count > 0)
        {
            var q = ItemsOf(db, last.Select(o => o.Id).ToList()).Sum(i => i.Qty);
            ppg = q / Math.Max(1, last.Sum(o => o.Guests));
        }
        double avgTotal = divisor > 0 ? hist.Sum(i => i.Qty) / divisor : 0;
        double extra = avgTotal > 0 ? people * ppg / avgTotal : 0;
        double factor = (1 + extra) * (1 + buffer / 100.0);

        var bySize = hist.GroupBy(i => (i.MenuItemId, i.SizeId)).Select(g => (g.Key.MenuItemId, g.Key.SizeId, qty: g.Sum(x => x.Qty) / divisor)).ToList();
        var items = hist.GroupBy(i => i.MenuItemId).Select(g => new ForecastItem(g.Key, g.First().Name, Math.Round(g.Sum(x => x.Qty) / divisor, 1), Math.Ceiling(g.Sum(x => x.Qty) / divisor * factor)))
            .OrderByDescending(x => x.Forecast).ToList();

        var recipes = await db.Recipes.ToListAsync();
        var ings = await db.Ingredients.Where(i => i.Active).ToDictionaryAsync(i => i.Id);
        var sups = await db.Suppliers.ToDictionaryAsync(x => x.Id, x => x.Name);
        var need = new Dictionary<int, double>();
        foreach (var (mid, sid, qty) in bySize)
            foreach (var (ing, per) in Calc.Usage(mid, sid, recipes, ings))
                need[ing.Id] = need.GetValueOrDefault(ing.Id) + per * Math.Ceiling(Math.Round(qty * factor, 6));
        var rows = new List<ForecastRow>();
        foreach (var ing in ings.Values)
        {
            var n = need.GetValueOrDefault(ing.Id);
            // nguyên liệu không có trong dự trù nhưng đang dưới mức tối thiểu cũng đề xuất mua
            double target = Math.Max(n, n > 0 ? 0 : (ing.Stock < ing.MinStock ? ing.MinStock : 0));
            if (target <= 0) continue;
            double buy = 0;
            if (target > ing.Stock)
            {
                var pack = ing.PackSize > 0 ? ing.PackSize : 1;
                buy = Math.Ceiling(Math.Round((target - ing.Stock) / pack, 6)) * pack;
            }
            var packs = ing.PackSize > 0 && !string.IsNullOrEmpty(ing.PackName) && buy > 0 ? $" ({Math.Round(buy / ing.PackSize)} {ing.PackName})" : "";
            rows.Add(new ForecastRow(ing.Id, ing.Name, ing.Unit, Math.Round(n, 3), Math.Round(ing.Stock, 3), Math.Round(buy, 3),
                buy > 0 ? $"{Calc.Qty(buy)} {ing.Unit}{packs}" : "Đủ, không mua", (long)Math.Round(buy * ing.LastPrice),
                ing.SupplierId == null ? "" : sups.GetValueOrDefault(ing.SupplierId.Value, "")));
        }
        rows = rows.OrderByDescending(r => r.Buy > 0).ThenByDescending(r => r.Cost).ThenBy(r => r.Name).ToList();
        return new ForecastResult(f, weeks, resv.Count, people, buffer, items, rows, rows.Sum(r => r.Cost));
    }

    // ================= DOANH THU =================
    public static async Task<object> Revenue(AppDb db, DateTime from, DateTime to)
    {
        var f = from.Date; var t = to.Date.AddDays(1);
        var orders = await PaidBetween(db, f, t);
        var items = ItemsOf(db, orders.Select(o => o.Id).ToList());
        long rev = orders.Sum(o => o.Total);
        int bills = orders.Count, guests = orders.Sum(o => o.Guests);
        var phoneIds = items.Where(i => i.Source == "qr").Select(i => i.OrderId).Distinct().Count();
        var span = (t - f).TotalDays;
        var pf = span <= 1 ? f.AddDays(-7) : f.AddDays(-span); var pt = span <= 1 ? t.AddDays(-7) : f;
        long prevRev = (await PaidBetween(db, pf, pt)).Sum(o => o.Total);
        var bands = new (string label, int h1, int h2)[] { ("Trước 06:00", 0, 6), ("06:00 – 09:00", 6, 9), ("09:00 – 11:00", 9, 11), ("11:00 – 14:00", 11, 14), ("14:00 – 17:00", 14, 17), ("17:00 – 20:00", 17, 20), ("20:00 – 22:00", 20, 22), ("Sau 22:00", 22, 24) };
        var byHour = bands.Select(b =>
        {
            var os = orders.Where(o => o.ClosedAt!.Value.Hour >= b.h1 && o.ClosedAt!.Value.Hour < b.h2).ToList();
            return new { b.label, bills = os.Count, revenue = os.Sum(o => o.Total) };
        }).Where(x => x.bills > 0 || (x.label != "Trước 06:00" && x.label != "Sau 22:00")).ToList();
        var methods = new[] { ("cash", "Tiền mặt"), ("transfer", "Chuyển khoản QR"), ("card", "Thẻ") };
        var byPay = methods.Select(m => new { label = m.Item2, bills = orders.Count(o => o.PayMethod == m.Item1), revenue = orders.Where(o => o.PayMethod == m.Item1).Sum(o => o.Total) }).ToList();
        var byItem = items.GroupBy(i => i.MenuItemId).Select(g => new { name = g.First().Name, qty = g.Sum(x => x.Qty), price = g.First().UnitPrice, amount = g.Sum(x => (long)Math.Round(x.UnitPrice * x.Qty)) })
            .OrderByDescending(x => x.amount).ToList();
        long discount = orders.Sum(o => o.Discount);
        long fees = orders.Sum(o => o.ServiceFee + o.Vat + o.Rounding);
        var cancels = await db.CancelLogs.Where(c => c.Time >= f && c.Time < t).ToListAsync();
        return new
        {
            from = f, to = t.AddDays(-1), revenue = rev, bills, guests, phoneBills = phoneIds,
            avgBill = bills > 0 ? rev / bills : 0, avgGuest = guests > 0 ? rev / guests : 0,
            prevRevenue = prevRev, changePct = prevRev > 0 ? Math.Round((rev - prevRev) * 100.0 / prevRev, 1) : (double?)null,
            byHour, byPay, byItem, discount, fees,
            cancelCount = cancels.Count, cancelAmount = cancels.Sum(c => c.Amount)
        };
    }

    // ================= LỢI NHUẬN =================
    public static async Task<ProfitCore> ProfitFor(AppDb db, DateTime f, DateTime t)
    {
        var orders = await PaidBetween(db, f, t);
        long rev = orders.Sum(o => o.Total), cogs = orders.Sum(o => o.Cost);
        var moves = await db.StockMoves.Where(m => m.Time >= f && m.Time < t && (m.Type == "waste" || m.Type == "adjust")).ToListAsync();
        // điều chỉnh tồn ban đầu của nguyên liệu mới không tính là hao hụt
        long waste = (long)Math.Round(moves.Where(m => m.Ref != "Tồn ban đầu").Sum(m => -m.Qty * m.UnitCost));
        // lương
        var staff = await db.Staff.ToDictionaryAsync(x => x.Id);
        var entries = await db.TimeEntries.Where(e => e.In < t && (e.Out == null || e.Out > f)).ToListAsync();
        double wages = 0;
        foreach (var e in entries)
        {
            var a = e.In < f ? f : e.In;
            var b = (e.Out ?? DateTime.Now) > t ? t : (e.Out ?? DateTime.Now);
            if (b <= a) continue;
            wages += (b - a).TotalHours * (staff.GetValueOrDefault(e.StaffId)?.HourlyWage ?? 0);
        }
        // chi phí cố định chia đều theo ngày
        // chỉ tính từ ngày quán bắt đầu bán trên phần mềm đến hôm nay
        var fixedList = await db.Expenses.Where(x => x.Kind == "fixed" && x.Active).ToListAsync();
        var firstOrder = await db.Orders.OrderBy(o => o.OpenedAt).Select(o => (DateTime?)o.OpenedAt).FirstOrDefaultAsync();
        var startDay = firstOrder?.Date ?? DateTime.MaxValue;
        var fixedRes = new List<(string, long)>();
        foreach (var x in fixedList)
        {
            double sum = 0;
            for (var d = f; d < t; d = d.AddDays(1))
                if (d >= startDay && d <= DateTime.Today) sum += x.Amount / (double)DateTime.DaysInMonth(d.Year, d.Month);
            fixedRes.Add((x.Name, (long)Math.Round(sum)));
        }
        var extras = await db.Expenses.Where(x => x.Kind == "extra" && x.Date >= f && x.Date < t).ToListAsync();
        var extraRes = extras.GroupBy(x => string.IsNullOrWhiteSpace(x.Group) ? "Khác" : x.Group).Select(g => ("Phát sinh: " + g.Key.ToLowerInvariant(), g.Sum(x => x.Amount))).ToList();
        return new ProfitCore(rev, cogs, waste, (long)Math.Round(wages), fixedRes, extraRes);
    }

    public static async Task<object> Profit(AppDb db, string mode, DateTime date)
    {
        DateTime f, t; string period;
        var hist = new List<object>();
        if (mode == "month")
        {
            f = new DateTime(date.Year, date.Month, 1); t = f.AddMonths(1);
            period = $"Tháng {f:MM/yyyy}";
            for (int k = 5; k >= 0; k--)
            {
                var a = f.AddMonths(-k); var b = a.AddMonths(1);
                var p = await ProfitFor(db, a, b);
                hist.Add(new { label = $"Tháng {a:MM/yyyy}", revenue = p.Revenue, cost = p.TotalCost, profit = p.Net });
            }
        }
        else
        {
            f = date.Date; t = f.AddDays(1);
            period = $"{DayName(f)}, {f:dd/MM/yyyy}";
            for (int k = 13; k >= 0; k--)
            {
                var a = f.AddDays(-k);
                var p = await ProfitFor(db, a, a.AddDays(1));
                hist.Add(new { label = $"{DayName(a)}, {a:dd/MM}", revenue = p.Revenue, cost = p.TotalCost, profit = p.Net });
            }
        }
        var c = await ProfitFor(db, f, t);
        var lines = new List<PLLine>
        {
            new("Doanh thu (đã trừ giảm giá)", c.Revenue, "head"),
            new("− Giá vốn nguyên liệu (theo định lượng)", -c.Cogs, ""),
            new("− Hao hụt nguyên liệu (huỷ món, xuất huỷ, kiểm kho)", -c.Waste, ""),
            new("= Lãi gộp", c.Gross, "sub"),
            new("− Lương nhân viên (từ chấm công)", -c.Wages, ""),
        };
        foreach (var (n, a) in c.Fixed) lines.Add(new("− " + n + (mode == "month" ? "" : " (chia theo ngày)"), -a, ""));
        foreach (var (n, a) in c.Extras) lines.Add(new("− " + n, -a, ""));
        lines.Add(new("= Lợi nhuận ròng", c.Net, "total"));
        return new { mode, period, revenue = c.Revenue, totalCost = c.TotalCost, net = c.Net, marginPct = c.Revenue > 0 ? Math.Round(c.Net * 100.0 / c.Revenue, 1) : 0, lines, history = hist };
    }

    public static string DayName(DateTime d) => d.DayOfWeek switch
    {
        DayOfWeek.Monday => "Thứ 2", DayOfWeek.Tuesday => "Thứ 3", DayOfWeek.Wednesday => "Thứ 4", DayOfWeek.Thursday => "Thứ 5",
        DayOfWeek.Friday => "Thứ 6", DayOfWeek.Saturday => "Thứ 7", _ => "CN"
    };

    // ================= LƯƠNG =================
    public static async Task<object> Payroll(AppDb db, DateTime month)
    {
        var f = new DateTime(month.Year, month.Month, 1); var t = f.AddMonths(1);
        var staff = await db.Staff.OrderBy(s => s.Id).ToListAsync();
        var entries = await db.TimeEntries.Where(e => e.In >= f && e.In < t).ToListAsync();
        var rows = staff.Select(s =>
        {
            var es = entries.Where(e => e.StaffId == s.Id).ToList();
            double hours = es.Sum(e => ((e.Out ?? DateTime.Now) - e.In).TotalHours);
            return new { s.Id, s.Name, s.Role, s.HourlyWage, days = es.Select(e => e.In.Date).Distinct().Count(), hours = Math.Round(hours, 2), amount = (long)Math.Round(hours * s.HourlyWage), open = es.Any(e => e.Out == null) };
        }).Where(r => r.hours > 0 || staff.First(s => s.Id == r.Id).Active).ToList();
        return new { month = f, rows, total = rows.Sum(r => r.amount) };
    }
}
