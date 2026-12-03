using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using QuanLyQuan.Data;
using QuanLyQuan.Server;
using QuanLyQuan.Services;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace QuanLyQuan.Tests;

/// <summary>Mỗi bài kiểm thử dùng một thư mục dữ liệu SQLite mới (có dữ liệu mẫu ban đầu).</summary>
public abstract class TestBase : IDisposable
{
    protected readonly string Dir = Path.Combine(Path.GetTempPath(), "qlq-test-" + Guid.NewGuid().ToString("N"));
    protected TestBase() { Store.Init(Dir); }
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(Dir, true); } catch { } }

    protected static T Db<T>(Func<AppDb, T> f) => Store.Use(f);
    protected static Staff Pin(string pin) => Db(db => StaffService.Login(db, pin));
    protected static int Item(string code) => Db(db => db.MenuItems.First(i => i.Code == code).Id);
    protected static int Size(string code, string name) => Db(db => { var id = db.MenuItems.First(i => i.Code == code).Id; return db.Sizes.First(s => s.MenuItemId == id && s.Name == name).Id; });
    protected static double Stock(string name) => Db(db => db.Ingredients.First(i => i.Name == name).Stock);
    protected static BusinessException Fails(Action a) => Assert.Throws<BusinessException>(a);
}

public class OrderTests : TestBase
{
    [Fact]
    public void Dang_nhap_va_phan_quyen()
    {
        Assert.Equal("Mã PIN không đúng", Fails(() => Pin("0000")).Message);
        var waiter = Pin("3333");
        Assert.Equal(403, Fails(() => Db(db => SettingsService.Save(db, waiter, new ShopSettings { ShopName = "x" }))).Status);
        var o = Db(db => OrderService.OpenForTable(db, 1, 2, waiter.Name));
        Db(db => OrderService.AddItem(db, waiter, o.Id, Item("NS"), null, null, 1, ""));
        Assert.Equal(403, Fails(() => Db(db => OrderService.Pay(db, waiter, o.Id, "cash", 0))).Status);   // phục vụ không thanh toán được
    }

    [Fact]
    public void Tinh_tien_giam_gia_lam_tron_thanh_toan_va_tru_kho()
    {
        var me = Pin("1234");
        double coffee0 = Stock("Cà phê bột"), milk0 = Stock("Sữa đặc"), suon0 = Stock("Sườn cốt lết");
        var o = Db(db => OrderService.OpenForTable(db, 1, 3, me.Name));
        var shot = Db(db => db.Options.First(x => x.MenuItemId == db.MenuItems.First(i => i.Code == "CFSD").Id && x.Name == "Thêm shot").Id);
        // 2 + 1 ly cà phê sữa size Lớn (25.000 + 6.000) + thêm shot (10.000) → gộp 1 dòng
        Db(db => OrderService.AddItem(db, me, o.Id, Item("CFSD"), Size("CFSD", "Lớn"), new[] { shot }, 2, ""));
        var v = Db(db => OrderService.AddItem(db, me, o.Id, Item("CFSD"), Size("CFSD", "Lớn"), new[] { shot }, 1, ""));
        Assert.Single(v.Items);
        v = Db(db => OrderService.AddItem(db, me, o.Id, Item("CSN"), null, null, 1, ""));
        Assert.Equal(3 * 41000 + 50000, v.Totals.Subtotal);

        var s = Db(db => db.GetSettings()); s.VatPct = 8; s.ServicePct = 5; s.RoundTo = 1000;
        Db(db => SettingsService.Save(db, me, s));
        v = Db(db => OrderService.Discount(db, me, o.Id, true, 0, 0, null));
        // 173.000 − 5% = 164.350 ; phí 5% = 8.218 ; VAT 8% của 172.568 = 13.805 ; 186.373 → làm tròn 186.000
        Assert.Equal(8650, v.Totals.Discount);
        Assert.Equal(8218, v.Totals.ServiceFee);
        Assert.Equal(13805, v.Totals.Vat);
        Assert.Equal(186000, v.Totals.Total);

        Assert.Equal("Tiền khách đưa chưa đủ", Fails(() => Db(db => OrderService.Pay(db, me, o.Id, "cash", 100000))).Message);
        var p = Db(db => OrderService.Pay(db, me, o.Id, "cash", 200000));
        Assert.Equal(14000, p.Change);
        // trừ kho: 3 ly size Lớn = 3 × 25 g cà phê, 3 × 40 ml sữa đặc ; 1 cơm sườn = 180 g sườn
        Assert.Equal(coffee0 - 0.075, Stock("Cà phê bột"), 6);
        Assert.Equal(milk0 - 0.120, Stock("Sữa đặc"), 6);
        Assert.Equal(suon0 - 0.180, Stock("Sườn cốt lết"), 6);
        // giá vốn chốt lúc thanh toán: ly lớn = 6.250 + 2.400 + 300 + 1.200 = 10.150 ; cơm sườn = 25.200 + 2.160
        Assert.Equal(3 * 10150 + 27360, Db(db => db.Orders.Find(o.Id)!.Cost));
        Fails(() => Db(db => OrderService.AddItem(db, me, o.Id, Item("NS"), null, null, 1, "")));   // đã đóng
        // phiếu in
        var doc = Db(db => PrintDocs.Invoice(db, o.Id));
        Assert.Contains(doc.Lines, l => l.Left == "HOÁ ĐƠN THANH TOÁN");
        Assert.Contains(doc.Lines, l => l.Left == "TỔNG CỘNG" && l.Right == "186.000đ");
        Assert.Contains(doc.Lines, l => l.Left == "Tiền thối lại" && l.Right == "14.000");
    }

