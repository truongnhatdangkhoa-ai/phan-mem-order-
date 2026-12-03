using System.Drawing.Printing;
using QuanLyQuan.App.Printing;
using QuanLyQuan.Services;

namespace QuanLyQuan.App;

/// <summary>
/// QuanLyQuan.exe --tu-kiem : kiểm tra nhanh bản đóng gói (dùng trên máy Windows của GitHub sau mỗi lần build):
/// mở dữ liệu SQLite mới, chạy máy chủ điện thoại, gọi thử, bán 1 hoá đơn, in thử ra PDF (nếu có máy in "Microsoft Print to PDF").
/// </summary>
public static class SelfTest
{
    public static int Run()
    {
        var log = new List<string>();
        void Ok(string m) { log.Add("OK  " + m); Console.WriteLine("OK  " + m); }
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "qlq-tukiem-" + Guid.NewGuid().ToString("N")[..6]);
            Store.Init(dir);
            Ok("Mở dữ liệu SQLite: " + Store.DbPath);
            int port = Enumerable.Range(5100, 200).First(App.PortFree);
            var web = Server.PhoneServer.Build(port, listenAll: false);
            web.StartAsync().GetAwaiter().GetResult();
            using (var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") })
            {
                if (http.GetStringAsync("/api/ping").GetAwaiter().GetResult() != "qlq-ok") throw new Exception("ping sai");
                var token = Store.Use(db => db.Tables.First().Token);
                var page = http.GetStringAsync("/m/" + token).GetAwaiter().GetResult();
                if (!page.Contains("m.js")) throw new Exception("trang gọi món sai");
                http.GetStringAsync("/api/m/" + token).GetAwaiter().GetResult();
            }
            Ok("Máy chủ điện thoại khách chạy ở cổng " + port);
            web.StopAsync().GetAwaiter().GetResult();

            var me = Store.Use(db => StaffService.Login(db, "1234"));
            var o = Store.Use(db => OrderService.OpenForTable(db, 1, 2, me.Name));
            Store.Use(db => OrderService.AddItem(db, me, o.Id, db.MenuItems.First(i => i.Code == "CFSD").Id, null, null, 2, ""));
            var paid = Store.Use(db => OrderService.Pay(db, me, o.Id, "cash", 100000));
            if (paid.Order.Total != 50000 || paid.Change != 50000) throw new Exception("tính tiền sai: " + paid.Order.Total);
            Ok("Bán 1 hoá đơn 50.000đ, thối 50.000đ");

            var doc = Store.Use(db => PrintDocs.Invoice(db, o.Id));
            if (OperatingSystem.IsWindows())
            {
                var printers = Printer.Installed();
                Ok("Máy in trên máy: " + (printers.Count == 0 ? "(không có)" : string.Join(", ", printers)));
                var pdf = printers.FirstOrDefault(p => p.Contains("PDF", StringComparison.OrdinalIgnoreCase));
                if (pdf != null)
                {
                    var file = Path.Combine(dir, "hoa-don.pdf");
                    PrintToFile(doc, pdf, file);
                    for (int i = 0; i < 20 && !File.Exists(file); i++) Thread.Sleep(500);
                    if (!File.Exists(file)) throw new Exception("In ra PDF không tạo được file");
                    Ok($"In hoá đơn ra {pdf}: {new FileInfo(file).Length} byte");
                }
            }
            Console.WriteLine("TỰ KIỂM: ĐẠT");
            log.Add("TU KIEM: DAT");
            File.WriteAllLines("tu-kiem.log", log);
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine("TỰ KIỂM: LỖI – " + e);
            log.Add("LOI: " + e);
            try { File.WriteAllLines("tu-kiem.log", log); } catch { }
            return 1;
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static void PrintToFile(PrintDoc doc, string printer, string file)
    {
        using var pd = new PrintDocument();
        pd.PrinterSettings.PrinterName = printer;
        pd.PrinterSettings.PrintToFile = true;
        pd.PrinterSettings.PrintFileName = file;
        Printer.PrintWith(pd, doc);
    }
}
