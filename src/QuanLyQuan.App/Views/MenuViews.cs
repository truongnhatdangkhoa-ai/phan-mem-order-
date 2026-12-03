using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using QuanLyQuan.Data;
using MenuItem = QuanLyQuan.Data.MenuItem;
using QuanLyQuan.Services;
using static QuanLyQuan.App.Ui;
using static QuanLyQuan.App.Views.PageKit;

namespace QuanLyQuan.App.Views;

/// <summary>Quản trị thực đơn & giá.</summary>
public sealed class MenuView : UserControl, IPage
{
    public string Title => "Thực đơn & giá";
    static int _cat;
    int? _sel; bool _new, _inactive;
    readonly TextBox _q = Input("", "Tìm món…", 220);
    readonly ContentControl _cats = new(), _list = new(), _edit = new();
    List<AdminItem> _items = new();
    List<Category> _catList = new();

    public MenuView()
    {
        _q.TextChanged += (_, _) => DrawList();
        var tools = Row(8, Btn("Xuất Excel", () => Export()), Btn("Nhập từ Excel", () => Import()), Btn("+ Thêm món", () => { _new = true; _sel = null; DrawEdit(); }, "primary"));
        var main = new DockPanel();
        DockPanel.SetDock(_cats, Dock.Top);
        main.Children.Add(_cats); main.Children.Add(Card(_list, 0));
        Content = Page("Thực đơn & giá", _q, tools, Split(main, new ScrollViewer { Content = _edit }, 420), scroll: false);
        Load();
    }