    [Fact]
    public void Huy_mon_da_gui_bep_can_PIN_quan_ly_va_ghi_hao_hut()
    {
        var lan = Pin("1111");   // thu ngân – không có quyền huỷ món đã gửi
        var o = Db(db => OrderService.OpenForTable(db, 2, 1, lan.Name));
        Db(db => OrderService.AddItem(db, lan, o.Id, Item("CSN"), null, null, 2, ""));
        Db(db => OrderService.AddItem(db, lan, o.Id, Item("NS"), null, null, 1, ""));
        var (sent, batch) = Db(db => OrderService.Send(db, lan, o.Id));
        var tickets = Db(db => PrintDocs.Kitchen(db, o.Id, batch));
        Assert.Equal(new[] { "bar", "kitchen" }, tickets.Select(t => t.Role).OrderBy(x => x));   // phiếu bếp + phiếu pha chế riêng
        var csn = sent.Items.First(i => i.Name == "Cơm sườn nướng").Id;
        Fails(() => Db(db => OrderService.SetQty(db, lan, o.Id, csn, 1)));                                 // không bớt món đã gửi bằng nút −
        Fails(() => Db(db => OrderService.Cancel(db, lan, o.Id, new() { new(csn, 1) }, false, "", null, null)));   // thiếu lý do
        Assert.Equal(403, Fails(() => Db(db => OrderService.Cancel(db, lan, o.Id, new() { new(csn, 1) }, false, "Khách đổi ý", null, null))).Status);
        Assert.Equal(403, Fails(() => Db(db => OrderService.Cancel(db, lan, o.Id, new() { new(csn, 1) }, false, "Khách đổi ý", null, "3333"))).Status);
        var suon0 = Stock("Sườn cốt lết");
        var c = Db(db => OrderService.Cancel(db, lan, o.Id, new() { new(csn, 1) }, false, "Khách đổi ý", null, "2222"));
        Assert.NotNull(c.CancelLogId);
        Assert.Equal(60000, c.Order.Totals.Subtotal);
        Assert.Equal(suon0 - 0.18, Stock("Sườn cốt lết"), 6);
        var log = Db(db => db.CancelLogs.Single());
        Assert.Equal(("Nguyễn Thị Lan", "Trần Văn Minh", true, 50000L), (log.ByName, log.Approver, log.WasSent, log.Amount));
        var all = Db(db => OrderService.Cancel(db, lan, o.Id, null, true, "Khách bỏ về", null, "2222"));
        Assert.True(all.Closed);
        Assert.Equal("free", Db(OrderService.Map).Tables.First(t => t.Table.Id == 2).Status);
    }

