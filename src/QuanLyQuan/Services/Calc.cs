using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;

namespace QuanLyQuan.Services;

public record Totals(long Subtotal, long Discount, long ServiceFee, long Vat, long Rounding, long Total);

public static class Calc
{
    public static Totals ComputeTotals(IEnumerable<OrderItem> items, Order o, ShopSettings s)
    {
        long sub = items.Sum(i => (long)Math.Round(i.UnitPrice * i.Qty));
        long disc = (long)Math.Round(sub * o.DiscountPct / 100.0) + o.DiscountAmount;
        if (disc > sub) disc = sub;
        if (disc < 0) disc = 0;
        long after = sub - disc;
        long svc = (long)Math.Round(after * s.ServicePct / 100.0);
        long vat = (long)Math.Round((after + svc) * s.VatPct / 100.0);
        long raw = after + svc + vat;
        long total = raw;
        if (s.RoundTo > 0) total = (long)(Math.Round(raw / (double)s.RoundTo, MidpointRounding.AwayFromZero) * s.RoundTo);
        return new Totals(sub, disc, svc, vat, total - raw, total);
    }

    public static async Task<Totals> Recompute(AppDb db, Order o)
    {
        var s = await db.GetSettings();
        var items = await db.OrderItems.Where(i => i.OrderId == o.Id).ToListAsync();
        var t = ComputeTotals(items, o, s);
        o.Subtotal = t.Subtotal; o.Discount = t.Discount; o.ServiceFee = t.ServiceFee; o.Vat = t.Vat; o.Rounding = t.Rounding; o.Total = t.Total;
        return t;
    }

    /// <summary>Nguyên liệu dùng cho 1 phần món (đơn vị kho), gồm dòng chung + dòng riêng của size.</summary>
    public static List<(Ingredient ing, double qty)> Usage(int menuItemId, int? sizeId, List<RecipeLine> recipes, Dictionary<int, Ingredient> ings)
    {
        var res = new List<(Ingredient, double)>();
        foreach (var r in recipes.Where(r => r.MenuItemId == menuItemId && (r.SizeId == null || r.SizeId == sizeId)))
        {
            if (!ings.TryGetValue(r.IngredientId, out var ing)) continue;
            res.Add((ing, r.Qty / (ing.Factor <= 0 ? 1 : ing.Factor)));
        }
        return res;
    }

    public static long UnitCost(int menuItemId, int? sizeId, List<RecipeLine> recipes, Dictionary<int, Ingredient> ings)
        => (long)Math.Round(Usage(menuItemId, sizeId, recipes, ings).Sum(u => u.qty * u.ing.LastPrice));

    /// <summary>Trừ kho cho danh sách món (bán hoặc huỷ sau khi đã làm).</summary>
    public static async Task Deduct(AppDb db, IEnumerable<(int menuItemId, int? sizeId, double qty)> lines, string type, string reference, string byName)
    {
        var recipes = await db.Recipes.ToListAsync();
        var ings = await db.Ingredients.ToDictionaryAsync(x => x.Id);
        var agg = new Dictionary<int, double>();
        foreach (var (mid, sid, q) in lines)
            foreach (var (ing, perUnit) in Usage(mid, sid, recipes, ings))
                agg[ing.Id] = agg.GetValueOrDefault(ing.Id) + perUnit * q;
        var now = DateTime.Now;
        foreach (var (id, q) in agg)
        {
            if (q == 0) continue;
            var ing = ings[id];
            ing.Stock = Math.Round(ing.Stock - q, 6);
            db.StockMoves.Add(new StockMove { IngredientId = id, Type = type, Qty = -Math.Round(q, 6), UnitCost = ing.LastPrice, Ref = reference, ByName = byName, Time = now });
        }
    }

    public static string Money(long v) => v.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(",", ".") + "đ";
    public static string Num(long v) => v.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(",", ".");
    public static string Qty(double v)
    {
        var r = Math.Round(v, 3);
        return r.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture).Replace(".", ",");
    }
}
