using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;
using QuanLyQuan.Services;

namespace QuanLyQuan.Api;

public record IngredientReq(string Name, string Group, string Unit, string RecipeUnit, double Factor, double MinStock, long LastPrice, double PackSize, string PackName, int? SupplierId, double? Stock, bool Active = true);
public record SupplierReq(string Name, string Phone, string Note);
public record ReceiptLineReq(int IngredientId, double Qty, long UnitPrice);
public record ReceiptReq(int? SupplierId, List<ReceiptLineReq> Lines, long Paid, string? Note, bool Draft);
public record WasteReq(int IngredientId, double Qty, string Reason);
public record CountLine(int IngredientId, double Actual);
public record StocktakeReq(List<CountLine> Lines, string? Note);

public static class InventoryApi
{
    public static object IngDto(Ingredient i, Dictionary<int, string> sups) => new
    {
        i.Id, i.Name, i.Group, i.Unit, i.RecipeUnit, i.Factor, i.Stock, i.MinStock, i.LastPrice, i.PackSize, i.PackName, i.SupplierId, i.Active,
        supplier = i.SupplierId == null ? "" : sups.GetValueOrDefault(i.SupplierId.Value, ""),
        status = i.Stock <= 0 ? "out" : i.Stock < i.MinStock ? "low" : "ok",
        value = (long)Math.Round(Math.Max(0, i.Stock) * i.LastPrice)
    };