    [Fact]
    public void Chuyen_gop_va_tach_ban()
    {
        var me = Pin("1234");
        var o1 = Db(db => OrderService.OpenForTable(db, 1, 2, me.Name)).Id;
        Db(db => OrderService.AddItem(db, me, o1, Item("CFD"), Size("CFD", "Nhỏ"), null, 4, ""));
        Assert.False(Db(db => OrderService.Move(db, me, o1, 5)).merged);
        var o2 = Db(db => OrderService.OpenForTable(db, 6, 1, me.Name)).Id;
        Db(db => OrderService.AddItem(db, me, o2, Item("NS"), null, null, 1, ""));
        var (target, merged) = Db(db => OrderService.Move(db, me, o1, 6));
        Assert.True(merged); Assert.Equal(o2, target);
        var v = Db(db => OrderService.View(db, o2));
        Assert.Equal(90000, v.Totals.Subtotal); Assert.Equal(3, v.Order.Guests);
        var cfd = v.Items.First(i => i.Name == "Cà phê đen đá").Id;
        var o3 = Db(db => OrderService.Split(db, me, o2, new() { new(cfd, 1) }, 9));
        Assert.Equal(20000, Db(db => OrderService.View(db, o3)).Totals.Subtotal);
        Assert.Equal(70000, Db(db => OrderService.View(db, o2)).Totals.Subtotal);
    }

    [Fact]
    public void Order_dien_thoai_xac_nhan_va_khach_tu_huy()
    {
        var lan = Pin("1111");
        var token = Db(db => db.Tables.First(t => t.Name == "Bàn 7").Token);
        const string key = "testkey123456";
        var code = Db(db => PhoneService.PlaceOrder(db, token, new() { new(Item("BX"), Size("BX", "Lớn"), null, 2, "ít đá"), new(Item("BMOL"), null, null, 1, null) }, "", "counter", key));
        var mine = Db(db => PhoneService.MyOrders(db, token, key));
        Assert.Equal(100000, mine[0].Order.Total);
        Assert.True(mine[0].CanCancel);
        Assert.Empty(Db(db => PhoneService.MyOrders(db, token, "khac-key-99999")));
        var inbox = Db(OrderService.PhoneInbox);
        var (orderId, _) = Db(db => OrderService.AcceptMobile(db, inbox[0].Order.Id, lan.Name));
        var v = Db(db => OrderService.View(db, orderId));
        Assert.Equal(100000, v.Totals.Subtotal);
        Assert.All(v.Items, i => Assert.Equal(("sent", "qr"), (i.Status, i.Source)));
        Fails(() => Db(db => { PhoneService.CustomerCancel(db, token, code, key, "Đổi ý"); return 0; }));   // đã xác nhận
        var code2 = Db(db => PhoneService.PlaceOrder(db, token, new() { new(Item("HHR"), null, null, 1, null) }, null, "counter", key));
        Db(db => { PhoneService.CustomerCancel(db, token, code2, key, "Gọi nhầm món"); return 0; });
        Assert.Equal("phone", Db(db => db.CancelLogs.Single()).Source);
        var mid = Db(db => db.MobileOrders.First(m => m.Code == code2).Id);
        Fails(() => Db(db => OrderService.AcceptMobile(db, mid, lan.Name)));
        Db(db => { db.MenuItems.First(i => i.Code == "TV").OutOfStock = true; return db.SaveChanges(); });
        Fails(() => Db(db => PhoneService.PlaceOrder(db, token, new() { new(Item("TV"), null, null, 1, null) }, null, "counter", key)));
    }

