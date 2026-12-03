namespace QuanLyQuan.Data;

public static class Seed
{
    public static void Run(AppDb db)
    {
        if (db.Settings.Any()) return;

        db.Settings.Add(new ShopSettings
        {
            ShopName = "Quán Cà Phê Mẫu",
            Address = "",
            Phone = "",
            Wifi = "",
        });

        // Khu vực & bàn
        var areas = new (string name, int count, int seats)[] { ("Tầng 1", 12, 4), ("Tầng 2", 10, 4), ("Sân vườn", 8, 4) };
        int areaSort = 0, tableNo = 1;
        foreach (var (name, count, seats) in areas)
        {
            var a = new Area { Name = name, Sort = areaSort++ };
            db.Areas.Add(a); db.SaveChanges();
            for (int i = 0; i < count; i++)
                db.Tables.Add(new DiningTable { AreaId = a.Id, Name = $"Bàn {tableNo++}", Seats = seats, Token = AppDb.NewToken(), Sort = i });
        }

        // Nhân viên (mã PIN có thể đổi trong màn Nhân viên)
        db.Staff.AddRange(
            new Staff { Name = "Chủ quán", Role = "Chủ quán", PinHash = AppDb.HashPin("1234"), Perms = Perm.All, HourlyWage = 0 },
            new Staff { Name = "Trần Văn Minh", Role = "Quản lý", PinHash = AppDb.HashPin("2222"), Perms = Perm.Order | Perm.Pay | Perm.CancelSent | Perm.EditMenu | Perm.ViewReports, HourlyWage = 35000 },
            new Staff { Name = "Nguyễn Thị Lan", Role = "Thu ngân", PinHash = AppDb.HashPin("1111"), Perms = Perm.Order | Perm.Pay, HourlyWage = 25000 },
            new Staff { Name = "Lê Hoàng Phúc", Role = "Phục vụ", PinHash = AppDb.HashPin("3333"), Perms = Perm.Order, HourlyWage = 22000 }
        );

        // Nhà cung cấp
        var supCf = new Supplier { Name = "NCC cà phê & sữa" };
        var supMeat = new Supplier { Name = "Chợ / lò thịt" };
        var supFruit = new Supplier { Name = "Chợ trái cây" };
        var supIce = new Supplier { Name = "Đại lý đá" };
        var supDry = new Supplier { Name = "Tạp hoá" };
        db.Suppliers.AddRange(supCf, supMeat, supFruit, supIce, supDry);
        db.SaveChanges();

        Ingredient Ing(string name, string group, string unit, string runit, double factor, double stock, double min, long price, double pack, string packName, Supplier s)
            => new() { Name = name, Group = group, Unit = unit, RecipeUnit = runit, Factor = factor, Stock = stock, MinStock = min, LastPrice = price, PackSize = pack, PackName = packName, SupplierId = s.Id };

        var cf = Ing("Cà phê bột", "Pha chế", "kg", "g", 1000, 8, 3, 250000, 1, "gói 1kg", supCf);
        var sd = Ing("Sữa đặc", "Pha chế", "L", "ml", 1000, 6, 3, 60000, 1, "hộp 1L", supCf);
        var st = Ing("Sữa tươi", "Pha chế", "L", "ml", 1000, 5, 2, 32000, 1, "hộp 1L", supCf);
        var da = Ing("Đá viên", "Pha chế", "kg", "g", 1000, 40, 20, 1500, 10, "bao 10kg", supIce);
        var tra = Ing("Trà đen", "Pha chế", "kg", "g", 1000, 1, 0.3, 220000, 0.5, "gói 500g", supCf);
        var duong = Ing("Đường", "Pha chế", "kg", "g", 1000, 5, 2, 22000, 1, "gói 1kg", supDry);
        var siro = Ing("Siro đào", "Pha chế", "L", "ml", 1000, 2, 0.5, 120000, 1, "chai 1L", supDry);
        var cam = Ing("Cam tươi", "Trái cây", "quả", "quả", 1, 30, 20, 8000, 1, "", supFruit);
        var sa = Ing("Sả", "Trái cây", "cây", "cây", 1, 20, 10, 1000, 1, "", supFruit);
        var bo = Ing("Bơ", "Trái cây", "kg", "g", 1000, 3, 1, 60000, 1, "", supFruit);
        var suon = Ing("Sườn cốt lết", "Bếp", "kg", "g", 1000, 8, 5, 140000, 0.5, "", supMeat);
        var gao = Ing("Gạo", "Bếp", "kg", "g", 1000, 22, 10, 18000, 5, "bao 5kg", supDry);
        var bm = Ing("Bánh mì", "Bếp", "ổ", "ổ", 1, 30, 10, 3000, 1, "", supDry);
        var trung = Ing("Trứng gà", "Bếp", "quả", "quả", 1, 60, 20, 3500, 10, "vỉ 10 quả", supDry);
        var khoai = Ing("Khoai tây đông lạnh", "Bếp", "kg", "g", 1000, 5, 2, 70000, 1, "gói 1kg", supDry);
        var thitbo = Ing("Thịt bò", "Bếp", "kg", "g", 1000, 3, 1, 260000, 0.5, "", supMeat);
        var mi = Ing("Mì trứng", "Bếp", "kg", "g", 1000, 4, 1, 45000, 1, "gói 1kg", supDry);
        var ns = Ing("Nước suối (chai)", "Đồ uống đóng chai", "chai", "chai", 1, 48, 24, 4000, 24, "thùng 24 chai", supDry);
        var ly = Ing("Ly nhựa + ống hút", "Bao bì", "bộ", "bộ", 1, 400, 100, 1200, 50, "lốc 50 bộ", supDry);
        db.Ingredients.AddRange(cf, sd, st, da, tra, duong, siro, cam, sa, bo, suon, gao, bm, trung, khoai, thitbo, mi, ns, ly);
        db.SaveChanges();

        // Thực đơn
        var cats = new[] { "Cà phê", "Trà & nước ép", "Sinh tố", "Món ăn sáng", "Cơm – mì", "Ăn vặt" }
            .Select((n, i) => new Category { Name = n, Sort = i }).ToList();
        db.Categories.AddRange(cats); db.SaveChanges();

        var items = new List<(MenuItem item, bool sizes, string opts)>();
        void Add(int cat, string code, string name, long price, string station, bool sizes = false, string opts = "")
            => items.Add((new MenuItem { CategoryId = cats[cat].Id, Code = code, Name = name, Price = price, Station = station, Sort = items.Count }, sizes, opts));

        Add(0, "CFD", "Cà phê đen đá", 20000, "bar", true, "coffee");
        Add(0, "CFSD", "Cà phê sữa đá", 25000, "bar", true, "coffee");
        Add(0, "BX", "Bạc xỉu", 29000, "bar", true, "coffee");
        Add(0, "CFM", "Cà phê muối", 32000, "bar", false, "coffee");
        Add(0, "CFT", "Cà phê trứng", 35000, "bar");
        Add(0, "CBC", "Cold brew cam", 39000, "bar");
        Add(0, "CFDN", "Cà phê đen nóng", 18000, "bar", false, "coffee");
        Add(0, "CFSN", "Cà phê sữa nóng", 22000, "bar", false, "coffee");
        Add(1, "TDCS", "Trà đào cam sả", 35000, "bar", true, "tea");
        Add(1, "TV", "Trà vải", 35000, "bar", true, "tea");
        Add(1, "NECAM", "Nước ép cam", 30000, "bar", false, "tea");
        Add(2, "STB", "Sinh tố bơ", 40000, "bar");
        Add(2, "YDA", "Yaourt đá", 22000, "bar");
        Add(3, "BMOL", "Bánh mì ốp la", 30000, "kitchen");
        Add(3, "HTB", "Hủ tiếu bò kho", 45000, "kitchen");
        Add(4, "CSN", "Cơm sườn nướng", 50000, "kitchen", false, "food");
        Add(4, "MXB", "Mì xào bò", 45000, "kitchen", false, "food");
        Add(5, "KTC", "Khoai tây chiên", 25000, "kitchen");
        Add(5, "HHR", "Hướng dương", 15000, "bar");
        Add(5, "NS", "Nước suối", 10000, "bar");

        db.MenuItems.AddRange(items.Select(x => x.item)); db.SaveChanges();
        var big = new Dictionary<string, ItemSize>();
        foreach (var (item, sizes, opts) in items)
        {
            if (sizes)
            {
                db.Sizes.Add(new ItemSize { MenuItemId = item.Id, Name = "Nhỏ", Extra = 0, Sort = 0 });
                var l = new ItemSize { MenuItemId = item.Id, Name = "Lớn", Extra = 6000, Sort = 1 };
                db.Sizes.Add(l); big[item.Code] = l;
            }
            if (opts == "coffee")
                db.Options.AddRange(new ItemOption { MenuItemId = item.Id, Name = "Ít đường" }, new ItemOption { MenuItemId = item.Id, Name = "Ít đá" }, new ItemOption { MenuItemId = item.Id, Name = "Thêm shot", Extra = 10000 });
            if (opts == "tea")
                db.Options.AddRange(new ItemOption { MenuItemId = item.Id, Name = "Ít đá" }, new ItemOption { MenuItemId = item.Id, Name = "Ít ngọt" });
            if (opts == "food")
                db.Options.AddRange(new ItemOption { MenuItemId = item.Id, Name = "Không hành" }, new ItemOption { MenuItemId = item.Id, Name = "Thêm trứng", Extra = 5000 });
        }
        db.SaveChanges();

        int Id(string code) => items.First(x => x.item.Code == code).item.Id;
        void R(string code, Ingredient ing, double qty, int? sizeId = null) => db.Recipes.Add(new RecipeLine { MenuItemId = Id(code), IngredientId = ing.Id, Qty = qty, SizeId = sizeId });

        R("CFD", cf, 20); R("CFD", duong, 15); R("CFD", da, 200); R("CFD", ly, 1);
        R("CFSD", cf, 20); R("CFSD", sd, 30); R("CFSD", da, 200); R("CFSD", ly, 1);
        R("BX", cf, 10); R("BX", sd, 25); R("BX", st, 60); R("BX", da, 200); R("BX", ly, 1);
        R("TDCS", tra, 5); R("TDCS", siro, 30); R("TDCS", cam, 0.5); R("TDCS", sa, 1); R("TDCS", da, 200); R("TDCS", ly, 1);
        R("TV", tra, 5); R("TV", da, 200); R("TV", ly, 1);
        R("NECAM", cam, 3); R("NECAM", da, 100); R("NECAM", ly, 1);
        R("STB", bo, 150); R("STB", sd, 30); R("STB", da, 150); R("STB", ly, 1);
        R("CFDN", cf, 20); R("CFDN", duong, 10);
        R("CFSN", cf, 20); R("CFSN", sd, 30);
        R("BMOL", bm, 1); R("BMOL", trung, 2);
        R("CSN", suon, 180); R("CSN", gao, 120);
        R("MXB", mi, 150); R("MXB", thitbo, 80);
        R("KTC", khoai, 200);
        R("NS", ns, 1);
        // size Lớn: dùng thêm nguyên liệu so với size Nhỏ
        R("CFSD", cf, 5, big["CFSD"].Id); R("CFSD", sd, 10, big["CFSD"].Id);
        R("CFD", cf, 5, big["CFD"].Id);
        R("BX", sd, 5, big["BX"].Id); R("BX", st, 20, big["BX"].Id);
        R("TDCS", siro, 10, big["TDCS"].Id);
        R("TV", tra, 2, big["TV"].Id);

        // Chi phí cố định (số tiền ví dụ – sửa trong Sổ chi phí)
        db.Expenses.AddRange(
            new Expense { Kind = "fixed", Name = "Mặt bằng", Amount = 30000000, How = "Cố định" },
            new Expense { Kind = "fixed", Name = "Điện", Amount = 5200000, How = "Theo hoá đơn tháng" },
            new Expense { Kind = "fixed", Name = "Nước", Amount = 900000, How = "Theo hoá đơn tháng" },
            new Expense { Kind = "fixed", Name = "Gas", Amount = 1700000, How = "Theo hoá đơn tháng" },
            new Expense { Kind = "fixed", Name = "Internet, phần mềm, khác", Amount = 1550000, How = "Cố định" }
        );

        db.SaveChanges();
    }
}
