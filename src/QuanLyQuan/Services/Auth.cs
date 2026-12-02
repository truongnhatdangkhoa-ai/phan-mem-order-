using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;

namespace QuanLyQuan.Services;

public static class Auth
{
    public const string Cookie = "qlq_s";

    public static Staff? Me(this HttpContext ctx) => ctx.Items["staff"] as Staff;

    public static async Task<Staff?> Resolve(HttpContext ctx, AppDb db)
    {
        if (ctx.Items["staff"] is Staff cached) return cached;
        var sid = ctx.Request.Cookies[Cookie] ?? ctx.Request.Headers["X-Session"].FirstOrDefault();
        if (string.IsNullOrEmpty(sid)) return null;
        var s = await db.Sessions.FindAsync(sid);
        if (s == null) return null;
        var staff = await db.Staff.FirstOrDefaultAsync(x => x.Id == s.StaffId && x.Active);
        if (staff != null) ctx.Items["staff"] = staff;
        return staff;
    }

    /// <summary>Endpoint cần đăng nhập và có quyền perm (0 = chỉ cần đăng nhập).</summary>
    public static TBuilder Need<TBuilder>(this TBuilder b, int perm = 0) where TBuilder : IEndpointConventionBuilder
    {
        b.AddEndpointFilter(async (ic, next) =>
        {
            var ctx = ic.HttpContext;
            var db = ctx.RequestServices.GetRequiredService<AppDb>();
            var staff = await Resolve(ctx, db);
            if (staff == null) return Results.Json(new { error = "Chưa đăng nhập" }, statusCode: 401);
            if (perm != 0 && (staff.Perms & perm) == 0)
                return Results.Json(new { error = "Bạn không có quyền làm việc này" }, statusCode: 403);
            return await next(ic);
        });
        return b;
    }

    public static bool Has(this Staff s, int perm) => (s.Perms & perm) != 0;

    /// <summary>Tìm nhân viên theo PIN (dùng cho duyệt của quản lý).</summary>
    public static async Task<Staff?> ByPin(AppDb db, string? pin)
    {
        if (string.IsNullOrWhiteSpace(pin)) return null;
        var h = AppDb.HashPin(pin);
        return await db.Staff.FirstOrDefaultAsync(x => x.PinHash == h && x.Active);
    }
}

public class ApiError : Exception
{
    public int Status { get; }
    public ApiError(string msg, int status = 400) : base(msg) { Status = status; }
}