    [Fact]
    public void Dat_ban()
    {
        var when = DateTime.Today.AddDays(1);
        Fails(() => Db(db => BookingService.CustomerBook(db, when.ToString("yyyy-MM-dd"), "18:30", 4, "Hoa", "123", null)));
        var r = Db(db => BookingService.CustomerBook(db, when.ToString("yyyy-MM-dd"), "18:30", 8, "Chị Hoa", "0909 123 456", "Sinh nhật"));
        Assert.Equal("pending", Db(db => BookingService.Lookup(db, r.Code, "0909123456")).Status);
        Fails(() => Db(db => BookingService.Lookup(db, r.Code, "0000000000")));
        var lan = Pin("1111");
        Db(db => { BookingService.SetTables(db, lan, r.Id, new() { 8, 9 }, 200000); return 0; });
        var msg = Db(db => BookingService.SetStatus(db, lan, r.Id, "confirmed"));
        Assert.Contains(r.Code, msg); Assert.Contains("Bàn 8 + Bàn 9", msg);
        var other = Db(db => BookingService.Save(db, lan, null, when.AddHours(19), 2, "Anh B", "0911111111", null, null, new(), null));
        Assert.True(Db(db => BookingService.TablesFor(db, other.Id)).First(t => t.Id == 8).Taken);
        var soon = DateTime.Now.AddHours(1);
        var r3 = Db(db => BookingService.Save(db, lan, null, new DateTime(soon.Year, soon.Month, soon.Day, soon.Hour, soon.Minute, 0), 2, "Khách C", "0922222222", null, null, new() { 3 }, null));
        Assert.Equal("res", Db(OrderService.Map).Tables.First(t => t.Table.Id == 3).Status);
        var oid = Db(db => BookingService.Arrive(db, lan, r3.Id));
        var v = Db(db => OrderService.View(db, oid));
        Assert.Equal((3, 2), (v.Order.TableId!.Value, v.Order.Guests));
        Db(db => { BookingService.CustomerCancel(db, r.Code, "0909123456"); return 0; });
        Assert.Equal("cancelled", Db(db => db.Reservations.Find(r.Id)!.Status));
    }

    [Fact]
    public void Kho_kiem_kho_san_luong_va_loi_nhuan()
    {
        var me = Pin("1234");
        var cf = Db(db => db.Ingredients.First(i => i.Name == "Cà phê bột"));
        Db(db => InventoryService.SaveReceipt(db, me, null, cf.SupplierId, new() { new(cf.Id, 2, 260000) }, 520000, null, false));
        Assert.Equal(cf.Stock + 2, Stock("Cà phê bột"), 6);
        Assert.Equal(260000, Db(db => db.Ingredients.Find(cf.Id)!.LastPrice));
        var o = Db(db => OrderService.OpenForTable(db, 4, 5, me.Name)).Id;
        Db(db => OrderService.AddItem(db, me, o, Item("CFD"), Size("CFD", "Nhỏ"), null, 10, ""));
        Assert.Equal(200000, Db(db => OrderService.Pay(db, me, o, "transfer", 0)).Order.Total);
        var book = Stock("Cà phê bột");
        Db(db => InventoryService.Stocktake(db, me, new() { (cf.Id, Math.Round(book - 0.01, 3)) }, "cuối ngày"));
        var u = Db(db => Reports.Usage(db, DateTime.Today));
        var row = u.Rows.First(x => x.Name == "Cà phê bột");
        Assert.Equal(0.2, row.Theory, 4); Assert.Equal(0.21, row.Actual, 4); Assert.True(row.Over);
        Assert.Equal(10, u.Sold[0].Qty);

        Db(db => ExpenseService.Save(db, me, null, new Expense { Kind = "extra", Name = "Sửa máy xay", Group = "Sửa chữa", Amount = 350000, Date = DateTime.Today }));
        var p = Db(db => Reports.Profit(db, "day", DateTime.Today));
        Assert.Equal(200000, p.Revenue);
        Assert.Equal(-70300, p.Lines.First(l => l.Label.Contains("Giá vốn")).Value);   // 1 ly = 5.200 + 330 + 300 + 1.200
        Assert.Equal(-2600, p.Lines.First(l => l.Label.Contains("Hao hụt")).Value);
        var days = DateTime.DaysInMonth(DateTime.Today.Year, DateTime.Today.Month);
        long fixedDay = new long[] { 30000000, 5200000, 900000, 1700000, 1550000 }.Sum(x => (long)Math.Round(x / (double)days));
        Assert.InRange(p.Net, 200000 - 70300 - 2600 - 350000 - fixedDay - 3, 200000 - 70300 - 2600 - 350000 - fixedDay + 3);
        Assert.Equal(6, Db(db => Reports.Profit(db, "month", DateTime.Today)).History.Count);
        var rev = Db(db => Reports.Revenue(db, DateTime.Today, DateTime.Today));
        Assert.Equal(200000, rev.ByPay.First(x => x.Label == "Chuyển khoản QR").Revenue);
    }

