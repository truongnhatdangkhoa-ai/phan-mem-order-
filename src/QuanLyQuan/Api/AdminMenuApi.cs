using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;
using QuanLyQuan.Services;

namespace QuanLyQuan.Api;

public record CategoryReq(string Name, int Sort);
public record SizeReq(int? Id, string Name, long Extra);
public record OptionReq(int? Id, string Name, long Extra);
public record ItemReq(int CategoryId, string Code, string Name, long Price, string Station, bool ShowOnQr, bool Takeaway, bool OutOfStock, bool Active, List<SizeReq>? Sizes, List<OptionReq>? Options);
public record RecipeLineReq(int IngredientId, double Qty);
public record RecipeReq(int? SizeId, List<RecipeLineReq> Lines);

public static class AdminMenuApi
{
    public static void MapAdminMenu(this WebApplication app)
    {
        app.MapGet("/api/admin/menu", async (AppDb db) =>
        {
            var cats = await db.Categories.OrderBy(c => c.Sort).ToListAsync();
            var items = await db.MenuItems.OrderBy(i => i.Sort).ThenBy(i => i.Name).ToListAsync();
            var sizes = await db.Sizes.OrderBy(s => s.Sort).ToListAsync();
            var opts = await db.Options.ToListAsync();
            var recipes = await db.Recipes.ToListAsync();
            var ings = await db.Ingredients.ToDictionaryAsync(x => x.Id);
            return Results.Ok(new
            {
                categories = cats.Select(c => new { c.Id, c.Name, c.Sort, count = items.Count(i => i.CategoryId == c.Id && i.Active) }),
                items = items.Select(i =>
                {
                    var hasRecipe = recipes.Any(r => r.MenuItemId == i.Id);
                    var firstSize = sizes.Where(s => s.MenuItemId == i.Id).OrderBy(s => s.Sort).FirstOrDefault();
                    long cost = hasRecipe ? Calc.UnitCost(i.Id, firstSize?.Id, recipes, ings) : 0;
                    long sell = i.Price + (firstSize?.Extra ?? 0);
                    return new
                    {
                        i.Id, i.CategoryId, i.Code, i.Name, i.Price, i.Station, i.ShowOnQr, i.Takeaway, i.OutOfStock, i.Active, i.Image, i.UpdatedBy,
                        hasRecipe, cost, margin = hasRecipe && sell > 0 ? Math.Round((sell - cost) * 100.0 / sell) : (double?)null,
                        sizes = sizes.Where(s => s.MenuItemId == i.Id).Select(s => new { s.Id, s.Name, s.Extra }),
                        options = opts.Where(o => o.MenuItemId == i.Id).Select(o => new { o.Id, o.Name, o.Extra })
                    };
                })
            });
        }).Need(Perm.EditMenu);

        app.MapPost("/api/admin/categories", async (CategoryReq req, AppDb db) =>
        {
            if (string.IsNullOrWhiteSpace(req.Name)) throw new ApiError("Nhập tên nhóm");
            var c = new Category { Name = req.Name.Trim(), Sort = req.Sort == 0 ? (await db.Categories.CountAsync()) : req.Sort };
            db.Categories.Add(c); await db.SaveChangesAsync();
            return Results.Ok(c);
        }).Need(Perm.EditMenu);

        app.MapPut("/api/admin/categories/{id:int}", async (int id, CategoryReq req, AppDb db) =>
        {
            var c = await db.Categories.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            c.Name = req.Name.Trim(); c.Sort = req.Sort;
            await db.SaveChangesAsync();
            return Results.Ok(c);
        }).Need(Perm.EditMenu);

        app.MapDelete("/api/admin/categories/{id:int}", async (int id, AppDb db) =>
        {
            if (await db.MenuItems.AnyAsync(i => i.CategoryId == id && i.Active)) throw new ApiError("Nhóm còn món đang bán – chuyển món sang nhóm khác trước");
            var c = await db.Categories.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            db.Categories.Remove(c); await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.EditMenu);

        app.MapPost("/api/admin/items", async (ItemReq req, AppDb db, HttpContext ctx) =>
        {
            var i = new MenuItem();
            await Apply(db, i, req, ctx.Me()!.Name, isNew: true);
            return Results.Ok(new { i.Id });
        }).Need(Perm.EditMenu);

        app.MapPut("/api/admin/items/{id:int}", async (int id, ItemReq req, AppDb db, HttpContext ctx) =>
        {
            var i = await db.MenuItems.FindAsync(id) ?? throw new ApiError("Không tìm thấy món", 404);
            await Apply(db, i, req, ctx.Me()!.Name, isNew: false);
            return Results.Ok(new { i.Id });
        }).Need(Perm.EditMenu);

        app.MapPost("/api/admin/items/{id:int}/stock", async (int id, StatusReq req, AppDb db) =>
        {
            var i = await db.MenuItems.FindAsync(id) ?? throw new ApiError("Không tìm thấy món", 404);
            i.OutOfStock = req.Status == "out";
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.Order);

        app.MapPost("/api/admin/items/{id:int}/image", async (int id, HttpRequest request, AppDb db, AppPaths paths) =>
        {
            var i = await db.MenuItems.FindAsync(id) ?? throw new ApiError("Không tìm thấy món", 404);
            if (!request.HasFormContentType) throw new ApiError("Chọn ảnh");
            var form = await request.ReadFormAsync();
            var file = form.Files.FirstOrDefault() ?? throw new ApiError("Chọn ảnh");
            if (file.Length > 5_000_000) throw new ApiError("Ảnh quá lớn (tối đa 5MB)");
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (ext is not (".jpg" or ".jpeg" or ".png" or ".webp" or ".gif")) throw new ApiError("Chỉ nhận ảnh jpg, png, webp");
            var name = $"item{i.Id}-{DateTime.Now.Ticks}{ext}";
            await using (var fs = File.Create(Path.Combine(paths.DataDir, "images", name))) await file.CopyToAsync(fs);
            i.Image = "/images/" + name;
            await db.SaveChangesAsync();
            return Results.Ok(new { image = i.Image });
        }).Need(Perm.EditMenu).DisableAntiforgery();

        // ---- Excel ----
        app.MapGet("/api/admin/menu/export", async (AppDb db) =>
        {
            var cats = await db.Categories.ToDictionaryAsync(c => c.Id, c => c.Name);
            var items = await db.MenuItems.Where(i => i.Active).OrderBy(i => i.CategoryId).ThenBy(i => i.Sort).ToListAsync();
            using var wb = new XLWorkbook();
            var ws = wb.AddWorksheet("Thuc don");
            var head = new[] { "Mã", "Tên món", "Nhóm", "Giá bán", "Nơi làm (Bếp/Pha chế)", "Hiện menu QR (Có/Không)" };
            for (int c = 0; c < head.Length; c++) ws.Cell(1, c + 1).Value = head[c];
            int r = 2;
            foreach (var i in items)
            {
                ws.Cell(r, 1).Value = i.Code; ws.Cell(r, 2).Value = i.Name; ws.Cell(r, 3).Value = cats.GetValueOrDefault(i.CategoryId, "");
                ws.Cell(r, 4).Value = i.Price; ws.Cell(r, 5).Value = i.Station == "kitchen" ? "Bếp" : "Pha chế"; ws.Cell(r, 6).Value = i.ShowOnQr ? "Có" : "Không";
                r++;
            }
            ws.Row(1).Style.Font.Bold = true; ws.Columns().AdjustToContents();
            return Xlsx(wb, "thuc-don.xlsx");
        }).Need(Perm.EditMenu);

        app.MapPost("/api/admin/menu/import", async (HttpRequest request, AppDb db, HttpContext ctx) =>
        {
            if (!request.HasFormContentType) throw new ApiError("Chọn file Excel");
            var form = await request.ReadFormAsync();
            var file = form.Files.FirstOrDefault() ?? throw new ApiError("Chọn file Excel");
            using var ms = new MemoryStream(); await file.CopyToAsync(ms); ms.Position = 0;
            XLWorkbook wb;
            try { wb = new XLWorkbook(ms); } catch { throw new ApiError("File không phải Excel (.xlsx) hợp lệ"); }
            using (wb)
            {
                var ws = wb.Worksheets.First();
                int added = 0, updated = 0;
                var errors = new List<string>();
                foreach (var row in ws.RowsUsed().Skip(1))
                {
                    var code = row.Cell(1).GetString().Trim().ToUpperInvariant();
                    var name = row.Cell(2).GetString().Trim();
                    var catName = row.Cell(3).GetString().Trim();
                    if (name == "") continue;
                    if (!long.TryParse(new string(row.Cell(4).GetString().Where(char.IsDigit).ToArray()), out var price)) { errors.Add($"Dòng {row.RowNumber()}: giá không hợp lệ"); continue; }
                    var station = row.Cell(5).GetString().Trim().ToLowerInvariant().Contains("bếp") ? "kitchen" : "bar";
                    var qr = !row.Cell(6).GetString().Trim().ToLowerInvariant().StartsWith("k");
                    if (catName == "") catName = "Khác";
                    var cat = await db.Categories.FirstOrDefaultAsync(c => c.Name == catName);
                    if (cat == null) { cat = new Category { Name = catName, Sort = await db.Categories.CountAsync() }; db.Categories.Add(cat); await db.SaveChangesAsync(); }
                    if (code == "") code = new string(Qr.RemoveDiacritics(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0])).ToArray());
                    var item = await db.MenuItems.FirstOrDefaultAsync(i => i.Code == code);
                    if (item == null) { item = new MenuItem { Code = code }; db.MenuItems.Add(item); added++; } else updated++;
                    item.Name = name; item.Price = price; item.CategoryId = cat.Id; item.Station = station; item.ShowOnQr = qr; item.Active = true; item.UpdatedBy = ctx.Me()!.Name;
                    await db.SaveChangesAsync();
                }
                return Results.Ok(new { added, updated, errors });
            }
        }).Need(Perm.EditMenu).DisableAntiforgery();

        // ---- Định lượng ----
        app.MapGet("/api/recipes/{menuItemId:int}", async (int menuItemId, AppDb db) =>
        {
            var item = await db.MenuItems.FindAsync(menuItemId) ?? throw new ApiError("Không tìm thấy món", 404);
            var sizes = await db.Sizes.Where(s => s.MenuItemId == item.Id).OrderBy(s => s.Sort).ToListAsync();
            var recipes = await db.Recipes.ToListAsync();
            var ings = await db.Ingredients.ToDictionaryAsync(x => x.Id);
            object Lines(int? sizeId) => recipes.Where(r => r.MenuItemId == item.Id && r.SizeId == sizeId).Select(r =>
            {
                var ing = ings.GetValueOrDefault(r.IngredientId);
                return new { r.Id, r.IngredientId, r.Qty, name = ing?.Name ?? "?", unit = ing?.RecipeUnit ?? "", stockUnit = ing?.Unit ?? "", price = ing?.LastPrice ?? 0, amount = ing == null ? 0 : (long)Math.Round(r.Qty / ing.Factor * ing.LastPrice) };
            }).ToList();
            var bySize = sizes.Select(s => new { s.Id, s.Name, s.Extra, price = item.Price + s.Extra, cost = Calc.UnitCost(item.Id, s.Id, recipes, ings), lines = Lines(s.Id) }).ToList();
            return Results.Ok(new
            {
                item = new { item.Id, item.Name, item.Price },
                baseLines = Lines(null),
                baseCost = Calc.UnitCost(item.Id, null, recipes, ings),
                sizes = bySize
            });
        }).Need(Perm.EditMenu);

        app.MapPut("/api/recipes/{menuItemId:int}", async (int menuItemId, RecipeReq req, AppDb db) =>
        {
            var item = await db.MenuItems.FindAsync(menuItemId) ?? throw new ApiError("Không tìm thấy món", 404);
            var old = await db.Recipes.Where(r => r.MenuItemId == item.Id && r.SizeId == req.SizeId).ToListAsync();
            db.Recipes.RemoveRange(old);
            foreach (var l in req.Lines.Where(l => l.Qty > 0))
            {
                if (!await db.Ingredients.AnyAsync(i => i.Id == l.IngredientId)) throw new ApiError("Nguyên liệu không tồn tại");
                db.Recipes.Add(new RecipeLine { MenuItemId = item.Id, SizeId = req.SizeId, IngredientId = l.IngredientId, Qty = l.Qty });
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.EditMenu);

        app.MapPost("/api/recipes/{menuItemId:int}/copy-from/{fromId:int}", async (int menuItemId, int fromId, AppDb db) =>
        {
            var src = await db.Recipes.Where(r => r.MenuItemId == fromId && r.SizeId == null).ToListAsync();
            if (src.Count == 0) throw new ApiError("Món nguồn chưa có định lượng");
            db.Recipes.RemoveRange(await db.Recipes.Where(r => r.MenuItemId == menuItemId && r.SizeId == null).ToListAsync());
            foreach (var r in src) db.Recipes.Add(new RecipeLine { MenuItemId = menuItemId, IngredientId = r.IngredientId, Qty = r.Qty });
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.EditMenu);
    }

    static async Task Apply(AppDb db, MenuItem i, ItemReq req, string by, bool isNew)
    {
        var name = (req.Name ?? "").Trim();
        var code = (req.Code ?? "").Trim().ToUpperInvariant();
        if (name == "") throw new ApiError("Nhập tên món");
        if (code == "") throw new ApiError("Nhập mã món");
        if (req.Price < 0) throw new ApiError("Giá không hợp lệ");
        if (!await db.Categories.AnyAsync(c => c.Id == req.CategoryId)) throw new ApiError("Chọn nhóm món");
        if (await db.MenuItems.AnyAsync(x => x.Code == code && x.Id != i.Id && x.Active)) throw new ApiError($"Mã {code} đã có món khác dùng");
        i.Name = name; i.Code = code; i.Price = req.Price; i.CategoryId = req.CategoryId; i.Station = req.Station == "kitchen" ? "kitchen" : "bar";
        i.ShowOnQr = req.ShowOnQr; i.Takeaway = req.Takeaway; i.OutOfStock = req.OutOfStock; i.Active = req.Active; i.UpdatedBy = by;
        if (isNew) { i.Sort = await db.MenuItems.CountAsync(); db.MenuItems.Add(i); }
        await db.SaveChangesAsync();

        if (req.Sizes != null)
        {
            var old = await db.Sizes.Where(s => s.MenuItemId == i.Id).ToListAsync();
            var keep = req.Sizes.Where(s => s.Id != null).Select(s => s.Id!.Value).ToHashSet();
            foreach (var s in old.Where(s => !keep.Contains(s.Id)))
            {
                db.Recipes.RemoveRange(db.Recipes.Where(r => r.SizeId == s.Id));
                db.Sizes.Remove(s);
            }
            int sort = 0;
            foreach (var s in req.Sizes.Where(s => !string.IsNullOrWhiteSpace(s.Name)))
            {
                var e = s.Id != null ? old.FirstOrDefault(o => o.Id == s.Id) : null;
                if (e == null) { e = new ItemSize { MenuItemId = i.Id }; db.Sizes.Add(e); }
                e.Name = s.Name.Trim(); e.Extra = s.Extra; e.Sort = sort++;
            }
        }
        if (req.Options != null)
        {
            var old = await db.Options.Where(s => s.MenuItemId == i.Id).ToListAsync();
            var keep = req.Options.Where(s => s.Id != null).Select(s => s.Id!.Value).ToHashSet();
            db.Options.RemoveRange(old.Where(o => !keep.Contains(o.Id)));
            foreach (var s in req.Options.Where(s => !string.IsNullOrWhiteSpace(s.Name)))
            {
                var e = s.Id != null ? old.FirstOrDefault(o => o.Id == s.Id) : null;
                if (e == null) { e = new ItemOption { MenuItemId = i.Id }; db.Options.Add(e); }
                e.Name = s.Name.Trim(); e.Extra = s.Extra;
            }
        }
        await db.SaveChangesAsync();
    }

    public static IResult Xlsx(XLWorkbook wb, string fileName)
    {
        var ms = new MemoryStream();
        wb.SaveAs(ms); ms.Position = 0;
        return Results.File(ms, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }
}
