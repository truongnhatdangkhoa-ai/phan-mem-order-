using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;
using QuanLyQuan.Services;

namespace QuanLyQuan.Api;

public record AreaReq(string Name, int Sort);
public record TableReq(int AreaId, string Name, int Seats, int Sort);
public record BulkTablesReq(int AreaId, int Count, int Seats);
public record ResetReq(string Pin, string Confirm);

public static class SettingsApi
{
    public static void MapSettings(this WebApplication app)
    {
        app.MapGet("/api/settings", async (AppDb db) =>
        {
            var s = await db.GetSettings();
            return Results.Ok(new { settings = s, banks = Qr.Banks.Select(b => new { b.bin, b.name }), baseUrl = Net.BaseUrl(s), lanIps = Net.LanIps(), port = Net.Port });
        }).Need();

        app.MapPut("/api/settings", async (ShopSettings req, AppDb db) =>
        {
            var s = await db.GetSettings();
            if (string.IsNullOrWhiteSpace(req.ShopName)) throw new ApiError("Nhập tên quán");
            if (req.VatPct < 0 || req.VatPct > 30 || req.ServicePct < 0 || req.ServicePct > 30) throw new ApiError("VAT / phí dịch vụ không hợp lệ");
            s.ShopName = req.ShopName.Trim(); s.Address = req.Address ?? ""; s.Phone = req.Phone ?? ""; s.Wifi = req.Wifi ?? "";
            s.VatPct = req.VatPct; s.ServicePct = req.ServicePct; s.RoundTo = req.RoundTo is 0 or 100 or 500 or 1000 ? req.RoundTo : 500;
            s.MemberDiscountPct = Math.Clamp(req.MemberDiscountPct, 0, 100);
            s.BankBin = req.BankBin ?? ""; s.BankName = Qr.Banks.FirstOrDefault(b => b.bin == s.BankBin).name ?? (req.BankName ?? "");
            s.BankAccount = new string((req.BankAccount ?? "").Where(char.IsLetterOrDigit).ToArray()); s.BankOwner = (req.BankOwner ?? "").Trim().ToUpperInvariant();
            s.QrOrderEnabled = req.QrOrderEnabled; s.QrAutoAccept = req.QrAutoAccept; s.CustomerCanCancel = req.CustomerCanCancel; s.OnlineBooking = req.OnlineBooking;
            s.HoldMinutes = Math.Clamp(req.HoldMinutes, 0, 240); s.WasteAllowPct = Math.Clamp(req.WasteAllowPct, 0, 100); s.ForecastBufferPct = Math.Clamp(req.ForecastBufferPct, 0, 200);
            s.PublicBaseUrl = (req.PublicBaseUrl ?? "").Trim(); s.BackupHour = Math.Clamp(req.BackupHour, 0, 23);
            await db.SaveChangesAsync();
            return Results.Ok(s);
        }).Need(Perm.Admin);

        // ---- Khu vực & bàn ----
        app.MapGet("/api/areas", async (AppDb db) =>
        {
            var areas = await db.Areas.OrderBy(a => a.Sort).ToListAsync();
            var tables = await db.Tables.Where(t => t.Active).OrderBy(t => t.Sort).ThenBy(t => t.Id).ToListAsync();
            return Results.Ok(areas.Select(a => new { a.Id, a.Name, a.Sort, tables = tables.Where(t => t.AreaId == a.Id) }));
        }).Need();

        app.MapPost("/api/areas", async (AreaReq req, AppDb db) =>
        {
            if (string.IsNullOrWhiteSpace(req.Name)) throw new ApiError("Nhập tên khu vực");
            var a = new Area { Name = req.Name.Trim(), Sort = await db.Areas.CountAsync() };
            db.Areas.Add(a); await db.SaveChangesAsync();
            return Results.Ok(a);
        }).Need(Perm.Admin);

        app.MapPut("/api/areas/{id:int}", async (int id, AreaReq req, AppDb db) =>
        {
            var a = await db.Areas.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            a.Name = req.Name.Trim(); a.Sort = req.Sort; await db.SaveChangesAsync();
            return Results.Ok(a);
        }).Need(Perm.Admin);

        app.MapDelete("/api/areas/{id:int}", async (int id, AppDb db) =>
        {
            if (await db.Tables.AnyAsync(t => t.AreaId == id && t.Active)) throw new ApiError("Khu vực còn bàn – xoá bàn trước");
            var a = await db.Areas.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            db.Areas.Remove(a); await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.Admin);

        app.MapPost("/api/tables", async (TableReq req, AppDb db) =>
        {
            if (!await db.Areas.AnyAsync(a => a.Id == req.AreaId)) throw new ApiError("Chọn khu vực");
            if (string.IsNullOrWhiteSpace(req.Name)) throw new ApiError("Nhập tên bàn");
            var t = new DiningTable { AreaId = req.AreaId, Name = req.Name.Trim(), Seats = Math.Max(1, req.Seats), Sort = req.Sort, Token = AppDb.NewToken() };
            db.Tables.Add(t); await db.SaveChangesAsync();
            return Results.Ok(t);
        }).Need(Perm.Admin);

        app.MapPost("/api/tables/bulk", async (BulkTablesReq req, AppDb db) =>
        {
            if (req.Count < 1 || req.Count > 100) throw new ApiError("Số bàn 1–100");
            var names = await db.Tables.Select(t => t.Name).ToListAsync();
            int n = 1, made = 0, sort = await db.Tables.CountAsync(t => t.AreaId == req.AreaId);
            while (made < req.Count)
            {
                var name = $"Bàn {n++}";
                if (names.Contains(name)) continue;
                db.Tables.Add(new DiningTable { AreaId = req.AreaId, Name = name, Seats = Math.Max(1, req.Seats), Sort = sort++, Token = AppDb.NewToken() });
                made++;
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { made });
        }).Need(Perm.Admin);

        app.MapPut("/api/tables/{id:int}", async (int id, TableReq req, AppDb db) =>
        {
            var t = await db.Tables.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            t.AreaId = req.AreaId; t.Name = req.Name.Trim(); t.Seats = Math.Max(1, req.Seats); t.Sort = req.Sort;
            await db.SaveChangesAsync();
            return Results.Ok(t);
        }).Need(Perm.Admin);

        app.MapDelete("/api/tables/{id:int}", async (int id, AppDb db) =>
        {
            var t = await db.Tables.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            if (await db.Orders.AnyAsync(o => o.TableId == id && o.Status == "open")) throw new ApiError("Bàn đang có khách");
            t.Active = false; await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.Admin);

        app.MapPost("/api/tables/{id:int}/new-token", async (int id, AppDb db) =>
        {
            var t = await db.Tables.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            t.Token = AppDb.NewToken(); await db.SaveChangesAsync();
            return Results.Ok(t);
        }).Need(Perm.Admin);

        app.MapGet("/api/qr", (string text) => Results.File(Qr.Png(text, 8), "image/png"));

        // ---- Sao lưu ----
        app.MapPost("/api/backup", async (AppDb db, AppPaths paths) =>
        {
            var file = Backup.Run(paths);
            var s = await db.GetSettings(); s.LastBackup = DateTime.Now; await db.SaveChangesAsync();
            return Results.Ok(new { file });
        }).Need(Perm.Admin);

        app.MapGet("/api/backups", (AppPaths paths) =>
        {
            var dir = new DirectoryInfo(Path.Combine(paths.DataDir, "backups"));
            return Results.Ok(new { folder = dir.FullName, files = dir.Exists ? dir.GetFiles("quan-*.db").OrderByDescending(f => f.Name).Take(30).Select(f => new { f.Name, size = f.Length, time = f.LastWriteTime }) : null });
        }).Need(Perm.Admin);

        // Xoá dữ liệu bán hàng để bắt đầu dùng thật (giữ thực đơn, bàn, nhân viên, nguyên liệu)
        app.MapPost("/api/admin/reset-sales", async (ResetReq req, AppDb db, HttpContext ctx, AppPaths paths) =>
        {
            var me = ctx.Me()!;
            if (AppDb.HashPin(req.Pin ?? "") != me.PinHash) throw new ApiError("Mã PIN không đúng");
            if (req.Confirm != "XOA") throw new ApiError("Gõ XOA để xác nhận");
            Backup.Run(paths);
            await db.Database.ExecuteSqlRawAsync("DELETE FROM OrderItems; DELETE FROM Orders; DELETE FROM MobileOrders; DELETE FROM CancelLogs; DELETE FROM Reservations; DELETE FROM StockMoves; DELETE FROM ReceiptLines; DELETE FROM Receipts; DELETE FROM TimeEntries; DELETE FROM Expenses WHERE Kind='extra'; DELETE FROM Counters;");
            return Results.Ok(new { ok = true });
        }).Need(Perm.Admin);
    }
}
