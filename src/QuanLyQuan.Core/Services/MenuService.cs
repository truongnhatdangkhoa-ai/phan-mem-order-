using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;

namespace QuanLyQuan.Services;

public record AdminItem(MenuItem Item, List<ItemSize> Sizes, List<ItemOption> Options, bool HasRecipe, long Cost, double? Margin);
public record SizeEdit(int? Id, string Name, long Extra);
public record ItemEdit(int CategoryId, string Code, string Name, long Price, string Station, bool ShowOnQr, bool Takeaway, bool OutOfStock, bool Active, List<SizeEdit> Sizes, List<SizeEdit> Options);
public record RecipeLineView(int IngredientId, double Qty, string Name, string Unit, string StockUnit, long Price, long Amount);
public record RecipeSizeView(ItemSize Size, long Price, long Cost, List<RecipeLineView> Lines);
public record RecipeView(MenuItem Item, List<RecipeLineView> BaseLines, long BaseCost, List<RecipeSizeView> Sizes);
public record ImportResult(int Added, int Updated, List<string> Errors);

/// <summary>Thực đơn, giá, size/topping, định lượng, nhập/xuất Excel.</summary>
public static class MenuService
{
    public static List<AdminItem> Items(AppDb db)
    {
        var items = db.MenuItems.AsNoTracking().OrderBy(i => i.Sort).ThenBy(i => i.Name).ToList();
        var sizes = db.Sizes.AsNoTracking().OrderBy(s => s.Sort).ToList();
        var opts = db.Options.AsNoTracking().ToList();
        var recipes = db.Recipes.ToList();
        var ings = db.Ingredients.ToDictionary(x => x.Id);
        return items.Select(i =>
        {
            var has = recipes.Any(r => r.MenuItemId == i.Id);
            var first = sizes.FirstOrDefault(s => s.MenuItemId == i.Id);
            long cost = has ? Calc.UnitCost(i.Id, first?.Id, recipes, ings) : 0;
            long sell = i.Price + (first?.Extra ?? 0);
            return new AdminItem(i, sizes.Where(s => s.MenuItemId == i.Id).ToList(), opts.Where(o => o.MenuItemId == i.Id).ToList(), has, cost,
                has && sell > 0 ? Math.Round((sell - cost) * 100.0 / sell) : null);
        }).ToList();
    }

    public static List<Category> Categories(AppDb db) => db.Categories.AsNoTracking().OrderBy(c => c.Sort).ToList();

    public static Category SaveCategory(AppDb db, Staff me, int? id, string name, int sort)
    {
        me.Require(Perm.EditMenu);
        if (string.IsNullOrWhiteSpace(name)) throw new BusinessException("Nhập tên nhóm");
        var c = id == null ? new Category { Sort = db.Categories.Count() } : db.Categories.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        c.Name = name.Trim(); if (id != null) c.Sort = sort;
        if (id == null) db.Categories.Add(c);
        db.SaveChanges();
        return c;
    }

    public static void DeleteCategory(AppDb db, Staff me, int id)
    {
        me.Require(Perm.EditMenu);
        if (db.MenuItems.Any(i => i.CategoryId == id && i.Active)) throw new BusinessException("Nhóm còn món đang bán – chuyển món sang nhóm khác trước");
        var c = db.Categories.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        db.Categories.Remove(c); db.SaveChanges();
    }

