using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;

namespace QuanLyQuan.Services;

/// <summary>Cài đặt quán, khu vực & bàn, sao lưu, xoá dữ liệu thử.</summary>
public static class SettingsService
{
    public static ShopSettings Save(AppDb db, Staff me, ShopSettings req)
    {
        me.Require(Perm.Admin);
        var s = db.GetSettings();
        if (string.IsNullOrWhiteSpace(req.ShopName)) throw new BusinessException("Nhập tên quán");
        if (req.VatPct < 0 || req.VatPct > 30 || req.ServicePct < 0 || req.ServicePct > 30) throw new BusinessException("VAT / phí dịch vụ không hợp lệ");
        s.ShopName = req.ShopName.Trim(); s.Address = req.Address ?? ""; s.Phone = req.Phone ?? ""; s.Wifi = req.Wifi ?? "";
        s.VatPct = req.VatPct; s.ServicePct = req.ServicePct; s.RoundTo = req.RoundTo is 0 or 100 or 500 or 1000 ? req.RoundTo : 500;
        s.MemberDiscountPct = Math.Clamp(req.MemberDiscountPct, 0, 100);
        s.BankBin = req.BankBin ?? ""; s.BankName = Qr.Banks.FirstOrDefault(b => b.bin == s.BankBin).name ?? "";
        s.BankAccount = new string((req.BankAccount ?? "").Where(char.IsLetterOrDigit).ToArray()); s.BankOwner = (req.BankOwner ?? "").Trim().ToUpperInvariant();
        s.QrOrderEnabled = req.QrOrderEnabled; s.QrAutoAccept = req.QrAutoAccept; s.CustomerCanCancel = req.CustomerCanCancel; s.OnlineBooking = req.OnlineBooking;
        s.HoldMinutes = Math.Clamp(req.HoldMinutes, 0, 240); s.WasteAllowPct = Math.Clamp(req.WasteAllowPct, 0, 100); s.ForecastBufferPct = Math.Clamp(req.ForecastBufferPct, 0, 200);
        s.PublicBaseUrl = (req.PublicBaseUrl ?? "").Trim(); s.BackupHour = Math.Clamp(req.BackupHour, 0, 23);
        s.PrinterReceipt = req.PrinterReceipt ?? ""; s.PrinterKitchen = req.PrinterKitchen ?? ""; s.PrinterBar = req.PrinterBar ?? "";
        s.PrintPreview = req.PrintPreview; s.AutoPrintKitchen = req.AutoPrintKitchen;
        db.SaveChanges();
        return s;
    }

    public static List<(Area area, List<DiningTable> tables)> Areas(AppDb db)
    {
        var tables = db.Tables.AsNoTracking().Where(t => t.Active).OrderBy(t => t.Sort).ThenBy(t => t.Id).ToList();
        return db.Areas.AsNoTracking().OrderBy(a => a.Sort).ToList().Select(a => (a, tables.Where(t => t.AreaId == a.Id).ToList())).ToList();
    }

    public static Area SaveArea(AppDb db, Staff me, int? id, string name)
    {
        me.Require(Perm.Admin);
        if (string.IsNullOrWhiteSpace(name)) throw new BusinessException("Nhập tên khu vực");
        var a = id == null ? new Area { Sort = db.Areas.Count() } : db.Areas.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        a.Name = name.Trim();
        if (id == null) db.Areas.Add(a);
        db.SaveChanges();
        return a;
    }

    public static void DeleteArea(AppDb db, Staff me, int id)
    {
        me.Require(Perm.Admin);
        if (db.Tables.Any(t => t.AreaId == id && t.Active)) throw new BusinessException("Khu vực còn bàn – xoá bàn trước");
        var a = db.Areas.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        db.Areas.Remove(a); db.SaveChanges();
    }