    public static void MapInventory(this WebApplication app)
    {
        app.MapGet("/api/inv/ingredients", async (AppDb db) =>
        {
            var sups = await db.Suppliers.ToDictionaryAsync(s => s.Id, s => s.Name);
            var list = await db.Ingredients.Where(i => i.Active).OrderBy(i => i.Group).ThenBy(i => i.Name).ToListAsync();
            return Results.Ok(list.Select(i => IngDto(i, sups)));
        }).Need();

        app.MapPost("/api/inv/ingredients", async (IngredientReq req, AppDb db, HttpContext ctx) =>
        {
            var i = new Ingredient();
            Apply(i, req);
            i.Stock = Math.Max(0, req.Stock ?? 0);
            db.Ingredients.Add(i);
            await db.SaveChangesAsync();
            if (i.Stock > 0) { db.StockMoves.Add(new StockMove { IngredientId = i.Id, Type = "adjust", Qty = i.Stock, UnitCost = i.LastPrice, Ref = "Tồn ban đầu", ByName = ctx.Me()!.Name }); await db.SaveChangesAsync(); }
            return Results.Ok(new { i.Id });
        }).Need(Perm.Admin);

        app.MapPut("/api/inv/ingredients/{id:int}", async (int id, IngredientReq req, AppDb db) =>
        {
            var i = await db.Ingredients.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            Apply(i, req);
            await db.SaveChangesAsync();
            return Results.Ok(new { i.Id });
        }).Need(Perm.Admin);

        app.MapGet("/api/inv/suppliers", async (AppDb db) => Results.Ok(await db.Suppliers.OrderBy(s => s.Name).ToListAsync())).Need();
        app.MapPost("/api/inv/suppliers", async (SupplierReq req, AppDb db) =>
        {
            if (string.IsNullOrWhiteSpace(req.Name)) throw new ApiError("Nhập tên nhà cung cấp");
            var s = new Supplier { Name = req.Name.Trim(), Phone = req.Phone ?? "", Note = req.Note ?? "" };
            db.Suppliers.Add(s); await db.SaveChangesAsync();
            return Results.Ok(s);
        }).Need(Perm.Admin);
        app.MapPut("/api/inv/suppliers/{id:int}", async (int id, SupplierReq req, AppDb db) =>
        {
            var s = await db.Suppliers.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            s.Name = req.Name.Trim(); s.Phone = req.Phone ?? ""; s.Note = req.Note ?? "";
            await db.SaveChangesAsync();
            return Results.Ok(s);
        }).Need(Perm.Admin);

        // ---- Phiếu nhập kho ----
        app.MapGet("/api/inv/receipts", async (AppDb db) =>
        {
            var list = await db.Receipts.OrderByDescending(r => r.Date).Take(100).ToListAsync();
            var ids = list.Select(r => r.Id).ToList();
            var lines = await db.ReceiptLines.Where(l => ids.Contains(l.ReceiptId)).ToListAsync();
            var ings = await db.Ingredients.ToDictionaryAsync(i => i.Id);
            return Results.Ok(list.Select(r => new
            {
                r.Id, r.Code, r.Date, r.SupplierId, r.SupplierName, r.CreatedBy, r.Total, r.Paid, r.Note, r.Status,
                lines = lines.Where(l => l.ReceiptId == r.Id).Select(l => new { l.Id, l.IngredientId, l.Qty, l.UnitPrice, name = ings.GetValueOrDefault(l.IngredientId)?.Name, unit = ings.GetValueOrDefault(l.IngredientId)?.Unit, amount = (long)Math.Round(l.Qty * l.UnitPrice) })
            }));
        }).Need(Perm.Admin);

        app.MapPost("/api/inv/receipts", async (ReceiptReq req, AppDb db, HttpContext ctx) =>
        {
            var r = await SaveReceipt(db, null, req, ctx.Me()!.Name);
            return Results.Ok(new { r.Id, r.Code });
        }).Need(Perm.Admin);

        app.MapPut("/api/inv/receipts/{id:int}", async (int id, ReceiptReq req, AppDb db, HttpContext ctx) =>
        {
            var r = await db.Receipts.FindAsync(id) ?? throw new ApiError("Không tìm thấy phiếu", 404);
            if (r.Status != "draft") throw new ApiError("Phiếu đã nhập kho, không sửa được");
            r = await SaveReceipt(db, r, req, ctx.Me()!.Name);
            return Results.Ok(new { r.Id, r.Code });
        }).Need(Perm.Admin);

        app.MapDelete("/api/inv/receipts/{id:int}", async (int id, AppDb db) =>
        {
            var r = await db.Receipts.FindAsync(id) ?? throw new ApiError("Không tìm thấy phiếu", 404);
            if (r.Status != "draft") throw new ApiError("Chỉ xoá được phiếu nháp");
            db.ReceiptLines.RemoveRange(db.ReceiptLines.Where(l => l.ReceiptId == id));
            db.Receipts.Remove(r);
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.Admin);

        // ---- Xuất huỷ ----
        app.MapPost("/api/inv/waste", async (WasteReq req, AppDb db, HttpContext ctx) =>
        {
            var i = await db.Ingredients.FindAsync(req.IngredientId) ?? throw new ApiError("Không tìm thấy nguyên liệu");
            if (req.Qty <= 0) throw new ApiError("Nhập số lượng huỷ");
            if (string.IsNullOrWhiteSpace(req.Reason)) throw new ApiError("Nhập lý do huỷ");
            i.Stock = Math.Round(i.Stock - req.Qty, 6);
            db.StockMoves.Add(new StockMove { IngredientId = i.Id, Type = "waste", Qty = -req.Qty, UnitCost = i.LastPrice, Ref = "Xuất huỷ: " + req.Reason.Trim(), ByName = ctx.Me()!.Name });
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.Admin);

        // ---- Kiểm kho ----
        app.MapPost("/api/inv/stocktake", async (StocktakeReq req, AppDb db, HttpContext ctx) =>
        {
            int changed = 0;
            foreach (var l in req.Lines)
            {
                var i = await db.Ingredients.FindAsync(l.IngredientId);
                if (i == null || l.Actual < 0) continue;
                var diff = Math.Round(l.Actual - i.Stock, 6);
                if (diff == 0) continue;
                i.Stock = l.Actual;
                db.StockMoves.Add(new StockMove { IngredientId = i.Id, Type = "adjust", Qty = diff, UnitCost = i.LastPrice, Ref = "Kiểm kho" + (string.IsNullOrWhiteSpace(req.Note) ? "" : ": " + req.Note), ByName = ctx.Me()!.Name });
                changed++;
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { changed });
        }).Need(Perm.Admin);

        app.MapGet("/api/inv/moves", async (int? ingredientId, DateTime? from, DateTime? to, AppDb db) =>
        {
            var f = (from ?? DateTime.Today.AddDays(-7)).Date; var t = (to ?? DateTime.Today).Date.AddDays(1);
            var q = db.StockMoves.Where(m => m.Time >= f && m.Time < t);
            if (ingredientId != null) q = q.Where(m => m.IngredientId == ingredientId);
            var ings = await db.Ingredients.ToDictionaryAsync(i => i.Id);
            var list = await q.OrderByDescending(m => m.Time).Take(500).ToListAsync();
            return Results.Ok(list.Select(m => new { m.Id, m.Time, m.Type, m.Qty, m.UnitCost, m.Ref, m.ByName, name = ings.GetValueOrDefault(m.IngredientId)?.Name, unit = ings.GetValueOrDefault(m.IngredientId)?.Unit }));
        }).Need(Perm.Admin);

        app.MapGet("/api/inv/usage", async (DateTime? date, AppDb db) => Results.Ok(await Reports.Usage(db, (date ?? DateTime.Today).Date))).Need(Perm.ViewReports);
        app.MapGet("/api/inv/forecast", async (DateTime? date, double? buffer, AppDb db) =>
            Results.Ok(await Reports.Forecast(db, (date ?? DateTime.Today.AddDays(1)).Date, buffer))).Need(Perm.ViewReports);

        // Tạo phiếu nhập nháp theo nhà cung cấp từ dự trù
        app.MapPost("/api/inv/forecast/to-receipts", async (DateTime? date, double? buffer, AppDb db, HttpContext ctx) =>
        {
            var f = await Reports.Forecast(db, (date ?? DateTime.Today.AddDays(1)).Date, buffer);
            var buys = f.Rows.Where(r => r.Buy > 0).ToList();
            if (buys.Count == 0) throw new ApiError("Không có nguyên liệu nào cần mua");
            var ings = await db.Ingredients.ToDictionaryAsync(i => i.Id);
            var codes = new List<string>();
            foreach (var g in buys.GroupBy(b => ings[b.IngredientId].SupplierId))
            {
                var r = await SaveReceipt(db, null, new ReceiptReq(g.Key, g.Select(b => new ReceiptLineReq(b.IngredientId, b.Buy, ings[b.IngredientId].LastPrice)).ToList(), 0, $"Theo dự trù ngày {f.Date:dd/MM}", true), ctx.Me()!.Name);
                codes.Add(r.Code);
            }
            return Results.Ok(new { codes });
        }).Need(Perm.Admin);
    }

    static void Apply(Ingredient i, IngredientReq r)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) throw new ApiError("Nhập tên nguyên liệu");
        if (string.IsNullOrWhiteSpace(r.Unit)) throw new ApiError("Nhập đơn vị");
        i.Name = r.Name.Trim(); i.Group = (r.Group ?? "").Trim(); i.Unit = r.Unit.Trim();
        i.RecipeUnit = string.IsNullOrWhiteSpace(r.RecipeUnit) ? i.Unit : r.RecipeUnit.Trim();
        i.Factor = r.Factor > 0 ? r.Factor : 1;
        if (i.RecipeUnit == i.Unit) i.Factor = 1;
        i.MinStock = Math.Max(0, r.MinStock); i.LastPrice = Math.Max(0, r.LastPrice);
        i.PackSize = r.PackSize > 0 ? r.PackSize : 1; i.PackName = r.PackName ?? ""; i.SupplierId = r.SupplierId; i.Active = r.Active;
    }