    public static int SaveItem(AppDb db, Staff me, int? id, ItemEdit req)
    {
        me.Require(Perm.EditMenu);
        var i = id == null ? new MenuItem() : db.MenuItems.Find(id) ?? throw new BusinessException("Không tìm thấy món", 404);
        var name = (req.Name ?? "").Trim(); var code = (req.Code ?? "").Trim().ToUpperInvariant();
        if (name == "") throw new BusinessException("Nhập tên món");
        if (code == "") throw new BusinessException("Nhập mã món");
        if (req.Price < 0) throw new BusinessException("Giá không hợp lệ");
        if (!db.Categories.Any(c => c.Id == req.CategoryId)) throw new BusinessException("Chọn nhóm món");
        if (db.MenuItems.Any(x => x.Code == code && x.Id != i.Id && x.Active)) throw new BusinessException($"Mã {code} đã có món khác dùng");
        i.Name = name; i.Code = code; i.Price = req.Price; i.CategoryId = req.CategoryId; i.Station = req.Station == "kitchen" ? "kitchen" : "bar";
        i.ShowOnQr = req.ShowOnQr; i.Takeaway = req.Takeaway; i.OutOfStock = req.OutOfStock; i.Active = req.Active; i.UpdatedBy = me.Name;
        if (id == null) { i.Sort = db.MenuItems.Count(); db.MenuItems.Add(i); }
        db.SaveChanges();

        var oldS = db.Sizes.Where(s => s.MenuItemId == i.Id).ToList();
        var keepS = req.Sizes.Where(s => s.Id != null).Select(s => s.Id!.Value).ToHashSet();
        foreach (var s in oldS.Where(s => !keepS.Contains(s.Id))) { db.Recipes.RemoveRange(db.Recipes.Where(r => r.SizeId == s.Id)); db.Sizes.Remove(s); }
        int sort = 0;
        foreach (var s in req.Sizes.Where(s => !string.IsNullOrWhiteSpace(s.Name)))
        {
            var e = s.Id != null ? oldS.FirstOrDefault(o => o.Id == s.Id) : null;
            if (e == null) { e = new ItemSize { MenuItemId = i.Id }; db.Sizes.Add(e); }
            e.Name = s.Name.Trim(); e.Extra = s.Extra; e.Sort = sort++;
        }
        var oldO = db.Options.Where(s => s.MenuItemId == i.Id).ToList();
        var keepO = req.Options.Where(s => s.Id != null).Select(s => s.Id!.Value).ToHashSet();
        db.Options.RemoveRange(oldO.Where(o => !keepO.Contains(o.Id)));
        foreach (var s in req.Options.Where(s => !string.IsNullOrWhiteSpace(s.Name)))
        {
            var e = s.Id != null ? oldO.FirstOrDefault(o => o.Id == s.Id) : null;
            if (e == null) { e = new ItemOption { MenuItemId = i.Id }; db.Options.Add(e); }
            e.Name = s.Name.Trim(); e.Extra = s.Extra;
        }
        db.SaveChanges();
        return i.Id;
    }

    public static void SetOutOfStock(AppDb db, Staff me, int id, bool outOfStock)
    {
        me.Require(Perm.Order);
        var i = db.MenuItems.Find(id) ?? throw new BusinessException("Không tìm thấy món", 404);
        i.OutOfStock = outOfStock; db.SaveChanges();
    }

    public static string SetImage(AppDb db, Staff me, int id, string sourceFile)
    {
        me.Require(Perm.EditMenu);
        var i = db.MenuItems.Find(id) ?? throw new BusinessException("Không tìm thấy món", 404);
        var ext = Path.GetExtension(sourceFile).ToLowerInvariant();
        if (ext is not (".jpg" or ".jpeg" or ".png" or ".webp" or ".gif")) throw new BusinessException("Chỉ nhận ảnh jpg, png, webp");
        if (new FileInfo(sourceFile).Length > 5_000_000) throw new BusinessException("Ảnh quá lớn (tối đa 5MB)");
        var name = $"item{i.Id}-{DateTime.Now.Ticks}{ext}";
        File.Copy(sourceFile, Path.Combine(Store.ImagesDir, name));
        i.Image = "/images/" + name;
        db.SaveChanges();
        return i.Image;
    }

    public static void ExportExcel(AppDb db, Stream output)
    {
        var cats = db.Categories.ToDictionary(c => c.Id, c => c.Name);
        var items = db.MenuItems.Where(i => i.Active).OrderBy(i => i.CategoryId).ThenBy(i => i.Sort).ToList();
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
        wb.SaveAs(output);
    }