    void Load()
    {
        (_items, _catList) = Store.Use(db => (MenuService.Items(db), MenuService.Categories(db)));
        var w = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Margin = new Thickness(0, 0, 0, 12) };
        w.Children.Add(Toggle($"Tất cả ({_items.Count(i => i.Item.Active)})", _cat == 0, () => { _cat = 0; Load(); }, "pill"));
        foreach (var c in _catList) w.Children.Add(Toggle($"{c.Name} ({_items.Count(i => i.Item.Active && i.Item.CategoryId == c.Id)})", _cat == c.Id, () => { _cat = c.Id; Load(); }, "pill"));
        w.Children.Add(Btn("+ Thêm nhóm", () => EditCat(null), "small"));
        if (_cat != 0) w.Children.Add(Btn("Sửa / xoá nhóm này", () => EditCat(_catList.First(c => c.Id == _cat)), "small"));
        w.Children.Add(Btn(_inactive ? "Ẩn món ngừng bán" : "Xem món ngừng bán", () => { _inactive = !_inactive; DrawList(); }, "small"));
        _cats.Content = w;
        DrawList(); DrawEdit();
    }

    void DrawList()
    {
        var s = Qr.RemoveDiacritics(_q.Text ?? "").ToLowerInvariant();
        var items = _items.Where(i => i.Item.Active != _inactive && (_cat == 0 || i.Item.CategoryId == _cat)
            && (s == "" || Qr.RemoveDiacritics(i.Item.Name).ToLowerInvariant().Contains(s) || i.Item.Code.ToLowerInvariant().StartsWith(s))).ToList();
        _list.Content = Table(items, new[]
        {
            new Col<AdminItem>("Mã", i => i.Item.Code, Width: 80, Color: _ => Muted),
            new Col<AdminItem>("Tên món", i => i.Item.Name, Bold: true),
            new Col<AdminItem>("Giá bán", i => Money(i.Item.Price), true, 100, true),
            new Col<AdminItem>("Giá vốn", i => i.HasRecipe ? $"{Money(i.Cost)} · {i.Margin}% lãi" : "Chưa định lượng", true, 160, Color: i => i.HasRecipe ? GreenD : B("#7A4B00")),
            new Col<AdminItem>("Làm tại", i => i.Item.Station == "kitchen" ? "Bếp" : "Pha chế", Width: 90),
            new Col<AdminItem>("Menu QR", i => i.Item.ShowOnQr ? "Hiện" : "Ẩn", Width: 80),
            new Col<AdminItem>("Tình trạng", i => !i.Item.Active ? "Ngừng bán" : i.Item.OutOfStock ? "Tạm hết" : "Đang bán", Width: 100, Color: i => !i.Item.Active || i.Item.OutOfStock ? Red : GreenD),
        }, i => { _sel = i.Item.Id; _new = false; DrawEdit(); });
    }

    void DrawEdit()
    {
        var a = _new ? null : _items.FirstOrDefault(x => x.Item.Id == _sel);
        if (a == null && !_new) { _edit.Content = T("Chọn một món để sửa, hoặc bấm “Thêm món”.", "muted"); return; }
        var i = a?.Item ?? new MenuItem { CategoryId = _cat != 0 ? _cat : _catList.FirstOrDefault()?.Id ?? 0, Station = "bar", ShowOnQr = true, Takeaway = true, Active = true };
        var sizes = (a?.Sizes ?? new()).Select(s => new SizeEdit(s.Id, s.Name, s.Extra)).ToList();
        var opts = (a?.Options ?? new()).Select(s => new SizeEdit(s.Id, s.Name, s.Extra)).ToList();
        var name = Input(i.Name); var code = Input(i.Code); var price = Input(Num(i.Price));
        var cat = new ComboBox { ItemsSource = _catList.Select(c => c.Name).ToList(), SelectedIndex = Math.Max(0, _catList.FindIndex(c => c.Id == i.CategoryId)), HorizontalAlignment = HorizontalAlignment.Stretch };
        var station = i.Station;
        var stRow = new ContentControl();
        void DrawSt() => stRow.Content = Row(8, Toggle("Quầy pha chế", station == "bar", () => { station = "bar"; DrawSt(); }), Toggle("Bếp", station == "kitchen", () => { station = "kitchen"; DrawSt(); }));
        DrawSt();
        var qr = new CheckBox { Content = "Hiện trên menu điện thoại (QR)", IsChecked = i.ShowOnQr };
        var tk = new CheckBox { Content = "Bán mang về", IsChecked = i.Takeaway };
        var oos = new CheckBox { Content = "Tạm hết món (không gọi được)", IsChecked = i.OutOfStock };
        var sizeBox = new StackPanel { Spacing = 4 }; var optBox = new StackPanel { Spacing = 4 };
        void DrawRows(StackPanel box, List<SizeEdit> list, string ph)
        {
            box.Children.Clear();
            for (int k = 0; k < list.Count; k++)
            {
                int idx = k;
                var n = Input(list[k].Name, ph); var e = Input(list[k].Extra != 0 ? Num(list[k].Extra) : "", "+0đ", 100);
                n.TextChanged += (_, _) => list[idx] = list[idx] with { Name = n.Text ?? "" };
                e.TextChanged += (_, _) => list[idx] = list[idx] with { Extra = ParseMoney(e.Text) };
                box.Children.Add(Cols("*,6,Auto,4,Auto", n, null, e, null, Btn("×", () => { list.RemoveAt(idx); DrawRows(box, list, ph); }, "small ghost")));
            }
            if (list.Count == 0) box.Children.Add(T("Không có", "muted"));
        }
        DrawRows(sizeBox, sizes, "Tên size"); DrawRows(optBox, opts, "Tên tuỳ chọn");
        ItemEdit Get(bool active) => new(_catList.ElementAtOrDefault(cat.SelectedIndex)?.Id ?? 0, code.Text ?? "", name.Text ?? "", ParseMoney(price.Text), station, qr.IsChecked == true, tk.IsChecked == true, oos.IsChecked == true, active, sizes, opts);
        var p = new StackPanel { Spacing = 12 };
        p.Children.Add(Cols("*,Auto", T(_new ? "Thêm món" : "Sửa món", "section"), i.UpdatedBy != null ? T("Sửa lần cuối: " + i.UpdatedBy, "muted") : null));
        if (!_new) p.Children.Add(Row(12, ImageFile(i.Image, 80), Btn("Tải ảnh lên", async () =>
        {
            var f = await OpenFile(this, "Ảnh món", "*.jpg", "*.jpeg", "*.png", "*.webp");
            if (f == null) return;
            Store.Use(db => MenuService.SetImage(db, App.Me, i.Id, f)); Toast(this, "Đã tải ảnh"); Load();
        }, "small")));
        p.Children.Add(Cols("2*,10,*", Field("Tên món", name), null, Field("Mã", code)));
        p.Children.Add(Cols("*,10,*", Field("Nhóm", cat), null, Field("Giá bán", price)));
        if (a != null) p.Children.Add(Row(8, T("Giá vốn (tự tính từ định lượng): " + (a.HasRecipe ? Money(a.Cost) : "chưa có"), size: 13), Btn("Sửa định lượng", () => (Owner(this) as MainWindow)?.Navigate("recipes", (int?)i.Id), "small")));
        p.Children.Add(Field("Size (cộng thêm vào giá)", Col(6, sizeBox, Btn("+ Thêm size", () => { sizes.Add(new SizeEdit(null, "", 0)); DrawRows(sizeBox, sizes, "Tên size"); }, "small"))));
        p.Children.Add(Field("Topping / tuỳ chọn khách chọn kèm", Col(6, optBox, Btn("+ Thêm tuỳ chọn", () => { opts.Add(new SizeEdit(null, "", 0)); DrawRows(optBox, opts, "Tên tuỳ chọn"); }, "small"))));
        p.Children.Add(Field("In phiếu làm món tới", stRow));
        p.Children.Add(Col(2, qr, tk, oos));
        var save = Btn("Lưu món", () => { var id = Store.Use(db => MenuService.SaveItem(db, App.Me, _new ? null : i.Id, Get(i.Active))); _sel = id; _new = false; Toast(this, "Đã lưu món"); Load(); }, "primary big");
        save.HorizontalAlignment = HorizontalAlignment.Stretch;
        p.Children.Add(_new ? save : Cols("*,8,Auto", save, null, Btn(i.Active ? "Ngừng bán" : "Bán lại", async () =>
        {
            if (i.Active && !await Confirm(this, $"Ngừng bán “{i.Name}”? Món sẽ ẩn khỏi màn gọi món và menu QR.", "Ngừng bán", true)) return;
            Store.Use(db => MenuService.SaveItem(db, App.Me, i.Id, Get(!i.Active))); Toast(this, "Đã cập nhật"); Load();
        }, "danger")));
        _edit.Content = p;
    }

    async Task EditCat(Category? c)
    {
        var r = await Dialog<(string name, int sort, bool del)?>(this, c == null ? "Thêm nhóm món" : "Sửa nhóm món", close =>
        {
            var n = Input(c?.Name ?? ""); var s = Input((c?.Sort ?? 0).ToString());
            return Col(12, Field("Tên nhóm", n), c != null ? Field("Thứ tự hiển thị", s) : null,
                Footer(c != null ? Btn("Xoá nhóm", () => close(("", 0, true)), "danger") : new Control(), Btn("Huỷ", () => close(null)), Btn("Lưu", () => close((n.Text ?? "", (int)ParseNum(s.Text), false)), "primary")));
        }, 420);
        if (r is not { } x) return;
        if (x.del) { Store.Use(db => MenuService.DeleteCategory(db, App.Me, c!.Id)); _cat = 0; }
        else { var saved = Store.Use(db => MenuService.SaveCategory(db, App.Me, c?.Id, x.name, x.sort)); _cat = saved.Id; }
        Load();
    }

    async Task Export()
    {
        var path = await SaveFile(this, "thuc-don.xlsx");
        if (path == null) return;
        using (var fs = File.Create(path)) Store.Use(db => MenuService.ExportExcel(db, fs));
        Toast(this, "Đã xuất thực đơn"); OpenPath(path);
    }

    async Task Import()
    {
        var path = await OpenFile(this, "File Excel thực đơn", "*.xlsx");
        if (path == null) return;
        using var fs = File.OpenRead(path);
        var r = Store.Use(db => MenuService.ImportExcel(db, App.Me, fs));
        await Message(this, $"Thêm {r.Added} món, cập nhật {r.Updated} món." + (r.Errors.Count > 0 ? "\n\nDòng lỗi:\n" + string.Join("\n", r.Errors) : "") +
            "\n\nMẫu file: cột A Mã · B Tên món · C Nhóm · D Giá bán · E Nơi làm (Bếp/Pha chế) · F Hiện menu QR (Có/Không). Bấm “Xuất Excel” để lấy file mẫu.", "Nhập thực đơn");
        Load();
    }
}