    static async Task<StockReceipt> SaveReceipt(AppDb db, StockReceipt? r, ReceiptReq req, string by)
    {
        var lines = (req.Lines ?? new()).Where(l => l.Qty > 0).ToList();
        if (lines.Count == 0) throw new ApiError("Phiếu chưa có nguyên liệu");
        if (r == null) { r = new StockReceipt { Code = await db.NextCode("PN"), CreatedBy = by }; db.Receipts.Add(r); }
        else db.ReceiptLines.RemoveRange(db.ReceiptLines.Where(l => l.ReceiptId == r.Id));
        var sup = req.SupplierId == null ? null : await db.Suppliers.FindAsync(req.SupplierId.Value);
        r.SupplierId = sup?.Id; r.SupplierName = sup?.Name ?? ""; r.Note = req.Note ?? ""; r.Paid = Math.Max(0, req.Paid);
        r.Total = lines.Sum(l => (long)Math.Round(l.Qty * l.UnitPrice));
        r.Status = req.Draft ? "draft" : "done";
        r.Date = DateTime.Now;
        await db.SaveChangesAsync();
        foreach (var l in lines)
        {
            var ing = await db.Ingredients.FindAsync(l.IngredientId) ?? throw new ApiError("Nguyên liệu không tồn tại");
            db.ReceiptLines.Add(new StockReceiptLine { ReceiptId = r.Id, IngredientId = ing.Id, Qty = l.Qty, UnitPrice = l.UnitPrice });
            if (!req.Draft)
            {
                ing.Stock = Math.Round(ing.Stock + l.Qty, 6);
                if (l.UnitPrice > 0) ing.LastPrice = l.UnitPrice;
                db.StockMoves.Add(new StockMove { IngredientId = ing.Id, Type = "receipt", Qty = l.Qty, UnitCost = l.UnitPrice, Ref = r.Code, ByName = by });
            }
        }
        await db.SaveChangesAsync();
        return r;
    }
}