    public static ImportResult ImportExcel(AppDb db, Staff me, Stream input)
    {
        me.Require(Perm.EditMenu);
        XLWorkbook wb;
        try { wb = new XLWorkbook(input); } catch { throw new BusinessException("File không phải Excel (.xlsx) hợp lệ"); }
        using (wb)
        {
            var ws = wb.Worksheets.First();
            int added = 0, updated = 0; var errors = new List<string>();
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
                var cat = db.Categories.FirstOrDefault(c => c.Name == catName);
                if (cat == null) { cat = new Category { Name = catName, Sort = db.Categories.Count() }; db.Categories.Add(cat); db.SaveChanges(); }
                if (code == "") code = new string(Qr.RemoveDiacritics(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0])).ToArray());
                var item = db.MenuItems.FirstOrDefault(i => i.Code == code);
                if (item == null) { item = new MenuItem { Code = code, Sort = db.MenuItems.Count() }; db.MenuItems.Add(item); added++; } else updated++;
                item.Name = name; item.Price = price; item.CategoryId = cat.Id; item.Station = station; item.ShowOnQr = qr; item.Active = true; item.UpdatedBy = me.Name;
                db.SaveChanges();
            }
            return new ImportResult(added, updated, errors);
        }
    }

    // ================= Định lượng =================
    public static RecipeView Recipe(AppDb db, int menuItemId)
    {
        var item = db.MenuItems.Find(menuItemId) ?? throw new BusinessException("Không tìm thấy món", 404);
        var sizes = db.Sizes.Where(s => s.MenuItemId == item.Id).OrderBy(s => s.Sort).ToList();
        var recipes = db.Recipes.ToList();
        var ings = db.Ingredients.ToDictionary(x => x.Id);
        List<RecipeLineView> Lines(int? sizeId) => recipes.Where(r => r.MenuItemId == item.Id && r.SizeId == sizeId).Select(r =>
        {
            var ing = ings.GetValueOrDefault(r.IngredientId);
            return new RecipeLineView(r.IngredientId, r.Qty, ing?.Name ?? "?", ing?.RecipeUnit ?? "", ing?.Unit ?? "", ing?.LastPrice ?? 0, ing == null ? 0 : (long)Math.Round(r.Qty / ing.Factor * ing.LastPrice));
        }).ToList();
        return new RecipeView(item, Lines(null), Calc.UnitCost(item.Id, null, recipes, ings),
            sizes.Select(s => new RecipeSizeView(s, item.Price + s.Extra, Calc.UnitCost(item.Id, s.Id, recipes, ings), Lines(s.Id))).ToList());
    }

    public static void SaveRecipe(AppDb db, Staff me, int menuItemId, int? sizeId, List<(int ingredientId, double qty)> lines)
    {
        me.Require(Perm.EditMenu);
        var item = db.MenuItems.Find(menuItemId) ?? throw new BusinessException("Không tìm thấy món", 404);
        db.Recipes.RemoveRange(db.Recipes.Where(r => r.MenuItemId == item.Id && r.SizeId == sizeId));
        foreach (var (ing, q) in lines.Where(l => l.qty > 0))
        {
            if (!db.Ingredients.Any(i => i.Id == ing)) throw new BusinessException("Nguyên liệu không tồn tại");
            db.Recipes.Add(new RecipeLine { MenuItemId = item.Id, SizeId = sizeId, IngredientId = ing, Qty = q });
        }
        db.SaveChanges();
    }

    public static void CopyRecipe(AppDb db, Staff me, int menuItemId, int fromId)
    {
        me.Require(Perm.EditMenu);
        var src = db.Recipes.Where(r => r.MenuItemId == fromId && r.SizeId == null).ToList();
        if (src.Count == 0) throw new BusinessException("Món nguồn chưa có định lượng");
        db.Recipes.RemoveRange(db.Recipes.Where(r => r.MenuItemId == menuItemId && r.SizeId == null));
        foreach (var r in src) db.Recipes.Add(new RecipeLine { MenuItemId = menuItemId, IngredientId = r.IngredientId, Qty = r.Qty });
        db.SaveChanges();
    }
}
