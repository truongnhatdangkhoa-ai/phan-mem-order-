using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using QuanLyQuan.Services;

namespace QuanLyQuan.Server;

public record PhoneOrderReq(List<PhoneLine> Items, string? Note, string? PayPref, string ClientKey);
public record PhoneCancelReq(string Key, string? Reason);
public record PhoneCallReq(string? Note);
public record BookingReq(string Date, string Time, int People, string Name, string Phone, string? Note);
public record BookingCancelReq(string Phone);

/// <summary>
/// Máy chủ web nhỏ chạy NGẦM trong app: chỉ phục vụ điện thoại của khách (menu QR gọi món, đặt bàn) – khách không phải cài app.
/// Thu ngân / quản lý dùng cửa sổ app, không dùng trang web.
/// </summary>
public static class PhoneServer
{
    public static CallBell Bell { get; } = new();

    public static WebApplication Build(int port, bool listenAll = true)
    {
        var b = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory, Args = Array.Empty<string>() });
        b.Logging.ClearProviders();
        b.WebHost.UseUrls($"http://{(listenAll ? "0.0.0.0" : "127.0.0.1")}:{port}");
        b.Services.Configure<JsonOptions>(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            o.SerializerOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
        });
        var app = b.Build();
        Map(app);
        return app;
    }

    static IResult Err(BusinessException e) => Results.Json(new { error = e.Message }, statusCode: e.Status);
    static IResult Do(Func<Data.AppDb, object> f)
    {
        try { using var db = Store.Open(); return Results.Ok(f(db)); }
        catch (BusinessException e) { return Err(e); }
    }

    public static void Map(WebApplication app)
    {
        var files = new ManifestEmbeddedFileProvider(typeof(PhoneServer).Assembly, "wwwroot");
        IResult Page(string path) => Results.File(files.GetFileInfo(path).CreateReadStream(), "text/html; charset=utf-8");
        app.UseStaticFiles(new StaticFileOptions { FileProvider = files, OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache" });
        if (Directory.Exists(Store.ImagesDir))
            app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(Store.ImagesDir), RequestPath = "/images" });

        app.MapGet("/", () => Results.Content("<!doctype html><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><body style='font-family:sans-serif;padding:30px;text-align:center'><h2>Quản Lý Quán</h2><p>Quét mã QR trên bàn để gọi món, hoặc <a href='/dat-ban'>đặt bàn trước</a>.</p>", "text/html; charset=utf-8"));
        app.MapGet("/m/{token:regex(^[a-z0-9]+$)}", (string token) => Page("m/index.html"));
        app.MapGet("/dat-ban", () => Page("m/booking.html"));
        app.MapGet("/api/ping", () => Results.Text("qlq-ok"));

        // ---- Gọi món ----
        app.MapGet("/api/m/{token}", (string token) => Do(db =>
        {
            var t = PhoneService.TableByToken(db, token);
            var s = db.GetSettings();
            var menu = OrderService.Menu(db, onlyQr: true);
            return new
            {
                shopName = s.ShopName, tableName = t.Name, enabled = s.QrOrderEnabled, canCancel = s.CustomerCanCancel,
                hasBank = !string.IsNullOrWhiteSpace(s.BankAccount) && !string.IsNullOrWhiteSpace(s.BankBin),
                categories = menu.Categories.Where(c => menu.Items.Any(i => i.Item.CategoryId == c.Id)).Select(c => new { c.Id, c.Name }),
                items = menu.Items.Select(e => new
                {
                    e.Item.Id, e.Item.CategoryId, e.Item.Name, e.Item.Price, e.Item.OutOfStock, e.Item.Image,
                    sizes = e.Sizes.Select(x => new { x.Id, x.Name, x.Extra }), options = e.Options.Select(x => new { x.Id, x.Name, x.Extra })
                })
            };
        }));

        app.MapPost("/api/m/{token}/orders", (string token, PhoneOrderReq req) => Do(db => new { code = PhoneService.PlaceOrder(db, token, req.Items, req.Note, req.PayPref, req.ClientKey) }));

        app.MapGet("/api/m/{token}/orders", (string token, string key) => Do(db =>
        {
            var s = db.GetSettings();
            return PhoneService.MyOrders(db, token, key).Select(v => new
            {
                v.Order.Code, v.Order.Status, v.Order.CreatedAt, v.Order.Total, v.Order.Reason, v.Order.Note, v.Order.PayPref,
                items = v.Lines.Select(l => new { l.Qty, l.Name, l.Size, l.Options, l.Note, l.Price }),
                canCancel = v.CanCancel,
                qr = v.Order.PayPref == "transfer" && v.Order.Status is not ("cancelled" or "rejected") && Qr.VietQrForSettings(s, v.Order.Total, $"{v.Order.TableName} {v.Order.Code}") is { } p ? Qr.DataUri(p, 6) : null,
                bank = v.Order.PayPref == "transfer" ? new { s.BankName, s.BankAccount, s.BankOwner } : null
            }).ToList();
        }));

        app.MapPost("/api/m/{token}/orders/{code}/cancel", (string token, string code, PhoneCancelReq req) => Do(db => { PhoneService.CustomerCancel(db, token, code, req.Key, req.Reason); return new { ok = true }; }));

        app.MapPost("/api/m/{token}/call", (string token, PhoneCallReq req) => Do(db =>
        {
            var t = PhoneService.TableByToken(db, token);
            Bell.Ring(t.Name, (req.Note ?? "").Trim());
            return new { ok = true };
        }));

        // ---- Đặt bàn ----
        app.MapGet("/api/booking/info", (string? date) => Do(db =>
        {
            var s = db.GetSettings();
            var day = DateTime.TryParse(date, out var d) ? d.Date : DateTime.Today;
            return new { shopName = s.ShopName, enabled = s.OnlineBooking, holdMinutes = s.HoldMinutes, slots = BookingService.SlotsFor(db, day).Select(x => new { x.Time, x.Full, x.Past }) };
        }));
        app.MapPost("/api/booking", (BookingReq req) => Do(db =>
        {
            var r = BookingService.CustomerBook(db, req.Date, req.Time, req.People, req.Name, req.Phone, req.Note);
            return new { r.Code, time = r.Time, r.People, r.Status };
        }));
        app.MapGet("/api/booking/{code}", (string code, string phone) => Do(db =>
        {
            var r = BookingService.Lookup(db, code, phone);
            return new { r.Code, time = r.Time, r.People, r.Status, r.Name, r.Note };
        }));
        app.MapPost("/api/booking/{code}/cancel", (string code, BookingCancelReq req) => Do(db => { BookingService.CustomerCancel(db, code, req.Phone); return new { ok = true }; }));
    }
}
