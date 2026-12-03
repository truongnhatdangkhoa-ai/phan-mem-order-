using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;

namespace QuanLyQuan.Services;

public record IngredientRow(Ingredient Ing, string Supplier)
{
    public string Status => Ing.Stock <= 0 ? "out" : Ing.Stock < Ing.MinStock ? "low" : "ok";
    public string StatusText => Status switch { "out" => "Hết", "low" => "Sắp hết", _ => "Đủ" };
    public long Value => (long)Math.Round(Math.Max(0, Ing.Stock) * Ing.LastPrice);
}
public record ReceiptLineEdit(int IngredientId, double Qty, long UnitPrice);
public record ReceiptRow(StockReceipt Receipt, List<(StockReceiptLine Line, string Name, string Unit)> Lines);
public record MoveRow(StockMove Move, string Name, string Unit);

/// <summary>Kho nguyên liệu: tồn, nhập, xuất huỷ, kiểm kho, nhà cung cấp.</summary>
public static class InventoryService
{
    public static List<IngredientRow> Ingredients(AppDb db, bool includeInactive = false)
    {
        var sups = db.Suppliers.ToDictionary(s => s.Id, s => s.Name);
        return db.Ingredients.AsNoTracking().Where(i => includeInactive || i.Active).OrderBy(i => i.Group).ThenBy(i => i.Name).ToList()
            .Select(i => new IngredientRow(i, i.SupplierId == null ? "" : sups.GetValueOrDefault(i.SupplierId.Value, ""))).ToList();
    }

    public static List<Supplier> Suppliers(AppDb db) => db.Suppliers.AsNoTracking().OrderBy(s => s.Name).ToList();

    public static int SaveIngredient(AppDb db, Staff me, int? id, Ingredient r, double initialStock = 0)
    {
        me.Require(Perm.Admin);
        if (string.IsNullOrWhiteSpace(r.Name)) throw new BusinessException("Nhập tên nguyên liệu");
        if (string.IsNullOrWhiteSpace(r.Unit)) throw new BusinessException("Nhập đơn vị");
        var i = id == null ? new Ingredient() : db.Ingredients.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        i.Name = r.Name.Trim(); i.Group = (r.Group ?? "").Trim(); i.Unit = r.Unit.Trim();
        i.RecipeUnit = string.IsNullOrWhiteSpace(r.RecipeUnit) ? i.Unit : r.RecipeUnit.Trim();
        i.Factor = i.RecipeUnit == i.Unit ? 1 : (r.Factor > 0 ? r.Factor : 1);
        i.MinStock = Math.Max(0, r.MinStock); i.LastPrice = Math.Max(0, r.LastPrice);
        i.PackSize = r.PackSize > 0 ? r.PackSize : 1; i.PackName = r.PackName ?? ""; i.SupplierId = r.SupplierId; i.Active = r.Active;
        if (id == null) { i.Stock = Math.Max(0, initialStock); db.Ingredients.Add(i); }
        db.SaveChanges();
        if (id == null && i.Stock > 0)
        {
            db.StockMoves.Add(new StockMove { IngredientId = i.Id, Type = "adjust", Qty = i.Stock, UnitCost = i.LastPrice, Ref = "Tồn ban đầu", ByName = me.Name });
            db.SaveChanges();
        }
        return i.Id;
    }

    public static Supplier SaveSupplier(AppDb db, Staff me, int? id, string name, string phone, string note)
    {
        me.Require(Perm.Admin);
        if (string.IsNullOrWhiteSpace(name)) throw new BusinessException("Nhập tên nhà cung cấp");
        var s = id == null ? new Supplier() : db.Suppliers.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        s.Name = name.Trim(); s.Phone = phone ?? ""; s.Note = note ?? "";
        if (id == null) db.Suppliers.Add(s);
        db.SaveChanges();
        return s;
    }

    public static List<ReceiptRow> Receipts(AppDb db)
    {
        var list = db.Receipts.AsNoTracking().OrderByDescending(r => r.Date).Take(100).ToList();
        var ids = list.Select(r => r.Id).ToList();
        var lines = db.ReceiptLines.AsNoTracking().Where(l => ids.Contains(l.ReceiptId)).ToList();
        var ings = db.Ingredients.ToDictionary(i => i.Id);
        return list.Select(r => new ReceiptRow(r, lines.Where(l => l.ReceiptId == r.Id).Select(l => (l, ings.GetValueOrDefault(l.IngredientId)?.Name ?? "?", ings.GetValueOrDefault(l.IngredientId)?.Unit ?? "")).ToList())).ToList();
    }

