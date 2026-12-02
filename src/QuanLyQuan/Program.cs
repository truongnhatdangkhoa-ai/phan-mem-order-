using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using QuanLyQuan.Api;
using QuanLyQuan.Data;
using QuanLyQuan.Services;

// Thư mục dữ liệu nằm cạnh file .exe (hoặc QLQ_DATA nếu đặt)
var dataDir = Environment.GetEnvironmentVariable("QLQ_DATA");
if (string.IsNullOrWhiteSpace(dataDir)) dataDir = Path.Combine(AppContext.BaseDirectory, "data");
Directory.CreateDirectory(dataDir);
Directory.CreateDirectory(Path.Combine(dataDir, "images"));
Directory.CreateDirectory(Path.Combine(dataDir, "backups"));

try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
var noBrowser = args.Contains("--no-browser") || Environment.GetEnvironmentVariable("QLQ_NO_BROWSER") == "1";

// Cổng: QLQ_PORT > data/port.txt > 5000. Giữ cố định để mã QR đã in vẫn dùng được.
var portFile = Path.Combine(dataDir, "port.txt");
int port = 5000;
if (int.TryParse(Environment.GetEnvironmentVariable("QLQ_PORT"), out var envPort)) port = envPort;
else if (File.Exists(portFile) && int.TryParse(File.ReadAllText(portFile).Trim(), out var filePort)) port = filePort;
if (!noBrowser)
{
    // Phần mềm đã chạy rồi → chỉ mở trình duyệt
    if (Startup.IsOurServer(port))
    {
        Console.WriteLine($"Phần mềm đang chạy sẵn – mở http://localhost:{port}");
        Startup.OpenBrowser($"http://localhost:{port}");
        return;
    }
    if (!Startup.PortFree(port))
    {
        var old = port;
        port = Enumerable.Range(port + 1, 50).FirstOrDefault(Startup.PortFree, port);
        Console.WriteLine($"Cổng {old} đang bị chương trình khác dùng – chuyển sang cổng {port}. Nhớ in lại mã QR các bàn.");
    }
    try { File.WriteAllText(portFile, port.ToString()); } catch { }
}
Net.Port = port;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.Hosting.Lifetime", LogLevel.Information);
if (Environment.GetEnvironmentVariable("ASPNETCORE_URLS") == null && builder.Configuration["urls"] == null)
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

builder.Services.Configure<JsonOptions>(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.SerializerOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
});
var dbPath = Path.Combine(dataDir, "quan.db");
builder.Services.AddDbContext<AppDb>(o => o.UseSqlite($"Data Source={dbPath}"));
builder.Services.AddSingleton(new AppPaths(dataDir, dbPath));
builder.Services.AddSingleton<CallBell>();
builder.Services.AddHostedService<BackupService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    db.Database.EnsureCreated();
    db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
    Seed.Run(db);
}

// Lỗi nghiệp vụ → JSON {error}
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (ApiError e)
    {
        if (ctx.Response.HasStarted) throw;
        ctx.Response.StatusCode = e.Status;
        await ctx.Response.WriteAsJsonAsync(new { error = e.Message });
    }
});

// Giao diện web nhúng trong file .exe
var embedded = new ManifestEmbeddedFileProvider(typeof(Program).Assembly, "wwwroot");
app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = embedded });
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = embedded,
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache"
});
app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(Path.Combine(dataDir, "images")), RequestPath = "/images" });

app.MapAuth();
app.MapPos();
app.MapPhone();
app.MapBooking();
app.MapAdminMenu();
app.MapInventory();
app.MapStaff();
app.MapReports();
app.MapSettings();
app.MapPrint();

// Trang điện thoại: /m/{token} và /dat-ban
app.MapGet("/m/{token:regex(^[a-z0-9]+$)}",() => Results.File(embedded.GetFileInfo("m/index.html").CreateReadStream(), "text/html; charset=utf-8"));
app.MapGet("/dat-ban", () => Results.File(embedded.GetFileInfo("m/booking.html").CreateReadStream(), "text/html; charset=utf-8"));

app.Lifetime.ApplicationStarted.Register(() =>
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    Console.WriteLine();
    Console.WriteLine("==============================================");
    Console.WriteLine("  PHẦN MỀM QUẢN LÝ QUÁN ĐANG CHẠY");
    Console.WriteLine($"  Máy này:       http://localhost:{port}");
    foreach (var ip in Net.LanIps()) Console.WriteLine($"  Mạng nội bộ:   http://{ip}:{port}");
    Console.WriteLine($"  Dữ liệu lưu ở: {dataDir}");
    Console.WriteLine("  Đóng cửa sổ này = tắt phần mềm.");
    Console.WriteLine("==============================================");
    if (!noBrowser) Startup.OpenBrowser($"http://localhost:{port}");
});

app.MapGet("/api/ping", () => Results.Text("qlq-ok"));

app.Run();

public record AppPaths(string DataDir, string DbPath);

public static class Startup
{
    public static bool PortFree(int port)
    {
        try { var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Any, port); l.Start(); l.Stop(); return true; }
        catch { return false; }
    }

    public static bool IsOurServer(int port)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(1.5) };
            return http.GetStringAsync($"http://localhost:{port}/api/ping").GetAwaiter().GetResult() == "qlq-ok";
        }
        catch { return false; }
    }

    public static void OpenBrowser(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }
}

public partial class Program { }