/// <summary>Định lượng món (công thức) → giá vốn, % lãi, tự trừ kho.</summary>
public sealed class RecipesView : UserControl, IPage
{
    public string Title => "Định lượng món";
    int? _sel; int? _size;   // null = công thức chung
    List<(int ing, double qty)> _lines = new();
    List<AdminItem> _items = new();
    List<IngredientRow> _ings = new();
    RecipeView? _rec;
    readonly ContentControl _list = new(), _detail = new(), _warn = new();
    readonly TextBox _q = Input("", "Tìm món…");

    public RecipesView(int? itemId)
    {
        _sel = itemId;
        _q.TextChanged += (_, _) => DrawList();
        var left = new DockPanel { Width = 440 };
        var top = Col(10, _warn, _q); top.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(top, Dock.Top);
        left.Children.Add(top); left.Children.Add(Card(_list, 0));
        var body = new DockPanel();
        DockPanel.SetDock(left, Dock.Left);
        body.Children.Add(left);
        var det = Card(new ScrollViewer { Content = _detail }); det.Margin = new Thickness(16, 0, 0, 0);
        body.Children.Add(det);
        Content = Page("Định lượng món", null, null, body, scroll: false);
        Reload();
    }

    void Reload()
    {
        (_items, _ings) = Store.Use(db => (MenuService.Items(db).Where(i => i.Item.Active).ToList(), InventoryService.Ingredients(db)));
        var missing = _items.Count(i => !i.HasRecipe);
        _warn.Content = missing > 0 ? Note($"{missing} món chưa có định lượng nên chưa tự trừ kho và chưa tính được giá vốn.", "warn") : null;
        DrawList(); LoadRecipe();
    }

