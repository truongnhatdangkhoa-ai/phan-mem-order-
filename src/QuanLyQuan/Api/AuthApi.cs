using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;
using QuanLyQuan.Services;

namespace QuanLyQuan.Api;

public record PinReq(string Pin);
public record ClockReq(string Pin, string Action);

public static class AuthApi
{
    public static object StaffDto(Staff s) => new { s.Id, s.Name, s.Role, s.Perms, s.Phone, s.HourlyWage, s.Active, startDate = s.StartDate };

    public static void MapAuth(this WebApplication app)
    {
        app.MapPost("/api/login", async (PinReq req, AppDb db, HttpContext ctx) =>
        {
            var staff = await Auth.ByPin(db, req.Pin);
            if (staff == null) return Results.Json(new { error = "Mã PIN không đúng" }, statusCode: 400);
            var sid = AppDb.NewToken(32);
            db.Sessions.Add(new Session { Id = sid, StaffId = staff.Id, Created = DateTime.Now });
            await db.SaveChangesAsync();
            ctx.Response.Cookies.Append(Auth.Cookie, sid, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax, Expires = DateTimeOffset.Now.AddDays(30) });
            var open = await db.TimeEntries.AnyAsync(t => t.StaffId == staff.Id && t.Out == null);
            return Results.Ok(new { staff = StaffDto(staff), session = sid, clockedIn = open });
        });

        app.MapPost("/api/logout", async (AppDb db, HttpContext ctx) =>
        {
            var sid = ctx.Request.Cookies[Auth.Cookie];
            if (sid != null)
            {
                var s = await db.Sessions.FindAsync(sid);
                if (s != null) { db.Sessions.Remove(s); await db.SaveChangesAsync(); }
            }
            ctx.Response.Cookies.Delete(Auth.Cookie);
            return Results.Ok(new { ok = true });
        });

        app.MapGet("/api/me", async (AppDb db, HttpContext ctx) =>
        {
            var me = ctx.Me()!;
            var s = await db.GetSettings();
            var open = await db.TimeEntries.AnyAsync(t => t.StaffId == me.Id && t.Out == null);
            return Results.Ok(new { staff = StaffDto(me), shopName = s.ShopName, clockedIn = open });
        }).Need();

        // Chấm công bằng PIN (không cần đăng nhập)
        app.MapPost("/api/clock", async (ClockReq req, AppDb db) =>
        {
            var staff = await Auth.ByPin(db, req.Pin) ?? throw new ApiError("Mã PIN không đúng");
            var open = await db.TimeEntries.Where(t => t.StaffId == staff.Id && t.Out == null).OrderByDescending(t => t.In).FirstOrDefaultAsync();
            string msg;
            if (req.Action == "in")
            {
                if (open != null) throw new ApiError($"{staff.Name} đã vào ca lúc {open.In:HH:mm}");
                db.TimeEntries.Add(new TimeEntry { StaffId = staff.Id, In = DateTime.Now });
                msg = $"{staff.Name} vào ca lúc {DateTime.Now:HH:mm}";
            }
            else
            {
                if (open == null) throw new ApiError($"{staff.Name} chưa vào ca");
                open.Out = DateTime.Now;
                var h = (open.Out.Value - open.In).TotalHours;
                msg = $"{staff.Name} ra ca lúc {DateTime.Now:HH:mm} · làm {h:0.0} giờ";
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { message = msg });
        });
    }
}
