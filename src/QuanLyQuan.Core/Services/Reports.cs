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

public record BandRow(string Label, int Bills, long Revenue);
public record ItemRow(string Name, double Qty, long Price, long Amount);
public record RevenueReport(DateTime From, DateTime To, long Revenue, int Bills, int Guests, int PhoneBills, long AvgBill, long AvgGuest, long PrevRevenue, double? ChangePct,
    List<BandRow> ByHour, List<BandRow> ByPay, List<ItemRow> ByItem, long Discount, long Fees, int CancelCount, long CancelAmount);
public record HistRow(string Label, long Revenue, long Cost, long Profit);
public record ProfitReport(string Mode, string Period, long Revenue, long TotalCost, long Net, double MarginPct, List<PLLine> Lines, List<HistRow> History);
public record PayRow(int Id, string Name, string Role, long HourlyWage, int Days, double Hours, long Amount, bool Open);
public record PayrollReport(DateTime Month, List<PayRow> Rows, long Total);

public static class Reports
{
    static List<OrderItem> ItemsOf(AppDb db, List<int> orderIds) => db.OrderItems.Where(i => orderIds.Contains(i.OrderId)).ToList();

    static List<Order> PaidBetween(AppDb db, DateTime f, DateTime t)
        => db.Orders.Where(o => o.Status == "paid" && o.ClosedAt >= f && o.ClosedAt < t).ToList();