    [Fact]
    public void Du_tru_theo_cung_thu()
    {
        var me = Pin("1234");
        var target = DateTime.Today.AddDays(1);
        Db(db =>
        {
            var csn = db.MenuItems.First(i => i.Code == "CSN");
            foreach (var w in new[] { 7, 14 })
            {
                var day = target.AddDays(-w).AddHours(12);
                var o = new Order { Code = "T" + w, Status = "paid", OpenedAt = day, ClosedAt = day, Total = 2000000, Guests = 40 };
                db.Orders.Add(o); db.SaveChanges();
                db.OrderItems.Add(new OrderItem { OrderId = o.Id, MenuItemId = csn.Id, Name = csn.Name, UnitPrice = 50000, Qty = 40, Status = "sent" });
            }
            return db.SaveChanges();
        });
        var f = Db(db => Reports.Forecast(db, target, 10));
        Assert.Equal(2, f.Weeks);
        Assert.Equal(44, f.Items[0].Forecast);
        var suon = f.Rows.First(r => r.Name == "Sườn cốt lết");
        Assert.Equal(7.92, suon.Need, 3); Assert.Equal(0, suon.Buy);
        Db(db => BookingService.Save(db, me, null, target.AddHours(18), 20, "Đoàn", "0900000000", null, null, new(), null));
        suon = Db(db => Reports.Forecast(db, target, 10)).Rows.First(r => r.Name == "Sườn cốt lết");
        Assert.True(suon.Need > 8 && suon.Buy > 0);
        Assert.Equal(0, suon.Buy % 0.5, 6);
        Assert.NotEmpty(Db(db => InventoryService.ForecastToReceipts(db, me, target, 10)));
        Assert.All(Db(db => db.Receipts.ToList()), r => Assert.Equal("draft", r.Status));
        Assert.Contains(Db(db => PrintDocs.ShoppingList(db, target, 10)).Lines, l => l.Left.Contains("Sườn cốt lết"));
    }

    [Fact]
    public void Nhan_vien_PIN_cham_cong_va_luong()
    {
        var me = Pin("1234");
        Fails(() => Db(db => StaffService.Save(db, me, null, "A", "", "Phục vụ", 1, 20000, true, "1111")));   // trùng PIN
        var id = Db(db => StaffService.Save(db, me, null, "Bùi Ngọc Ánh", "", "Thu ngân", 3, 30000, true, "5555"));
        Assert.Contains("vào ca", Db(db => StaffService.Clock(db, "5555", true)));
        Fails(() => Db(db => StaffService.Clock(db, "5555", true)));
        var y = DateTime.Today.AddDays(-1);
        Db(db => { StaffService.SaveTime(db, me, null, id, y.AddHours(8), y.AddHours(16)); return 0; });
        var row = Db(db => Reports.Payroll(db, y)).Rows.First(r => r.Id == id);
        Assert.True(row.Hours >= 8 && row.Amount >= 240000);
        Fails(() => Db(db => StaffService.Save(db, me, me.Id, "Chủ quán", "", "Chủ quán", 1, 0, true, null)));   // không tự bỏ quyền quản trị
    }