    void DrawList()
    {
        var s = Qr.RemoveDiacritics(_q.Text ?? "").ToLowerInvariant();
        _list.Content = Table(_items.Where(i => s == "" || Qr.RemoveDiacritics(i.Item.Name).ToLowerInvariant().Contains(s)).ToList(), new[]
        {
            new Col<AdminItem>("Món", i => i.Item.Name, Bold: true),
            new Col<AdminItem>("Giá vốn", i => i.HasRecipe ? Money(i.Cost) : "Chưa có", true, 100, Color: i => i.HasRecipe ? null : B("#7A4B00")),
            new Col<AdminItem>("Giá bán", i => Money(i.Item.Price + (i.Sizes.FirstOrDefault()?.Extra ?? 0)), true, 100),
            new Col<AdminItem>("Lãi", i => i.HasRecipe ? i.Margin + "%" : "", true, 60, true, _ => GreenD),
        }, i => { _sel = i.Item.Id; _size = null; LoadRecipe(); }, rowBg: i => i.Item.Id == _sel ? B("#F3F8F5") : null);
    }

    void LoadRecipe()
    {
        if (_sel == null) { _detail.Content = T("Chọn một món ở bên trái để nhập công thức.", "muted"); return; }
        _rec = Store.Use(db => MenuService.Recipe(db, _sel.Value));
        if (_size != null && !_rec.Sizes.Any(s => s.Size.Id == _size)) _size = null;
        _lines = (_size == null ? _rec.BaseLines : _rec.Sizes.First(s => s.Size.Id == _size).Lines).Select(l => (l.IngredientId, l.Qty)).ToList();
        DrawDetail();
    }

