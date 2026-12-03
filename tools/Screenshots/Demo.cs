using QuanLyQuan.Data;
using QuanLyQuan.Services;

/// <summary>Tạo dữ liệu bán hàng mẫu ~3 tuần để các báo cáo có số.</summary>
static class Demo
{
    public static void Make(Staff me)
    {
        var rnd = new Random(7);
        using var db = Store.Open();
        var items = db.MenuItems.Where(i => i.Active && !i.OutOfStock).ToList();
        var tables = db.Tables.Select(t => t.Id).ToList();
        var lan = db.Staff.First(s => s.Name == "Nguyễn Thị Lan");
        // nhập kho đầu kỳ
        var ings = db.Ingredients.ToList();
        InventoryService.SaveReceipt(db, me, null, db.Suppliers.First().Id, ings.Select(i => new ReceiptLineEdit(i.Id, i.MinStock * 6 + i.PackSize * 3, i.LastPrice)).ToList(), 0, "Nhập đầu kỳ", false);
        for (int d = 20; d >= 0; d--)
        {
            var day = DateTime.Today.AddDays(-d);
            int n = d == 0 ? 10 : 14 + rnd.Next(10);
            for (int k = 0; k < n; k++)
            {
                var o = OrderService.OpenForTable(db, rnd.Next(4) == 0 ? null : tables[rnd.Next(tables.Count)], 1 + rnd.Next(5), me.Name);
                if (o.Status != "open") continue;
                for (int j = 0; j < 1 + rnd.Next(4); j++)
                {
                    var it = items[rnd.Next(items.Count)];
                    OrderService.AddItem(db, me, o.Id, it.Id, null, null, 1 + rnd.Next(2), "");
                }
                if (rnd.Next(5) == 0) OrderService.Discount(db, me, o.Id, true, 0, 0, null);
                OrderService.Pay(db, me, o.Id, new[] { "cash", "cash", "transfer", "card" }[rnd.Next(4)], 0);
                var when = day.AddHours(7 + rnd.Next(14)).AddMinutes(rnd.Next(60));
                if (when > DateTime.Now) when = DateTime.Now.AddMinutes(-rnd.Next(30));
                db.Database.ExecuteSqlRawSafe(o.Id, when);
            }
            db.TimeEntries.Add(new TimeEntry { StaffId = lan.Id, In = day.AddHours(6), Out = d == 0 ? null : day.AddHours(14) });
            db.SaveChanges();
        }
        db.Database.ExecuteSqlRawSafeMoves();
        // bàn đang có khách + món chưa gửi
        var open = OrderService.OpenForTable(db, tables[0], 3, me.Name);
        var cfsd = items.First(i => i.Code == "CFSD").Id;
        OrderService.AddItem(db, me, open.Id, cfsd, db.Sizes.First(s => s.MenuItemId == cfsd && s.Name == "Lớn").Id, null, 2, "ít đá");
        OrderService.AddItem(db, me, open.Id, items.First(i => i.Code == "CSN").Id, null, null, 1, "");
        OrderService.Send(db, me, open.Id);
        OrderService.AddItem(db, me, open.Id, items.First(i => i.Code == "NS").Id, null, null, 2, "");
        var o2 = OrderService.OpenForTable(db, tables[4], 2, me.Name);
        OrderService.AddItem(db, me, o2.Id, items.First(i => i.Code == "TDCS").Id, null, null, 2, "");
        OrderService.RequestBill(db, me, o2.Id);
        // order điện thoại chờ xác nhận
        var t7 = db.Tables.First(t => t.Name == "Bàn 7");
        PhoneService.PlaceOrder(db, t7.Token, new() { new PhoneLine(items.First(i => i.Code == "BX").Id, null, null, 2, "ít đá"), new PhoneLine(items.First(i => i.Code == "BMOL").Id, null, null, 1, "") }, "", "transfer", "demo-key-123456");
        // đặt bàn
        var t8 = db.Tables.First(t => t.Name == "Bàn 8"); var t9 = db.Tables.First(t => t.Name == "Bàn 9");
        BookingService.Save(db, me, null, DateTime.Now.AddHours(1), 10, "Công ty ABC", "0909000111", "Họp, cần ổ cắm", "Điện thoại", new() { t8.Id, t9.Id }, 200000);
        var r = BookingService.CustomerBook(db, DateTime.Today.AddDays(1).ToString("yyyy-MM-dd"), "18:30", 8, "Chị Hoa", "0909123456", "Sinh nhật");
        // chi phí phát sinh
        ExpenseService.Save(db, me, null, new Expense { Kind = "extra", Name = "Sửa máy xay", Group = "Sửa chữa", Amount = 350000, Date = DateTime.Today, Source = "Tiền mặt quầy" });
    }

    static void ExecuteSqlRawSafe(this Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade dbf, int orderId, DateTime when)
    {
        Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.ExecuteSqlRaw(dbf, "UPDATE Orders SET OpenedAt = {0}, ClosedAt = {1} WHERE Id = {2}", when.AddMinutes(-40), when, orderId);
    }

    /// <summary>Cho biến động kho "bán" về đúng ngày của hoá đơn.</summary>
    static void ExecuteSqlRawSafeMoves(this Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade dbf)
    {
        Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.ExecuteSqlRaw(dbf, "UPDATE StockMoves SET Time = (SELECT ClosedAt FROM Orders WHERE Orders.Code = StockMoves.Ref) WHERE Type = 'sale' AND EXISTS (SELECT 1 FROM Orders WHERE Orders.Code = StockMoves.Ref)");
    }
}