    public static int AddTables(AppDb db, Staff me, int areaId, int count, int seats)
    {
        me.Require(Perm.Admin);
        if (!db.Areas.Any(a => a.Id == areaId)) throw new BusinessException("Chọn khu vực");
        if (count < 1 || count > 100) throw new BusinessException("Số bàn 1–100");
        var names = db.Tables.Where(t => t.Active).Select(t => t.Name).ToHashSet();
        int n = 1, made = 0, sort = db.Tables.Count(t => t.AreaId == areaId);
        while (made < count)
        {
            var name = $"Bàn {n++}";
            if (names.Contains(name)) continue;
            db.Tables.Add(new DiningTable { AreaId = areaId, Name = name, Seats = Math.Max(1, seats), Sort = sort++, Token = AppDb.NewToken() });
            made++;
        }
        db.SaveChanges();
        return made;
    }

    public static void SaveTable(AppDb db, Staff me, int id, string name, int seats)
    {
        me.Require(Perm.Admin);
        var t = db.Tables.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        if (string.IsNullOrWhiteSpace(name)) throw new BusinessException("Nhập tên bàn");
        t.Name = name.Trim(); t.Seats = Math.Max(1, seats); db.SaveChanges();
    }

    public static void DeleteTable(AppDb db, Staff me, int id)
    {
        me.Require(Perm.Admin);
        var t = db.Tables.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        if (db.Orders.Any(o => o.TableId == id && o.Status == "open")) throw new BusinessException("Bàn đang có khách");
        t.Active = false; db.SaveChanges();
    }

    public static void NewToken(AppDb db, Staff me, int id)
    {
        me.Require(Perm.Admin);
        var t = db.Tables.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        t.Token = AppDb.NewToken(); db.SaveChanges();
    }

    public static void ResetSales(AppDb db, Staff me, string pin, string confirm)
    {
        me.Require(Perm.Admin);
        if (AppDb.HashPin(pin ?? "") != me.PinHash) throw new BusinessException("Mã PIN không đúng");
        if (confirm != "XOA") throw new BusinessException("Gõ XOA để xác nhận");
        Store.RunBackup();
        db.Database.ExecuteSqlRaw("DELETE FROM OrderItems; DELETE FROM Orders; DELETE FROM MobileOrders; DELETE FROM CancelLogs; DELETE FROM Reservations; DELETE FROM StockMoves; DELETE FROM ReceiptLines; DELETE FROM Receipts; DELETE FROM TimeEntries; DELETE FROM Expenses WHERE Kind='extra'; DELETE FROM Counters;");
    }
}

/// <summary>Xuất bảng ra file Excel.</summary>
public static class ExcelExport
{
    public record Sheet(string Name, string[] Columns, IEnumerable<object?[]> Rows);

    public static void Save(string path, string title, params Sheet[] sheets)
    {
        using var wb = new XLWorkbook();
        foreach (var sh in sheets)
        {
            var name = new string(sh.Name.Where(c => !"[]*?/\\:".Contains(c)).ToArray());
            if (name.Length > 31) name = name[..31];
            var ws = wb.AddWorksheet(name == "" ? "Sheet" : name);
            ws.Cell(1, 1).Value = title; ws.Cell(1, 1).Style.Font.Bold = true; ws.Cell(1, 1).Style.Font.FontSize = 14;
            for (int c = 0; c < sh.Columns.Length; c++) { ws.Cell(3, c + 1).Value = sh.Columns[c]; ws.Cell(3, c + 1).Style.Font.Bold = true; ws.Cell(3, c + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#E7F1EC"); }
            int r = 4;
            foreach (var row in sh.Rows)
            {
                for (int c = 0; c < row.Length; c++)
                {
                    var cell = ws.Cell(r, c + 1);
                    switch (row[c])
                    {
                        case null: break;
                        case long or int or double or decimal: cell.Value = Convert.ToDouble(row[c]); cell.Style.NumberFormat.Format = "#,##0.##"; break;
                        case bool b: cell.Value = b ? "Có" : "Không"; break;
                        case DateTime d: cell.Value = d; cell.Style.DateFormat.Format = "dd/MM/yyyy HH:mm"; break;
                        default: cell.Value = row[c]!.ToString(); break;
                    }
                }
                r++;
            }
            ws.Columns().AdjustToContents(3, r);
        }
        wb.SaveAs(path);
    }
}