    void DrawDetail()
    {
        var rec = _rec!;
        var ingMap = _ings.ToDictionary(i => i.Ing.Id, i => i.Ing);
        long Amount((int ing, double qty) l) => ingMap.TryGetValue(l.ing, out var i) ? (long)Math.Round(l.qty / i.Factor * i.LastPrice) : 0;
        var cur = _lines.Sum(Amount);
        var first = rec.Sizes.FirstOrDefault();
        var size = rec.Sizes.FirstOrDefault(s => s.Size.Id == _size);
        long cost = _size == null ? cur + (first != null ? first.Cost - rec.BaseCost : 0) : rec.BaseCost + cur;
        long price = size?.Price ?? rec.Item.Price + (first?.Size.Extra ?? 0);
        var p = new StackPanel { Spacing = 12 };
        var tabs = rec.Sizes.Count > 0 ? Tabs(new[] { ("base", "Công thức chung") }.Concat(rec.Sizes.Select(s => (s.Size.Id.ToString(), "Thêm cho size " + s.Size.Name))), _size?.ToString() ?? "base",
            k => { _size = k == "base" ? null : int.Parse(k); LoadRecipe(); }) : null;
        p.Children.Add(Cols("*,Auto", Col(2, T(rec.Item.Name, size: 21, bold: true), T("Định lượng cho 1 phần", "muted")), tabs));
        if (size != null) p.Children.Add(Note($"Nguyên liệu DÙNG THÊM khi khách chọn size {size.Size.Name} (cộng vào công thức chung)."));
        var rows = new StackPanel { Spacing = 2 };
        rows.Children.Add(Cols("*,Auto,Auto,Auto,Auto", T("Nguyên liệu", "label"), T("Định lượng", "label"), T("Đơn giá kho", "label"), T("Thành tiền", "label"), new Control { Width = 40 }));
        for (int k = 0; k < _lines.Count; k++)
        {
            int idx = k; var l = _lines[k];
            ingMap.TryGetValue(l.ing, out var ing);
            var q = Input(Qty(l.qty), width: 80);
            q.LostFocus += (_, _) => { _lines[idx] = (l.ing, ParseNum(q.Text)); DrawDetail(); };
            var price1 = T(ing != null ? $"{Money(ing.LastPrice)}/{ing.Unit}" : "", align: HorizontalAlignment.Right); price1.Width = 140;
            var amt = T(Money(Amount(l)), bold: true, align: HorizontalAlignment.Right); amt.Width = 100;
            rows.Children.Add(new Border { BorderBrush = B("#F0EEE8"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 4),
                Child = Cols("*,Auto,Auto,Auto,Auto", T(ing?.Name ?? "?", bold: true), Row(4, q, T(ing?.RecipeUnit ?? "", "muted")), price1, amt, Btn("×", () => { _lines.RemoveAt(idx); DrawDetail(); }, "small ghost")) });
        }
        var add = new ComboBox { PlaceholderText = "+ Thêm nguyên liệu vào công thức…", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = _ings.Where(i => !_lines.Any(l => l.ing == i.Ing.Id)).Select(i => $"{i.Ing.Name} ({i.Ing.RecipeUnit})").ToList() };
        var addList = _ings.Where(i => !_lines.Any(l => l.ing == i.Ing.Id)).ToList();
        add.SelectionChanged += (_, _) => { if (add.SelectedIndex >= 0) { _lines.Add((addList[add.SelectedIndex].Ing.Id, 1)); DrawDetail(); } };
        rows.Children.Add(add);
        p.Children.Add(Card(rows, 10));
        p.Children.Add(KpiRow(Kpi("Giá vốn 1 phần" + (size != null ? " size " + size.Size.Name : first != null ? $" (size {first.Size.Name})" : ""), Money(cost)), Kpi("Giá bán", Money(price)),
            Kpi("Lãi gộp 1 phần", $"{Money(price - cost)} · {(price != 0 ? (price - cost) * 100 / price : 0)}%", bg: GreenL, fg: GreenD)));
        p.Children.Add(T("Đơn giá lấy theo giá nhập kho gần nhất. Khi giá nhập thay đổi, giá vốn và % lãi tự cập nhật. Khi bán món, phần mềm tự trừ các nguyên liệu này khỏi kho.", "muted"));
        if (App.Me.Has(Perm.EditMenu))
            p.Children.Add(Footer(Btn("Sao chép từ món khác", () => Copy()), Btn("Lưu định lượng", () => { Store.Use(db => MenuService.SaveRecipe(db, App.Me, _sel!.Value, _size, _lines)); Toast(this, "Đã lưu định lượng"); Reload(); }, "primary big")));
        _detail.Content = p;
    }

    async Task Copy()
    {
        var src = _items.Where(i => i.HasRecipe && i.Item.Id != _sel).ToList();
        var pick = await Dialog<int?>(this, "Sao chép công thức từ món khác", close =>
        {
            var cb = new ComboBox { ItemsSource = src.Select(i => i.Item.Name).ToList(), SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
            return Col(12, cb, Footer(Btn("Huỷ", () => close(null)), Btn("Sao chép", () => close(src.ElementAtOrDefault(cb.SelectedIndex)?.Item.Id), "primary")));
        }, 420);
        if (pick is not int from) return;
        Store.Use(db => MenuService.CopyRecipe(db, App.Me, _sel!.Value, from));
        Toast(this, "Đã sao chép – kiểm tra lại định lượng"); Reload();
    }
}
