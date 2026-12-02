using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuanLyQuan.Data;
using QuanLyQuan.Services;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace QuanLyQuan.Tests;

public class App : IDisposable
{
    public readonly WebApplicationFactory<Program> Factory;
    public readonly string Dir;
    public App()
    {
        Dir = Path.Combine(Path.GetTempPath(), "qlq-test-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("QLQ_DATA", Dir);
        Environment.SetEnvironmentVariable("QLQ_NO_BROWSER", "1");
        Factory = new WebApplicationFactory<Program>();
        _ = Factory.Server; // khởi động
    }
    public HttpClient Client() => Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
    public async Task<HttpClient> Login(string pin)
    {
        var c = Client();
        var r = await c.PostAsJsonAsync("/api/login", new { pin });
        r.EnsureSuccessStatusCode();
        return c;
    }
    public T Db<T>(Func<AppDb, T> f)
    {
        using var s = Factory.Services.CreateScope();
        return f(s.ServiceProvider.GetRequiredService<AppDb>());
    }
    public void Dispose()
    {
        Factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(Dir, true); } catch { }
    }
}

public static class J
{
    public static async Task<JsonElement> Json(this HttpResponseMessage r)
    {
        var txt = await r.Content.ReadAsStringAsync();
        if (!r.IsSuccessStatusCode) throw new Exception($"HTTP {(int)r.StatusCode}: {txt}");
        return JsonDocument.Parse(txt).RootElement;
    }
    public static async Task<JsonElement> Post(this HttpClient c, string url, object body) => await (await c.PostAsJsonAsync(url, body)).Json();
    public static async Task<JsonElement> Get(this HttpClient c, string url) => await (await c.GetAsync(url)).Json();
    public static async Task<string> Error(this HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString()!;
}

public class ApiTests
{
    static int ItemId(App a, string code) => a.Db(db => db.MenuItems.First(i => i.Code == code).Id);
    static int SizeId(App a, string code, string size) => a.Db(db => { var id = db.MenuItems.First(i => i.Code == code).Id; return db.Sizes.First(s => s.MenuItemId == id && s.Name == size).Id; });
    static double Stock(App a, string name) => a.Db(db => db.Ingredients.First(i => i.Name == name).Stock);

