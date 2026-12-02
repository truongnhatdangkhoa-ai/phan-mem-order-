using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;
using QuanLyQuan.Services;

namespace QuanLyQuan.Api;

public record StaffReq(string Name, string Phone, string Role, int Perms, long HourlyWage, bool Active, string? Pin);
public record ShiftReq(int StaffId, string Date, string Label, string Start, string End);
public record TimeEntryReq(int StaffId, string In, string? Out);

public static class StaffApi
{
    public static void MapStaff(this WebApplication app)
    {
        app.MapGet("/api/staff", async (AppDb db) =>
        {
            var staff = await db.Staff.OrderByDescending(s => s.Active).ThenBy(s => s.Id).ToListAsync();
            var today = DateTime.Today;
            var entries = await db.TimeEntries.Where(e => e.In >= today || e.Out == null).ToListAsync();
            var shifts = await db.Shifts.Where(s => s.Date >= today.AddDays(-(((int)today.DayOfWeek + 6) % 7)) && s.Date < today.AddDays(7)).ToListAsync();
            var now = DateTime.Now;
            return Results.Ok(staff.Select(s =>
            {
                var open = entries.FirstOrDefault(e => e.StaffId == s.Id && e.Out == null);
                var shift = shifts.FirstOrDefault(x => x.StaffId == s.Id && x.Date == today);
                string status, shiftText = shift == null ? "—" : $"{shift.Start}–{shift.End}";
                if (!s.Active) status = "inactive";
                else if (open != null) status = "on";
                else if (entries.Any(e => e.StaffId == s.Id && e.In >= today)) status = "done";
                else if (shift != null && TimeSpan.TryParse(shift.Start, out var st) && now.TimeOfDay > st) status = "late";
                else status = "off";
                return new { s.Id, s.Name, s.Phone, s.Role, s.Perms, s.HourlyWage, s.Active, s.StartDate, status, shift = shiftText, clockIn = open?.In };
            }));
        }).Need(Perm.Admin);

        app.MapPost("/api/staff", async (StaffReq req, AppDb db) =>
        {
            var s = new Staff();
            await Apply(db, s, req, true);
            db.Staff.Add(s); await db.SaveChangesAsync();
            return Results.Ok(new { s.Id });
        }).Need(Perm.Admin);

        app.MapPut("/api/staff/{id:int}", async (int id, StaffReq req, AppDb db, HttpContext ctx) =>
        {
            var s = await db.Staff.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            if (s.Id == ctx.Me()!.Id && (!req.Active || (req.Perms & Perm.Admin) == 0)) throw new ApiError("Không thể tự khoá hoặc bỏ quyền quản trị của chính mình");
            await Apply(db, s, req, false);
            if (!s.Active) db.Sessions.RemoveRange(db.Sessions.Where(x => x.StaffId == s.Id));
            await db.SaveChangesAsync();
            return Results.Ok(new { s.Id });
        }).Need(Perm.Admin);

        // lịch ca theo tuần
        app.MapGet("/api/shifts", async (DateTime? from, AppDb db) =>
        {
            var f = (from ?? DateTime.Today).Date; var t = f.AddDays(7);
            return Results.Ok(await db.Shifts.Where(s => s.Date >= f && s.Date < t).ToListAsync());
        }).Need();

        app.MapPost("/api/shifts", async (ShiftReq req, AppDb db) =>
        {
            if (!DateTime.TryParse(req.Date, out var d)) throw new ApiError("Ngày không hợp lệ");
            var old = await db.Shifts.Where(s => s.StaffId == req.StaffId && s.Date == d.Date).ToListAsync();
            db.Shifts.RemoveRange(old);
            if (req.Label == "Nghỉ")
                db.Shifts.Add(new ShiftPlan { StaffId = req.StaffId, Date = d.Date, Label = "Nghỉ" });
            else if (!string.IsNullOrWhiteSpace(req.Start))
            {
                if (!TimeSpan.TryParse(req.Start, out _) || !TimeSpan.TryParse(req.End, out _)) throw new ApiError("Giờ ca không hợp lệ (ví dụ 06:00)");
                db.Shifts.Add(new ShiftPlan { StaffId = req.StaffId, Date = d.Date, Label = req.Label ?? "", Start = req.Start, End = req.End ?? "" });
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.Admin);

        // chấm công
        app.MapGet("/api/timesheet", async (DateTime? from, DateTime? to, AppDb db) =>
        {
            var f = (from ?? DateTime.Today.AddDays(-6)).Date; var t = (to ?? DateTime.Today).Date.AddDays(1);
            var names = await db.Staff.ToDictionaryAsync(s => s.Id, s => s.Name);
            var list = await db.TimeEntries.Where(e => e.In >= f && e.In < t).OrderByDescending(e => e.In).ToListAsync();
            return Results.Ok(list.Select(e => new { e.Id, e.StaffId, name = names.GetValueOrDefault(e.StaffId, "?"), e.In, e.Out, hours = Math.Round(((e.Out ?? DateTime.Now) - e.In).TotalHours, 2) }));
        }).Need(Perm.Admin);

        app.MapPost("/api/timesheet", async (TimeEntryReq req, AppDb db) =>
        {
            if (!DateTime.TryParse(req.In, out var i)) throw new ApiError("Giờ vào không hợp lệ");
            DateTime? o = null;
            if (!string.IsNullOrWhiteSpace(req.Out)) { if (!DateTime.TryParse(req.Out, out var oo)) throw new ApiError("Giờ ra không hợp lệ"); o = oo; if (o <= i) throw new ApiError("Giờ ra phải sau giờ vào"); }
            db.TimeEntries.Add(new TimeEntry { StaffId = req.StaffId, In = i, Out = o });
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.Admin);

        app.MapPut("/api/timesheet/{id:int}", async (int id, TimeEntryReq req, AppDb db) =>
        {
            var e = await db.TimeEntries.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            if (!DateTime.TryParse(req.In, out var i)) throw new ApiError("Giờ vào không hợp lệ");
            DateTime? o = null;
            if (!string.IsNullOrWhiteSpace(req.Out)) { if (!DateTime.TryParse(req.Out, out var oo)) throw new ApiError("Giờ ra không hợp lệ"); o = oo; if (o <= i) throw new ApiError("Giờ ra phải sau giờ vào"); }
            e.In = i; e.Out = o;
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.Admin);

        app.MapDelete("/api/timesheet/{id:int}", async (int id, AppDb db) =>
        {
            var e = await db.TimeEntries.FindAsync(id) ?? throw new ApiError("Không tìm thấy", 404);
            db.TimeEntries.Remove(e); await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        }).Need(Perm.Admin);

        app.MapGet("/api/payroll", async (string? month, AppDb db) =>
        {
            var m = DateTime.TryParse((month ?? "") + "-01", out var d) ? d : DateTime.Today;
            return Results.Ok(await Reports.Payroll(db, m));
        }).Need(Perm.Admin);
    }

    static async Task Apply(AppDb db, Staff s, StaffReq r, bool isNew)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) throw new ApiError("Nhập họ tên");
        s.Name = r.Name.Trim(); s.Phone = (r.Phone ?? "").Trim(); s.Role = string.IsNullOrWhiteSpace(r.Role) ? "Phục vụ" : r.Role.Trim();
        s.Perms = r.Perms & Perm.All; s.HourlyWage = Math.Max(0, r.HourlyWage); s.Active = r.Active;
        if (!string.IsNullOrWhiteSpace(r.Pin))
        {
            var pin = r.Pin.Trim();
            if (pin.Length < 4 || pin.Length > 8 || !pin.All(char.IsDigit)) throw new ApiError("Mã PIN phải là 4–8 chữ số");
            var h = AppDb.HashPin(pin);
            if (await db.Staff.AnyAsync(x => x.PinHash == h && x.Id != s.Id)) throw new ApiError("Mã PIN này đã có người dùng, chọn mã khác");
            s.PinHash = h;
        }
        else if (isNew) throw new ApiError("Đặt mã PIN cho nhân viên mới");
    }
}