    // ================= SẢN LƯỢNG & NGUYÊN LIỆU TRONG NGÀY =================
    public static UsageResult Usage(AppDb db, DateTime day)
    {
        var s = db.GetSettings();
        var f = day.Date; var t = f.AddDays(1);
        var orders = PaidBetween(db, f, t);
        var items = ItemsOf(db, orders.Select(o => o.Id).ToList());
        var prevOrders = PaidBetween(db, f.AddDays(-7), t.AddDays(-7));
        var prevItems = ItemsOf(db, prevOrders.Select(o => o.Id).ToList());
        var sold = items.GroupBy(i => i.MenuItemId).Select(g => new SoldRow(g.Key, g.First().Name, g.Sum(x => x.Qty),
                prevItems.Where(p => p.MenuItemId == g.Key).Sum(p => p.Qty), g.Sum(x => (long)Math.Round(x.UnitPrice * x.Qty))))
            .OrderByDescending(x => x.Qty).ToList();

        var ings = db.Ingredients.ToDictionary(i => i.Id);
        var moves = db.StockMoves.Where(m => m.Time >= f && m.Time < t).ToList();
        var after = db.StockMoves.Where(m => m.Time >= t).GroupBy(m => m.IngredientId).Select(g => new { g.Key, q = g.Sum(x => x.Qty) }).ToList();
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
    public static ForecastResult Forecast(AppDb db, DateTime day, double? bufferPct)
    {
        var s = db.GetSettings();
        var buffer = bufferPct ?? s.ForecastBufferPct;
        var f = day.Date;
        // số phần theo (món, size) của 4 ngày cùng thứ gần nhất
        var hist = new List<OrderItem>();
        int weeks = 0;
        for (int k = 1; k <= 4; k++)
        {
            var d = f.AddDays(-7 * k);
            var os = PaidBetween(db, d, d.AddDays(1));
            if (os.Count == 0) continue;
            weeks++;
            hist.AddRange(ItemsOf(db, os.Select(o => o.Id).ToList()));
        }
        double divisor = weeks;
        if (weeks == 0)
        {
            // chưa đủ lịch sử cùng thứ → dùng trung bình 7 ngày gần nhất
            var end = DateTime.Today.AddDays(1);
            var os = PaidBetween(db, end.AddDays(-7), end);
            var days = os.Select(o => o.ClosedAt!.Value.Date).Distinct().Count();
            if (days > 0) { hist.AddRange(ItemsOf(db, os.Select(o => o.Id).ToList())); divisor = days; }
        }
        var resv = db.Reservations.Where(r => r.Time >= f && r.Time < f.AddDays(1) && (r.Status == "pending" || r.Status == "confirmed")).ToList();
        int people = resv.Sum(r => r.People);
        // số phần trung bình / khách (28 ngày)
        var last = db.Orders.Where(o => o.Status == "paid" && o.ClosedAt >= DateTime.Today.AddDays(-28) && o.Guests > 0).ToList();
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

        var recipes = db.Recipes.ToList();
        var ings = db.Ingredients.Where(i => i.Active).ToDictionary(i => i.Id);
        var sups = db.Suppliers.ToDictionary(x => x.Id, x => x.Name);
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
    public static RevenueReport Revenue(AppDb db, DateTime from, DateTime to)
    {
        var f = from.Date; var t = to.Date.AddDays(1);
        var orders = PaidBetween(db, f, t);
        var items = ItemsOf(db, orders.Select(o => o.Id).ToList());
        long rev = orders.Sum(o => o.Total);
        int bills = orders.Count, guests = orders.Sum(o => o.Guests);
        var phoneIds = items.Where(i => i.Source == "qr").Select(i => i.OrderId).Distinct().Count();
        var span = (t - f).TotalDays;
        var pf = span <= 1 ? f.AddDays(-7) : f.AddDays(-span); var pt = span <= 1 ? t.AddDays(-7) : f;
        long prevRev = (PaidBetween(db, pf, pt)).Sum(o => o.Total);
        var bands = new (string label, int h1, int h2)[] { ("Trước 06:00", 0, 6), ("06:00 – 09:00", 6, 9), ("09:00 – 11:00", 9, 11), ("11:00 – 14:00", 11, 14), ("14:00 – 17:00", 14, 17), ("17:00 – 20:00", 17, 20), ("20:00 – 22:00", 20, 22), ("Sau 22:00", 22, 24) };
        var byHour = bands.Select(b =>
        {
            var os = orders.Where(o => o.ClosedAt!.Value.Hour >= b.h1 && o.ClosedAt!.Value.Hour < b.h2).ToList();
            return new BandRow(b.label, os.Count, os.Sum(o => o.Total));
        }).Where(x => x.Bills > 0 || (x.Label != "Trước 06:00" && x.Label != "Sau 22:00")).ToList();
        var methods = new[] { ("cash", "Tiền mặt"), ("transfer", "Chuyển khoản QR"), ("card", "Thẻ") };
        var byPay = methods.Select(m => new BandRow(m.Item2, orders.Count(o => o.PayMethod == m.Item1), orders.Where(o => o.PayMethod == m.Item1).Sum(o => o.Total))).ToList();
        var byItem = items.GroupBy(i => i.MenuItemId).Select(g => new ItemRow(g.First().Name, g.Sum(x => x.Qty), g.First().UnitPrice, g.Sum(x => (long)Math.Round(x.UnitPrice * x.Qty))))
            .OrderByDescending(x => x.Amount).ToList();
        long discount = orders.Sum(o => o.Discount);
        long fees = orders.Sum(o => o.ServiceFee + o.Vat + o.Rounding);
        var cancels = db.CancelLogs.Where(c => c.Time >= f && c.Time < t).ToList();
        return new RevenueReport(f, t.AddDays(-1), rev, bills, guests, phoneIds, bills > 0 ? rev / bills : 0, guests > 0 ? rev / guests : 0,
            prevRev, prevRev > 0 ? Math.Round((rev - prevRev) * 100.0 / prevRev, 1) : null, byHour, byPay, byItem, discount, fees, cancels.Count, cancels.Sum(c => c.Amount));
    }

    // ================= LỢI NHUẬN =================
    public static ProfitCore ProfitFor(AppDb db, DateTime f, DateTime t)
    {
        var orders = PaidBetween(db, f, t);
        long rev = orders.Sum(o => o.Total), cogs = orders.Sum(o => o.Cost);
        var moves = db.StockMoves.Where(m => m.Time >= f && m.Time < t && (m.Type == "waste" || m.Type == "adjust")).ToList();
        // điều chỉnh tồn ban đầu của nguyên liệu mới không tính là hao hụt
        long waste = (long)Math.Round(moves.Where(m => m.Ref != "Tồn ban đầu").Sum(m => -m.Qty * m.UnitCost));
        // lương
        var staff = db.Staff.ToDictionary(x => x.Id);
        var entries = db.TimeEntries.Where(e => e.In < t && (e.Out == null || e.Out > f)).ToList();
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
        var fixedList = db.Expenses.Where(x => x.Kind == "fixed" && x.Active).ToList();
        var firstOrder = db.Orders.OrderBy(o => o.OpenedAt).Select(o => (DateTime?)o.OpenedAt).FirstOrDefault();
        var startDay = firstOrder?.Date ?? DateTime.MaxValue;
        var fixedRes = new List<(string, long)>();
        foreach (var x in fixedList)
        {
            double sum = 0;
            for (var d = f; d < t; d = d.AddDays(1))
                if (d >= startDay && d <= DateTime.Today) sum += x.Amount / (double)DateTime.DaysInMonth(d.Year, d.Month);
            fixedRes.Add((x.Name, (long)Math.Round(sum)));
        }
        var extras = db.Expenses.Where(x => x.Kind == "extra" && x.Date >= f && x.Date < t).ToList();
        var extraRes = extras.GroupBy(x => string.IsNullOrWhiteSpace(x.Group) ? "Khác" : x.Group).Select(g => ("Phát sinh: " + g.Key.ToLowerInvariant(), g.Sum(x => x.Amount))).ToList();
        return new ProfitCore(rev, cogs, waste, (long)Math.Round(wages), fixedRes, extraRes);
    }

    public static ProfitReport Profit(AppDb db, string mode, DateTime date)
    {
        DateTime f, t; string period;
        var hist = new List<HistRow>();
        if (mode == "month")
        {
            f = new DateTime(date.Year, date.Month, 1); t = f.AddMonths(1);
            period = $"Tháng {f:MM/yyyy}";
            for (int k = 5; k >= 0; k--)
            {
                var a = f.AddMonths(-k); var b = a.AddMonths(1);
                var p = ProfitFor(db, a, b);
                hist.Add(new HistRow($"Tháng {a:MM/yyyy}", p.Revenue, p.TotalCost, p.Net));
            }
        }
        else
        {
            f = date.Date; t = f.AddDays(1);
            period = $"{DayName(f)}, {f:dd/MM/yyyy}";
            for (int k = 13; k >= 0; k--)
            {
                var a = f.AddDays(-k);
                var p = ProfitFor(db, a, a.AddDays(1));
                hist.Add(new HistRow($"{DayName(a)}, {a:dd/MM}", p.Revenue, p.TotalCost, p.Net));
            }
        }
        var c = ProfitFor(db, f, t);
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
        return new ProfitReport(mode, period, c.Revenue, c.TotalCost, c.Net, c.Revenue > 0 ? Math.Round(c.Net * 100.0 / c.Revenue, 1) : 0, lines, hist);
    }

    public static string DayName(DateTime d) => d.DayOfWeek switch
    {
        DayOfWeek.Monday => "Thứ 2", DayOfWeek.Tuesday => "Thứ 3", DayOfWeek.Wednesday => "Thứ 4", DayOfWeek.Thursday => "Thứ 5",
        DayOfWeek.Friday => "Thứ 6", DayOfWeek.Saturday => "Thứ 7", _ => "CN"
    };

    // ================= LƯƠNG =================
    public static PayrollReport Payroll(AppDb db, DateTime month)
    {
        var f = new DateTime(month.Year, month.Month, 1); var t = f.AddMonths(1);
        var staff = db.Staff.OrderBy(s => s.Id).ToList();
        var entries = db.TimeEntries.Where(e => e.In >= f && e.In < t).ToList();
        var rows = staff.Select(s =>
        {
            var es = entries.Where(e => e.StaffId == s.Id).ToList();
            double hours = es.Sum(e => ((e.Out ?? DateTime.Now) - e.In).TotalHours);
            return new PayRow(s.Id, s.Name, s.Role, s.HourlyWage, es.Select(e => e.In.Date).Distinct().Count(), Math.Round(hours, 2), (long)Math.Round(hours * s.HourlyWage), es.Any(e => e.Out == null));
        }).Where(r => r.Hours > 0 || staff.First(s => s.Id == r.Id).Active).ToList();
        return new PayrollReport(f, rows, rows.Sum(r => r.Amount));
    }
}