    [Fact]
    public async Task Login_and_permissions()
    {
        using var a = new App();
        var anon = a.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/tables/map")).StatusCode);
        var bad = await anon.PostAsJsonAsync("/api/login", new { pin = "0000" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var waiter = await a.Login("3333");
        Assert.Equal(HttpStatusCode.OK, (await waiter.GetAsync("/api/tables/map")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.PutAsJsonAsync("/api/settings", new ShopSettings { ShopName = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.GetAsync("/api/reports/profit")).StatusCode);
        // phục vụ không thanh toán được
        var o = await waiter.Post("/api/orders/open", new { tableId = 1, guests = 2 });
        await waiter.Post($"/api/orders/{o.GetProperty("id").GetInt32()}/items", new { menuItemId = ItemId(a, "NS"), qty = 1 });
        var pay = await waiter.PostAsJsonAsync($"/api/orders/{o.GetProperty("id").GetInt32()}/pay", new { method = "cash", cashGiven = 0 });
        Assert.Equal(HttpStatusCode.Forbidden, pay.StatusCode);
    }

    [Fact]
    public async Task Order_totals_discount_rounding_payment_and_stock()
    {
        using var a = new App();
        var c = await a.Login("1234");
        var coffee0 = Stock(a, "Cà phê bột"); var milk0 = Stock(a, "Sữa đặc"); var suon0 = Stock(a, "Sườn cốt lết");
        var o = await c.Post("/api/orders/open", new { tableId = 1, guests = 3 });
        int id = o.GetProperty("id").GetInt32();
        // 2 cà phê sữa đá size Lớn (25.000 + 6.000) + thêm shot (10.000) = 41.000 × 2
        var shot = a.Db(db => db.Options.First(x => x.MenuItemId == db.MenuItems.First(i => i.Code == "CFSD").Id && x.Name == "Thêm shot").Id);
        await c.Post($"/api/orders/{id}/items", new { menuItemId = ItemId(a, "CFSD"), sizeId = SizeId(a, "CFSD", "Lớn"), optionIds = new[] { shot }, qty = 2 });
        // gọi lại đúng món đó → gộp dòng
        var r = await c.Post($"/api/orders/{id}/items", new { menuItemId = ItemId(a, "CFSD"), sizeId = SizeId(a, "CFSD", "Lớn"), optionIds = new[] { shot }, qty = 1 });
        Assert.Single(r.GetProperty("items").EnumerateArray());
        r = await c.Post($"/api/orders/{id}/items", new { menuItemId = ItemId(a, "CSN"), qty = 1 });
        Assert.Equal(3 * 41000 + 50000, r.GetProperty("subtotal").GetInt64());

        // VAT 8%, phí dịch vụ 5%, làm tròn 1.000
        var st = await c.Get("/api/settings");
        var s = JsonSerializer.Deserialize<ShopSettings>(st.GetProperty("settings").GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        s.VatPct = 8; s.ServicePct = 5; s.RoundTo = 1000;
        (await c.PutAsJsonAsync("/api/settings", s)).EnsureSuccessStatusCode();
        r = await c.Post($"/api/orders/{id}/discount", new { member = true, pct = 0, amount = 0 });
        // 173.000 − 5% = 164.350; phí 5% = 8.218 (làm tròn) ; VAT 8% của 172.568 = 13.805 ; = 186.373 → 186.000
        Assert.Equal(173000, r.GetProperty("subtotal").GetInt64());
        Assert.Equal(8650, r.GetProperty("discount").GetInt64());
        Assert.Equal(8218, r.GetProperty("serviceFee").GetInt64());
        Assert.Equal(13805, r.GetProperty("vat").GetInt64());
        Assert.Equal(186000, r.GetProperty("total").GetInt64());

        var bad = await c.PostAsJsonAsync($"/api/orders/{id}/pay", new { method = "cash", cashGiven = 100000 });
        Assert.Equal("Tiền khách đưa chưa đủ", await bad.Error());
        var p = await c.Post($"/api/orders/{id}/pay", new { method = "cash", cashGiven = 200000 });
        Assert.Equal(14000, p.GetProperty("change").GetInt64());

        // trừ kho: 3 ly size Lớn = 3 × (20+5) g cà phê, 3 × (30+10) ml sữa ; 1 cơm sườn = 180 g sườn
        Assert.Equal(coffee0 - 0.075, Stock(a, "Cà phê bột"), 6);
        Assert.Equal(milk0 - 0.120, Stock(a, "Sữa đặc"), 6);
        Assert.Equal(suon0 - 0.180, Stock(a, "Sườn cốt lết"), 6);
        // giá vốn chốt lúc thanh toán: ly lớn = 25g×250 + 40ml×60 + 200g×1,5 + 1 ly×1.200 = 6.250+2.400+300+1.200 = 10.150
        var cost = a.Db(db => db.Orders.First(x => x.Id == id).Cost);
        Assert.Equal(3 * 10150 + (25200 + 2160), cost);

        // đã thanh toán thì không sửa được
        var again = await c.PostAsJsonAsync($"/api/orders/{id}/items", new { menuItemId = ItemId(a, "NS"), qty = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        // in hoá đơn
        var html = await c.GetStringAsync($"/print/invoice/{id}");
        Assert.Contains("HOÁ ĐƠN THANH TOÁN", html);
        Assert.Contains("186.000đ", html);
    }

    [Fact]
    public async Task Cancel_sent_item_needs_manager_pin_and_records_waste()
    {
        using var a = new App();
        var cashier = await a.Login("1111"); // Lan – thu ngân, không có quyền huỷ món đã gửi
        var o = await cashier.Post("/api/orders/open", new { tableId = 2, guests = 1 });
        int id = o.GetProperty("id").GetInt32();
        await cashier.Post($"/api/orders/{id}/items", new { menuItemId = ItemId(a, "CSN"), qty = 2 });
        await cashier.Post($"/api/orders/{id}/items", new { menuItemId = ItemId(a, "NS"), qty = 1 });
        var sent = await cashier.Post($"/api/orders/{id}/send", new { });
        Assert.Contains("/print/kitchen/", sent.GetProperty("printUrl").GetString());
        var items = sent.GetProperty("order").GetProperty("items").EnumerateArray().ToList();
        int csn = items.First(i => i.GetProperty("name").GetString() == "Cơm sườn nướng").GetProperty("id").GetInt32();

        // giảm số lượng món đã gửi bằng nút − bị chặn
        var minus = await cashier.PutAsJsonAsync($"/api/orders/{id}/items/{csn}", new { qty = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, minus.StatusCode);
        // thiếu lý do
        var noReason = await cashier.PostAsJsonAsync($"/api/orders/{id}/cancel", new { lines = new[] { new { itemId = csn, qty = 1 } }, all = false, reason = "" });
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        // thiếu PIN quản lý
        var noPin = await cashier.PostAsJsonAsync($"/api/orders/{id}/cancel", new { lines = new[] { new { itemId = csn, qty = 1 } }, all = false, reason = "Khách đổi ý" });
        Assert.Equal(HttpStatusCode.Forbidden, noPin.StatusCode);
        // PIN của phục vụ cũng không đủ quyền
        var waiterPin = await cashier.PostAsJsonAsync($"/api/orders/{id}/cancel", new { lines = new[] { new { itemId = csn, qty = 1 } }, all = false, reason = "Khách đổi ý", approverPin = "3333" });
        Assert.Equal(HttpStatusCode.Forbidden, waiterPin.StatusCode);
        var suon0 = Stock(a, "Sườn cốt lết");
        var ok = await cashier.Post($"/api/orders/{id}/cancel", new { lines = new[] { new { itemId = csn, qty = 1 } }, all = false, reason = "Khách đổi ý", approverPin = "2222" });
        Assert.NotNull(ok.GetProperty("printUrl").GetString());
        Assert.Equal(60000, ok.GetProperty("order").GetProperty("subtotal").GetInt64()); // còn 1 cơm sườn + 1 nước
        Assert.Equal(suon0 - 0.18, Stock(a, "Sườn cốt lết"), 6); // món đã làm → hao hụt
        var log = a.Db(db => db.CancelLogs.Single());
        Assert.Equal("Nguyễn Thị Lan", log.ByName);
        Assert.Equal("Trần Văn Minh", log.Approver);
        Assert.True(log.WasSent);
        Assert.Equal(50000, log.Amount);

        // huỷ cả hoá đơn
        var all = await cashier.Post($"/api/orders/{id}/cancel", new { all = true, reason = "Khách bỏ về", approverPin = "2222" });
        Assert.True(all.GetProperty("closed").GetBoolean());
        Assert.Equal("cancelled", a.Db(db => db.Orders.First(x => x.Id == id).Status));
        // bàn trống lại
        var map = await cashier.Get("/api/tables/map");
        Assert.Equal("free", map.GetProperty("tables").EnumerateArray().First(t => t.GetProperty("id").GetInt32() == 2).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Phone_order_accept_and_customer_cancel_rules()
    {
        using var a = new App();
        var pos = await a.Login("1111");
        var token = a.Db(db => db.Tables.First(t => t.Name == "Bàn 7").Token);
        var phone = a.Client();
        var menu = await phone.Get($"/api/m/{token}");
        Assert.Equal("Bàn 7", menu.GetProperty("tableName").GetString());
        var key = "testkey123456";
        var bx = SizeId(a, "BX", "Lớn");
        var r = await phone.Post($"/api/m/{token}/orders", new { items = new object[] { new { menuItemId = ItemId(a, "BX"), sizeId = bx, qty = 2, note = "ít đá" }, new { menuItemId = ItemId(a, "BMOL"), qty = 1 } }, note = "", payPref = "counter", clientKey = key });
        var code = r.GetProperty("code").GetString();
        var mine = await phone.Get($"/api/m/{token}/orders?key={key}");
        Assert.Equal((29000 + 6000) * 2 + 30000, mine[0].GetProperty("total").GetInt64());
        Assert.True(mine[0].GetProperty("canCancel").GetBoolean());
        // khách khác không xem / huỷ được đơn này
        Assert.Empty((await phone.Get($"/api/m/{token}/orders?key=otherkey9999")).EnumerateArray());

        var inbox = await pos.Get("/api/phone-orders");
        var mo = inbox.GetProperty("orders")[0];
        Assert.Equal("pending", mo.GetProperty("status").GetString());
        var acc = await pos.Post($"/api/phone-orders/{mo.GetProperty("id").GetInt32()}/accept", new { });
        var order = await pos.Get($"/api/orders/{acc.GetProperty("orderId").GetInt32()}");
        Assert.Equal(100000, order.GetProperty("subtotal").GetInt64());
        Assert.All(order.GetProperty("items").EnumerateArray(), i => { Assert.Equal("sent", i.GetProperty("status").GetString()); Assert.Equal("qr", i.GetProperty("source").GetString()); });

        // đã xác nhận → khách không tự huỷ được
        var late = await phone.PostAsJsonAsync($"/api/m/{token}/orders/{code}/cancel", new { key, reason = "Đổi ý" });
        Assert.Equal(HttpStatusCode.BadRequest, late.StatusCode);
        // đơn mới, huỷ khi chưa xác nhận
        var r2 = await phone.Post($"/api/m/{token}/orders", new { items = new object[] { new { menuItemId = ItemId(a, "HHR"), qty = 1 } }, payPref = "counter", clientKey = key });
        await phone.Post($"/api/m/{token}/orders/{r2.GetProperty("code").GetString()}/cancel", new { key, reason = "Gọi nhầm món" });
        var log = a.Db(db => db.CancelLogs.Single());
        Assert.Equal("phone", log.Source);
        // xác nhận đơn đã huỷ → lỗi
        var mid = a.Db(db => db.MobileOrders.First(m => m.Code == r2.GetProperty("code").GetString()).Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await pos.PostAsJsonAsync($"/api/phone-orders/{mid}/accept", new { })).StatusCode);
        // món tạm hết không gọi được
        a.Db(db => { db.MenuItems.First(i => i.Code == "TV").OutOfStock = true; return db.SaveChanges(); });
        var oos = await phone.PostAsJsonAsync($"/api/m/{token}/orders", new { items = new object[] { new { menuItemId = ItemId(a, "TV"), qty = 1 } }, payPref = "counter", clientKey = key });
        Assert.Equal(HttpStatusCode.BadRequest, oos.StatusCode);
        // gọi nhân viên
        await phone.Post($"/api/m/{token}/call", new { note = "Gọi thanh toán" });
        Assert.Single((await pos.Get("/api/phone-orders")).GetProperty("calls").EnumerateArray());
    }

    [Fact]
    public async Task Move_merge_and_split()
    {
        using var a = new App();
        var c = await a.Login("1234");
        var o1 = (await c.Post("/api/orders/open", new { tableId = 1, guests = 2 })).GetProperty("id").GetInt32();
        await c.Post($"/api/orders/{o1}/items", new { menuItemId = ItemId(a, "CFD"), sizeId = SizeId(a, "CFD", "Nhỏ"), qty = 4 });
        // chuyển sang bàn 5 (trống)
        var mv = await c.Post($"/api/orders/{o1}/move", new { tableId = 5 });
        Assert.False(mv.GetProperty("merged").GetBoolean());
        // bàn 6 có khách → gộp
        var o2 = (await c.Post("/api/orders/open", new { tableId = 6, guests = 1 })).GetProperty("id").GetInt32();
        await c.Post($"/api/orders/{o2}/items", new { menuItemId = ItemId(a, "NS"), qty = 1 });
        var mg = await c.Post($"/api/orders/{o1}/move", new { tableId = 6 });
        Assert.True(mg.GetProperty("merged").GetBoolean());
        var merged = await c.Get($"/api/orders/{o2}");
        Assert.Equal(4 * 20000 + 10000, merged.GetProperty("subtotal").GetInt64());
        Assert.Equal(3, merged.GetProperty("guests").GetInt32());
        // tách 1 ly sang bàn 9
        var cfd = merged.GetProperty("items").EnumerateArray().First(i => i.GetProperty("name").GetString() == "Cà phê đen đá").GetProperty("id").GetInt32();
        var sp = await c.Post($"/api/orders/{o2}/split", new { lines = new[] { new { itemId = cfd, qty = 1 } }, tableId = 9 });
        var o3 = await c.Get($"/api/orders/{sp.GetProperty("orderId").GetInt32()}");
        Assert.Equal(20000, o3.GetProperty("subtotal").GetInt64());
        Assert.Equal(70000, (await c.Get($"/api/orders/{o2}")).GetProperty("subtotal").GetInt64());
    }

    [Fact]
    public async Task Reservation_flow()
    {
        using var a = new App();
        var pub = a.Client();
        var when = DateTime.Now.AddDays(1).Date.AddHours(18).AddMinutes(30);
        var bad = await pub.PostAsJsonAsync("/api/booking", new { date = when.ToString("yyyy-MM-dd"), time = "18:30", people = 4, name = "Hoa", phone = "123" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var b = await pub.Post("/api/booking", new { date = when.ToString("yyyy-MM-dd"), time = "18:30", people = 8, name = "Chị Hoa", phone = "0909 123 456", note = "Sinh nhật" });
        var code = b.GetProperty("code").GetString();
        Assert.Equal("pending", (await pub.Get($"/api/booking/{code}?phone=0909123456")).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await pub.GetAsync($"/api/booking/{code}?phone=0000000000")).StatusCode);

        var c = await a.Login("1111");
        var list = await c.Get($"/api/reservations?date={when:yyyy-MM-dd}");
        var rid = list.GetProperty("list")[0].GetProperty("id").GetInt32();
        Assert.Equal(1, list.GetProperty("pendingAll").GetInt32());
        (await c.PutAsJsonAsync($"/api/reservations/{rid}", new { tableIds = new[] { 8, 9 }, deposit = 200000 })).EnsureSuccessStatusCode();
        var conf = await c.Post($"/api/reservations/{rid}/status", new { status = "confirmed" });
        Assert.Contains(code!, conf.GetProperty("message").GetString());
        Assert.Contains("Bàn 8 + Bàn 9", conf.GetProperty("message").GetString());
        // bàn 8, 9 bị khoá cho lượt đặt khác cùng giờ
        var other = await c.Post("/api/reservations", new { date = when.ToString("yyyy-MM-dd"), time = "19:00", people = 2, name = "Anh B", phone = "0911111111" });
        var tb = await c.Get($"/api/reservations/{other.GetProperty("id").GetInt32()}/tables");
        Assert.True(tb.EnumerateArray().First(t => t.GetProperty("id").GetInt32() == 8).GetProperty("taken").GetBoolean());

        // đặt cho 1 giờ tới → sơ đồ hiện "Đặt trước"
        var soon = DateTime.Now.AddHours(1);
        var r3 = await c.Post("/api/reservations", new { date = soon.ToString("yyyy-MM-dd"), time = soon.ToString("HH:mm"), people = 2, name = "Khách C", phone = "0922222222", tableIds = new[] { 3 } });
        var map = await c.Get("/api/tables/map");
        Assert.Equal("res", map.GetProperty("tables").EnumerateArray().First(t => t.GetProperty("id").GetInt32() == 3).GetProperty("status").GetString());
        var arr = await c.Post($"/api/reservations/{r3.GetProperty("id").GetInt32()}/arrive", new { });
        var ord = await c.Get($"/api/orders/{arr.GetProperty("orderId").GetInt32()}");
        Assert.Equal(3, ord.GetProperty("tableId").GetInt32());
        Assert.Equal(2, ord.GetProperty("guests").GetInt32());
        // khách tự huỷ lượt đặt
        await pub.Post($"/api/booking/{code}/cancel", new { phone = "0909123456" });
        Assert.Equal("cancelled", a.Db(db => db.Reservations.First(x => x.Code == code).Status));
    }

    [Fact]
    public async Task Inventory_receipt_stocktake_usage_and_profit()
    {
        using var a = new App();
        var c = await a.Login("1234");
        var cf = a.Db(db => db.Ingredients.First(i => i.Name == "Cà phê bột"));
        // nhập 2 kg giá mới 260.000
        await c.Post("/api/inv/receipts", new { supplierId = cf.SupplierId, lines = new[] { new { ingredientId = cf.Id, qty = 2.0, unitPrice = 260000L } }, paid = 520000, draft = false });
        Assert.Equal(cf.Stock + 2, Stock(a, "Cà phê bột"), 6);
        Assert.Equal(260000, a.Db(db => db.Ingredients.First(i => i.Id == cf.Id).LastPrice));
        // bán 10 ly cà phê đen size nhỏ
        var o = (await c.Post("/api/orders/open", new { tableId = 4, guests = 5 })).GetProperty("id").GetInt32();
        await c.Post($"/api/orders/{o}/items", new { menuItemId = ItemId(a, "CFD"), sizeId = SizeId(a, "CFD", "Nhỏ"), qty = 10 });
        var paid = await c.Post($"/api/orders/{o}/pay", new { method = "transfer", cashGiven = 0 });
        Assert.Equal(200000, paid.GetProperty("order").GetProperty("total").GetInt64());
        // kiểm kho: thực tế ít hơn sổ 0,01 kg cà phê → hao hụt
        var book = Stock(a, "Cà phê bột");
        await c.Post("/api/inv/stocktake", new { lines = new[] { new { ingredientId = cf.Id, actual = Math.Round(book - 0.01, 3) } }, note = "cuối ngày" });
        var usage = await c.Get($"/api/inv/usage?date={DateTime.Today:yyyy-MM-dd}");
        var row = usage.GetProperty("rows").EnumerateArray().First(x => x.GetProperty("name").GetString() == "Cà phê bột");
        Assert.Equal(0.2, row.GetProperty("theory").GetDouble(), 4);
        Assert.Equal(0.21, row.GetProperty("actual").GetDouble(), 4);
        Assert.True(row.GetProperty("over").GetBoolean()); // 5% > 3%
        Assert.Equal(10, usage.GetProperty("sold")[0].GetProperty("qty").GetDouble());

        // chi phí phát sinh + lợi nhuận ngày
        await c.Post("/api/expenses", new { kind = "extra", name = "Sửa máy xay", group = "Sửa chữa", amount = 350000, date = DateTime.Today.ToString("yyyy-MM-dd"), source = "Tiền mặt quầy" });
        var p = await c.Get($"/api/reports/profit?mode=day&date={DateTime.Today:yyyy-MM-dd}");
        Assert.Equal(200000, p.GetProperty("revenue").GetInt64());
        // giá vốn 1 ly = 20g×260 + 15g×22 + 200g×1,5 + 1.200 = 5.200+330+300+1.200 = 7.030
        var cogs = p.GetProperty("lines").EnumerateArray().First(l => l.GetProperty("label").GetString()!.Contains("Giá vốn")).GetProperty("value").GetInt64();
        Assert.Equal(-70300, cogs);
        var waste = p.GetProperty("lines").EnumerateArray().First(l => l.GetProperty("label").GetString()!.Contains("Hao hụt")).GetProperty("value").GetInt64();
        Assert.Equal(-2600, waste); // 0,01 kg × 260.000
        var days = DateTime.DaysInMonth(DateTime.Today.Year, DateTime.Today.Month);
        long fixedDay = new long[] { 30000000, 5200000, 900000, 1700000, 1550000 }.Sum(x => (long)Math.Round(x / (double)days));
        var expectNet = 200000 - 70300 - 2600 - 350000 - fixedDay;
        Assert.InRange(p.GetProperty("net").GetInt64(), expectNet - 3, expectNet + 3);
        var month = await c.Get($"/api/reports/profit?mode=month&date={DateTime.Today:yyyy-MM-01}");
        Assert.Equal(6, month.GetProperty("history").GetArrayLength());

        // báo cáo doanh thu
        var rev = await c.Get($"/api/reports/revenue?from={DateTime.Today:yyyy-MM-dd}&to={DateTime.Today:yyyy-MM-dd}");
        Assert.Equal(200000, rev.GetProperty("revenue").GetInt64());
        Assert.Equal(200000, rev.GetProperty("byPay").EnumerateArray().First(x => x.GetProperty("label").GetString() == "Chuyển khoản QR").GetProperty("revenue").GetInt64());
    }

    [Fact]
    public async Task Forecast_uses_same_weekday_history()
    {
        using var a = new App();
        var c = await a.Login("1234");
        var target = DateTime.Today.AddDays(1);
        // lịch sử: 2 tuần trước cùng thứ, mỗi ngày bán 40 cơm sườn
        a.Db(db =>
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
        var f = await c.Get($"/api/inv/forecast?date={target:yyyy-MM-dd}&buffer=10");
        Assert.Equal(2, f.GetProperty("weeks").GetInt32());
        var item = f.GetProperty("items")[0];
        Assert.Equal(44, item.GetProperty("forecast").GetDouble()); // 40 × 1,1
        var suon = f.GetProperty("rows").EnumerateArray().First(r => r.GetProperty("name").GetString() == "Sườn cốt lết");
        Assert.Equal(44 * 0.18, suon.GetProperty("need").GetDouble(), 3); // 7,92 kg
        // tồn 8 kg → đủ ; đặt thêm bàn 20 người → cần nhiều hơn
        Assert.Equal(0, suon.GetProperty("buy").GetDouble());
        await c.Post("/api/reservations", new { date = target.ToString("yyyy-MM-dd"), time = "18:00", people = 20, name = "Đoàn", phone = "0900000000" });
        f = await c.Get($"/api/inv/forecast?date={target:yyyy-MM-dd}&buffer=10");
        suon = f.GetProperty("rows").EnumerateArray().First(r => r.GetProperty("name").GetString() == "Sườn cốt lết");
        Assert.True(suon.GetProperty("need").GetDouble() > 8);
        Assert.True(suon.GetProperty("buy").GetDouble() > 0);
        Assert.Equal(0, suon.GetProperty("buy").GetDouble() % 0.5, 6); // mua theo bội số 0,5 kg
        // tạo phiếu nháp từ dự trù
        var rc = await c.Post($"/api/inv/forecast/to-receipts?date={target:yyyy-MM-dd}&buffer=10", new { });
        Assert.NotEmpty(rc.GetProperty("codes").EnumerateArray());
        Assert.All(a.Db(db => db.Receipts.ToList()), r => Assert.Equal("draft", r.Status));
    }

    [Fact]
    public async Task Staff_pins_clock_and_payroll()
    {
        using var a = new App();
        var c = await a.Login("1234");
        var dup = await c.PostAsJsonAsync("/api/staff", new { name = "A", phone = "", role = "Phục vụ", perms = 1, hourlyWage = 20000, active = true, pin = "1111" });
        Assert.Equal(HttpStatusCode.BadRequest, dup.StatusCode); // trùng PIN
        var s = await c.Post("/api/staff", new { name = "Bùi Ngọc Ánh", phone = "", role = "Thu ngân", perms = 3, hourlyWage = 30000, active = true, pin = "5555" });
        var pub = a.Client();
        Assert.Contains("vào ca", (await pub.Post("/api/clock", new { pin = "5555", action = "in" })).GetProperty("message").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await pub.PostAsJsonAsync("/api/clock", new { pin = "5555", action = "in" })).StatusCode);
        var sid = s.GetProperty("id").GetInt32();
        var day = DateTime.Today;
        await c.Post("/api/timesheet", new { staffId = sid, @in = day.AddDays(-1).AddHours(8).ToString("yyyy-MM-ddTHH:mm"), @out = day.AddDays(-1).AddHours(16).ToString("yyyy-MM-ddTHH:mm") });
        var pr = await c.Get($"/api/payroll?month={day.AddDays(-1):yyyy-MM}");
        var row = pr.GetProperty("rows").EnumerateArray().First(r => r.GetProperty("id").GetInt32() == sid);
        Assert.True(row.GetProperty("hours").GetDouble() >= 8);
        Assert.True(row.GetProperty("amount").GetInt64() >= 240000);
        // không tự khoá chính mình
        var me = await c.PutAsJsonAsync("/api/staff/1", new { name = "Chủ quán", phone = "", role = "Chủ quán", perms = 1, hourlyWage = 0, active = true });
        Assert.Equal(HttpStatusCode.BadRequest, me.StatusCode);
    }

    [Fact]
    public async Task VietQr_payload_and_exports()
    {
        Assert.Equal(0x29B1, Qr.Crc16("123456789")); // CRC-16/CCITT-FALSE chuẩn
        var p = Qr.VietQrPayload("970436", "0123456789", 186000, "HD-0001 Bàn 1");
        Assert.StartsWith("000201010212", p);
        Assert.Contains("0010A000000727", p);
        Assert.Contains("5406186000", p);
        Assert.Contains("HD-0001 Ban 1", p);
        Assert.Equal(Qr.Crc16(p[..^4]).ToString("X4"), p[^4..]);

        using var a = new App();
        var c = await a.Login("1234");
        var x = await c.PostAsJsonAsync("/api/export", new { title = "Thử", sheets = new[] { new { name = "S1", columns = new[] { "A", "B" }, rows = new[] { new object[] { "x", 1.5 } } } } });
        var bytes = await x.Content.ReadAsByteArrayAsync();
        Assert.Equal((byte)'P', bytes[0]); Assert.Equal((byte)'K', bytes[1]);
        var menu = await c.GetAsync("/api/admin/menu/export");
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", menu.Content.Headers.ContentType!.MediaType);
        // nhập lại file thực đơn vừa xuất → cập nhật, không nhân đôi
        var form = new MultipartFormDataContent { { new ByteArrayContent(await menu.Content.ReadAsByteArrayAsync()), "file", "menu.xlsx" } };
        var imp = await (await c.PostAsync("/api/admin/menu/import", form)).Json();
        Assert.Equal(0, imp.GetProperty("added").GetInt32());
        Assert.Equal(20, imp.GetProperty("updated").GetInt32());
        var qr = await c.GetStringAsync("/print/qr-tables");
        Assert.Contains("/m/", qr);
        // trang điện thoại & đặt bàn
        Assert.Contains("m.js", await a.Client().GetStringAsync("/m/abcdef"));
        Assert.Contains("booking.js", await a.Client().GetStringAsync("/dat-ban"));
        var backup = await c.Post("/api/backup", new { });
        Assert.True(File.Exists(backup.GetProperty("file").GetString()));
    }
}
