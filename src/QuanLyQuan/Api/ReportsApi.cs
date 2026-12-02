using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;
using QuanLyQuan.Services;

namespace QuanLyQuan.Api;

public record ExpenseReq(string Kind, string Name, string? Group, long Amount, string? Date, string? How, string? Source, bool Active = true);
public record ExportSheet(string Name, List<string> Columns, List<List<JsonElement>> Rows);
public record ExportReq(string Title, List<ExportSheet> Sheets);

public static class ReportsApi
{
    public static void MapReports(this WebApplication app)
    {
        app.MapGet("/api/reports/revenue", async (DateTime? from, DateTime? to, AppDb db) =>
            Results.Ok(await Reports.Revenue(db, from ?? DateTime.Today, to ?? from ?? DateTime.Today))).Need(Perm.ViewReports);

        app.MapGet("/api/reports/profit", async (string? mode, DateTime? date, AppDb db) =>
            Results.Ok(await Reports.Profit(db, mode == "month" ? "month" : "day", date ?? DateTime.Today))).Need(Perm.ViewReports);

        app.MapGet("/api/reports/cancels", async (DateTime? from, DateTime? to, AppDb db) =>
        {
            var f = (from ?? DateTime.Today).Date; var t = (to ?? f).Date.AddDays(1);
            var list = await db.CancelLogs.Where(c => c.Time >= f && c.Time < t).OrderByDescending(c => c.Time).ToListAsync();
            return Results.Ok(new
            {
                list,
                count = list.Count, amount = list.Sum(c => c.Amount),
                sentCount = list.Count(c => c.WasSent), phoneCount = list.Count(c => c.Source == "phone")
            });
        }).Need(Perm.ViewReports);

        // ---- Chi phí ----
        app.MapGet("/api/expenses", async (string? month, AppDb db) =>
        {
            var m = DateTime.TryParse((month ?? "") + "-01", out var d) ? d : new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            var days = DateTime.DaysInMonth(m.Year, m.Month);
            var fixedList = await db.Expenses.Where(x => x.Kind == "fixed").OrderByDescending(x => x.Active).ThenBy(x => x.Id).ToListAsync();
            var extra = await db.Expenses.Where(x => x.Kind == "extra" && x.Date >= m && x.Date < m.AddMonths(1)).OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).ToListAsync();
            return Results.Ok(new
            {
                month = m, days,
                fixedList = fixedList.Select(x => new { x.Id, x.Name, x.Amount, x.How, x.Active, perDay = (long)Math.Round(x.Amount / (double)days) }),
                fixedTotal = fixedList.Where(x => x.Active).Sum(x => x.Amount),
                extra, extraTotal = extra.Sum(x => x.Amount)
            });
        }).Need(Perm.Admin);

        app.MapPost("/api/expenses", async (ExpenseReq req, AppDb db, HttpContext ctx) =>
        {
            var e = new Expense();
            Apply(e, req, ctx.Me()!.Name);
            db.Expenses.Add(e); await db.SaveChangesAsync();
            return Results.Ok(new { e.Id });
        }).Need(Perm.Admin);

        app.MapPut("/api/expenses/{id:int}", async (int id, ExpenseReq req, AppDb db, HttpContext ctx) =>
        {
            var e = await db.Expenses.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            Apply(e, req, e.ByName == "" ? ctx.Me()!.Name : e.ByName);
            await db.SaveChangesAsync();
            return Results.Ok(new { e.Id });
        }).Need(Perm.Admin);

        app.MapDelete("/api/expenses/{id:int}", async (int id, AppDb db) =>
        {
            var e = await db.Expenses.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            db.Expenses.Remove(e); await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.Admin);

        // ---- Xuất Excel từ bảng đang xem ----
        app.MapPost("/api/export", (ExportReq req) =>
        {
            using var wb = new XLWorkbook();
            foreach (var sh in req.Sheets)
            {
                var name = new string((sh.Name ?? "Sheet").Where(c => !"[]*?/\\:".Contains(c)).ToArray());
                if (name.Length > 31) name = name[..31];
                if (name == "") name = "Sheet";
                var ws = wb.AddWorksheet(name);
                ws.Cell(1, 1).Value = req.Title; ws.Cell(1, 1).Style.Font.Bold = true; ws.Cell(1, 1).Style.Font.FontSize = 14;
                for (int c = 0; c < sh.Columns.Count; c++) { ws.Cell(3, c + 1).Value = sh.Columns[c]; ws.Cell(3, c + 1).Style.Font.Bold = true; ws.Cell(3, c + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#E7F1EC"); }
                int r = 4;
                foreach (var row in sh.Rows)
                {
                    for (int c = 0; c < row.Count; c++)
                    {
                        var v = row[c];
                        var cell = ws.Cell(r, c + 1);
                        if (v.ValueKind == JsonValueKind.Number) { cell.Value = v.GetDouble(); cell.Style.NumberFormat.Format = "#,##0.##"; }
                        else if (v.ValueKind == JsonValueKind.String) cell.Value = v.GetString();
                        else if (v.ValueKind is JsonValueKind.True or JsonValueKind.False) cell.Value = v.GetBoolean() ? "Có" : "Không";
                    }
                    r++;
                }
                ws.Columns().AdjustToContents(3, r);
            }
            var safe = new string(Qr.RemoveDiacritics(req.Title).Replace(' ', '-').Where(ch => char.IsLetterOrDigit(ch) || ch == '-').ToArray());
            return AdminMenuApi.Xlsx(wb, (safe == "" ? "bao-cao" : safe) + ".xlsx");
        }).Need();
    }

    static void Apply(Expense e, ExpenseReq r, string by)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) throw new ApiError("Nhập nội dung khoản chi");
        if (r.Amount <= 0) throw new ApiError("Nhập số tiền");
        e.Kind = r.Kind == "fixed" ? "fixed" : "extra";
        e.Name = r.Name.Trim(); e.Group = (r.Group ?? "").Trim(); e.Amount = r.Amount; e.How = r.How ?? ""; e.Source = r.Source ?? ""; e.Active = r.Active; e.ByName = by;
        if (e.Kind == "extra")
        {
            if (!DateTime.TryParse(r.Date, out var d)) d = DateTime.Today;
            e.Date = d.Date;
        }
    }
}
