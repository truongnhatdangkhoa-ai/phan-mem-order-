using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using QuanLyQuan.App;
using QuanLyQuan.App.Printing;
using QuanLyQuan.Data;
using QuanLyQuan.Services;

// Công cụ nội bộ: tạo dữ liệu mẫu và chụp ảnh mọi màn hình của app (chạy không cần màn hình thật).
// Chạy: dotnet run --project tools/Screenshots -- <thư mục ảnh>
var outDir = Path.GetFullPath(args.Length > 0 ? args[0] : "screenshots");
Directory.CreateDirectory(outDir);
var vi = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = vi;
System.Globalization.CultureInfo.CurrentCulture = vi;

AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).WithInterFont().SetupWithoutStarting();

var data = Path.Combine(Path.GetTempPath(), "qlq-shots-" + Guid.NewGuid().ToString("N")[..6]);
App.InitServices(data, startPhoneServer: false);
var owner = Store.Use(db => db.Staff.First(s => s.Name == "Chủ quán"));
App.Me = owner;
Demo.Make(owner);

var errors = new List<string>();
void Pump() { for (var i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(30); } }
void Snap(Window w, string name)
{
    Pump();
    using var frame = w.CaptureRenderedFrame();
    frame?.Save(Path.Combine(outDir, name + ".png"));
    Console.WriteLine("  " + name);
}

try
{
    var login = new LoginWindow();
    login.Show(); Snap(login, "00-dang-nhap"); login.Close();
}
catch (Exception e) { errors.Add("login: " + e); }

var main = new MainWindow { Width = 1440, Height = 900, WindowState = WindowState.Normal };
main.Show(); Pump();
var openOrder = Store.Use(db => db.Orders.Where(o => o.Status == "open" && o.TableId != null).Select(o => o.Id).First());
var pages = new (string key, object? arg, string file)[]
{
    ("tables", null, "01-so-do-ban"), ("order", openOrder, "02-goi-mon"), ("reservations", null, "03-dat-ban"), ("invoices", null, "04-hoa-don"),
    ("menu", null, "05-thuc-don"), ("inventory", null, "06-kho"), ("inventory", "receipts", "06b-nhap-kho"), ("inventory", "count", "06c-kiem-kho"),
    ("recipes", (int?)Store.Use(db => db.MenuItems.First(i => i.Code == "CFSD").Id), "07-dinh-luong"), ("usage", null, "08-san-luong"), ("forecast", null, "09-du-tru"),
    ("reports", null, "10-bao-cao"), ("profit", null, "11-loi-nhuan"), ("expenses", null, "12-chi-phi"), ("staff", null, "13-nhan-vien"), ("settings", null, "14-cai-dat"),
};
foreach (var (key, arg, file) in pages)
{
    try { main.Navigate(key, arg); Snap(main, file); }
    catch (Exception e) { errors.Add($"{key}: {e}"); Console.WriteLine("  [LỖI] " + key + ": " + e.Message); }
}

// phiếu in
try
{
    var paid = Store.Use(db => db.Orders.Where(o => o.Status == "paid").OrderByDescending(o => o.Id).Select(o => o.Id).First());
    foreach (var (name, doc) in new[] { ("20-hoa-don-in", Store.Use(db => PrintDocs.Invoice(db, paid))), ("21-phieu-bep", Store.Use(db => PrintDocs.Kitchen(db, openOrder, null)).First()) })
    {
        var w = new Window { Width = 380, Height = 900, Content = new Border { Background = Avalonia.Media.Brushes.White, Padding = new Thickness(16), Child = Printer.Render(doc) } };
        w.Show(); Snap(w, name); w.Close();
    }
}
catch (Exception e) { errors.Add("print: " + e); }

// thao tác thật trên màn Gọi món: thêm món, gửi bếp (in → xem trước vì không phải Windows)
try
{
    var o = Store.Use(db => OrderService.OpenForTable(db, 12, 2, owner.Name));
    main.Navigate("order", o.Id); Pump();
    var v = Store.Use(db => OrderService.AddItem(db, owner, o.Id, db.MenuItems.First(i => i.Code == "BX").Id, null, null, 2, ""));
    if (v.Totals.Subtotal != 58000) errors.Add("Tổng tiền sai: " + v.Totals.Subtotal);
}
catch (Exception e) { errors.Add("order-action: " + e); }

main.Close();
Console.WriteLine($"\nẢnh ở: {outDir}");
if (errors.Count > 0) { Console.WriteLine("\nLỖI:\n" + string.Join("\n", errors)); return 1; }
Console.WriteLine("Tất cả màn hình mở được, không lỗi.");
return 0;