    public static StockReceipt SaveReceipt(AppDb db, Staff me, int? id, int? supplierId, List<ReceiptLineEdit> lines, long paid, string? note, bool draft)
    {
        me.Require(Perm.Admin);
        lines = lines.Where(l => l.Qty > 0).ToList();
        if (lines.Count == 0) throw new BusinessException("Phiếu chưa có nguyên liệu");
        StockReceipt r;
        if (id == null) { r = new StockReceipt { Code = db.NextCode("PN"), CreatedBy = me.Name }; db.Receipts.Add(r); }
        else
        {
            r = db.Receipts.Find(id) ?? throw new BusinessException("Không tìm thấy phiếu", 404);
            if (r.Status != "draft") throw new BusinessException("Phiếu đã nhập kho, không sửa được");
            db.ReceiptLines.RemoveRange(db.ReceiptLines.Where(l => l.ReceiptId == r.Id));
        }
        var sup = supplierId == null ? null : db.Suppliers.Find(supplierId.Value);
        r.SupplierId = sup?.Id; r.SupplierName = sup?.Name ?? ""; r.Note = note ?? ""; r.Paid = Math.Max(0, paid);
        r.Total = lines.Sum(l => (long)Math.Round(l.Qty * l.UnitPrice));
        r.Status = draft ? "draft" : "done"; r.Date = DateTime.Now;
        db.SaveChanges();
        foreach (var l in lines)
        {
            var ing = db.Ingredients.Find(l.IngredientId) ?? throw new BusinessException("Nguyên liệu không tồn tại");
            db.ReceiptLines.Add(new StockReceiptLine { ReceiptId = r.Id, IngredientId = ing.Id, Qty = l.Qty, UnitPrice = l.UnitPrice });
            if (!draft)
            {
                ing.Stock = Math.Round(ing.Stock + l.Qty, 6);
                if (l.UnitPrice > 0) ing.LastPrice = l.UnitPrice;
                db.StockMoves.Add(new StockMove { IngredientId = ing.Id, Type = "receipt", Qty = l.Qty, UnitCost = l.UnitPrice, Ref = r.Code, ByName = me.Name });
            }
        }
        db.SaveChanges();
        return r;
    }

    public static void DeleteDraft(AppDb db, Staff me, int id)
    {
        me.Require(Perm.Admin);
        var r = db.Receipts.Find(id) ?? throw new BusinessException("Không tìm thấy phiếu", 404);
        if (r.Status != "draft") throw new BusinessException("Chỉ xoá được phiếu nháp");
        db.ReceiptLines.RemoveRange(db.ReceiptLines.Where(l => l.ReceiptId == id));
        db.Receipts.Remove(r); db.SaveChanges();
    }

    public static void Waste(AppDb db, Staff me, int ingredientId, double qty, string reason)
    {
        me.Require(Perm.Admin);
        var i = db.Ingredients.Find(ingredientId) ?? throw new BusinessException("Không tìm thấy nguyên liệu");
        if (qty <= 0) throw new BusinessException("Nhập số lượng huỷ");
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessException("Nhập lý do huỷ");
        i.Stock = Math.Round(i.Stock - qty, 6);
        db.StockMoves.Add(new StockMove { IngredientId = i.Id, Type = "waste", Qty = -qty, UnitCost = i.LastPrice, Ref = "Xuất huỷ: " + reason.Trim(), ByName = me.Name });
        db.SaveChanges();
    }

    public static int Stocktake(AppDb db, Staff me, List<(int ingredientId, double actual)> lines, string? note)
    {
        me.Require(Perm.Admin);
        int changed = 0;
        foreach (var (id, actual) in lines)
        {
            var i = db.Ingredients.Find(id);
            if (i == null || actual < 0) continue;
            var diff = Math.Round(actual - i.Stock, 6);
            if (diff == 0) continue;
            i.Stock = actual;
            db.StockMoves.Add(new StockMove { IngredientId = i.Id, Type = "adjust", Qty = diff, UnitCost = i.LastPrice, Ref = "Kiểm kho" + (string.IsNullOrWhiteSpace(note) ? "" : ": " + note), ByName = me.Name });
            changed++;
        }
        db.SaveChanges();
        return changed;
    }

    public static List<MoveRow> Moves(AppDb db, DateTime from, DateTime to, int? ingredientId = null)
    {
        var f = from.Date; var t = to.Date.AddDays(1);
        var q = db.StockMoves.AsNoTracking().Where(m => m.Time >= f && m.Time < t);
        if (ingredientId != null) q = q.Where(m => m.IngredientId == ingredientId);
        var ings = db.Ingredients.ToDictionary(i => i.Id);
        return q.OrderByDescending(m => m.Time).Take(500).ToList().Select(m => new MoveRow(m, ings.GetValueOrDefault(m.IngredientId)?.Name ?? "?", ings.GetValueOrDefault(m.IngredientId)?.Unit ?? "")).ToList();
    }

    /// <summary>Tạo phiếu nhập nháp theo từng nhà cung cấp từ bảng dự trù.</summary>
    public static List<string> ForecastToReceipts(AppDb db, Staff me, DateTime date, double? buffer)
    {
        me.Require(Perm.Admin);
        var f = Reports.Forecast(db, date.Date, buffer);
        var buys = f.Rows.Where(r => r.Buy > 0).ToList();
        if (buys.Count == 0) throw new BusinessException("Không có nguyên liệu nào cần mua");
        var ings = db.Ingredients.ToDictionary(i => i.Id);
        var codes = new List<string>();
        foreach (var g in buys.GroupBy(b => ings[b.IngredientId].SupplierId))
            codes.Add(SaveReceipt(db, me, null, g.Key, g.Select(b => new ReceiptLineEdit(b.IngredientId, b.Buy, ings[b.IngredientId].LastPrice)).ToList(), 0, $"Theo dự trù ngày {f.Date:dd/MM}", true).Code);
        return codes;
    }
}