    [Fact]
    public void VietQR_Excel_sao_luu_va_nang_cap_du_lieu()
    {
        Assert.Equal(0x29B1, Qr.Crc16("123456789"));   // CRC-16/CCITT-FALSE chuẩn
        var p = Qr.VietQrPayload("970436", "0123456789", 186000, "HD-0001 Bàn 1");
        Assert.StartsWith("000201010212", p);
        Assert.Contains("0010A000000727", p);
        Assert.Contains("5406186000", p);
        Assert.Contains("HD-0001 Ban 1", p);
        Assert.Equal(Qr.Crc16(p[..^4]).ToString("X4"), p[^4..]);

        var me = Pin("1234");
        var ms = new MemoryStream();
        Db(db => { MenuService.ExportExcel(db, ms); return 0; });
        ms.Position = 0;
        var imp = Db(db => MenuService.ImportExcel(db, me, ms));
        Assert.Equal((0, 20), (imp.Added, imp.Updated));   // nhập lại file vừa xuất: cập nhật, không nhân đôi
        var x = Path.Combine(Dir, "t.xlsx");
        ExcelExport.Save(x, "Thử", new ExcelExport.Sheet("S1", new[] { "A", "B" }, new[] { new object?[] { "x", 1.5 } }));
        Assert.True(new FileInfo(x).Length > 1000);
        Assert.True(File.Exists(Store.RunBackup()));
        Assert.Equal(30, Db(db => PrintDocs.TableQrCards(db)).Count);

        // file dữ liệu cũ thiếu cột mới → tự thêm cột khi mở
        Db(db => { db.Database.ExecuteSqlRaw("ALTER TABLE Settings DROP COLUMN PrinterBar"); return 0; });
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Store.Init(Dir);
        Assert.Equal("", Db(db => db.GetSettings()).PrinterBar);
    }
}

/// <summary>Máy chủ nhỏ cho điện thoại khách (trang web gọi món / đặt bàn).</summary>
public class PhoneServerTests : TestBase
{
    [Fact]
    public async Task Trang_dien_thoai_goi_mon_va_dat_ban()
    {
        int port = 5600 + Random.Shared.Next(300);
        var app = PhoneServer.Build(port, listenAll: false);
        await app.StartAsync();
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
            var token = Db(db => db.Tables.First(t => t.Name == "Bàn 2").Token);
            Assert.Contains("m.js", await http.GetStringAsync($"/m/{token}"));
            Assert.Contains("booking.js", await http.GetStringAsync("/dat-ban"));
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/m/m.js")).StatusCode);
            var menu = JsonDocument.Parse(await http.GetStringAsync($"/api/m/{token}")).RootElement;
            Assert.Equal("Bàn 2", menu.GetProperty("tableName").GetString());
            var bad = await http.GetAsync("/api/m/khongco");
            Assert.Equal(HttpStatusCode.NotFound, bad.StatusCode);
            var r = await http.PostAsJsonAsync($"/api/m/{token}/orders", new { items = new[] { new { menuItemId = Item("NS"), qty = 2 } }, payPref = "counter", clientKey = "abcdefgh1234" });
            r.EnsureSuccessStatusCode();
            var mine = JsonDocument.Parse(await http.GetStringAsync($"/api/m/{token}/orders?key=abcdefgh1234")).RootElement;
            Assert.Equal(20000, mine[0].GetProperty("total").GetInt64());
            Assert.True(mine[0].GetProperty("canCancel").GetBoolean());
            await http.PostAsJsonAsync($"/api/m/{token}/call", new { note = "Gọi thanh toán" });
            Assert.Contains(PhoneServer.Bell.All(), c => c.TableName == "Bàn 2");
            var info = JsonDocument.Parse(await http.GetStringAsync($"/api/booking/info?date={DateTime.Today.AddDays(1):yyyy-MM-dd}")).RootElement;
            Assert.True(info.GetProperty("slots").GetArrayLength() > 5);
            var b = await http.PostAsJsonAsync("/api/booking", new { date = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd"), time = "18:30", people = 4, name = "Chị Hoa", phone = "0909123456" });
            b.EnsureSuccessStatusCode();
            var bad2 = await http.PostAsJsonAsync("/api/booking", new { date = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd"), time = "18:30", people = 4, name = "H", phone = "1" });
            Assert.Equal(HttpStatusCode.BadRequest, bad2.StatusCode);
            Assert.Contains("họ tên", JsonDocument.Parse(await bad2.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString());
        }
        finally { await app.StopAsync(); await app.DisposeAsync(); }
    }
}
