using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using QuanLyQuan.App.Printing;
using QuanLyQuan.Data;
using QuanLyQuan.Services;
using static QuanLyQuan.App.Ui;
using static QuanLyQuan.App.Views.PageKit;

namespace QuanLyQuan.App.Views;

/// <summary>Kho nguyên liệu: tồn kho, phiếu nhập, xuất huỷ, kiểm kho, nhà cung cấp, lịch sử.</summary>
public sealed class InventoryView : UserControl, IPage
{
    public string Title => "Kho nguyên liệu";
    string _tab;
    readonly ContentControl _tabs = new(), _tools = new(), _body = new();
    List<IngredientRow> _ings = new();
    List<Supplier> _sups = new();
    // phiếu nhập đang soạn
    int? _draftId; string _draftCode = ""; int? _draftSup; List<ReceiptLineEdit> _draftLines = new(); long _draftPaid; string _draftNote = "";

    public InventoryView(string? tab)
    {
        _tab = tab ?? "stock";
        Content = Page("Kho nguyên liệu", _tabs, _tools, _body, scroll: false);
        Load();
    }

    void Load()
    {
        (_ings, _sups) = Store.Use(db => (InventoryService.Ingredients(db), InventoryService.Suppliers(db)));
        if (_draftId == null && _draftSup == null) _draftSup = _sups.FirstOrDefault()?.Id;
        Draw();
    }

    void Draw()
    {
        _tabs.Content = Tabs(new[] { ("stock", "Tồn kho"), ("receipts", "Nhập kho"), ("waste", "Xuất huỷ"), ("count", "Kiểm kho"), ("sup", "Nhà cung cấp"), ("moves", "Lịch sử kho") }, _tab, k => { _tab = k; Draw(); });
        _tools.Content = _tab == "stock" ? Row(8, Btn("Xuất Excel", () => ExportStock(), "outline"), Btn("+ Thêm nguyên liệu", () => EditIng(null), "primary"))
            : _tab == "sup" ? Btn("+ Thêm nhà cung cấp", () => EditSup(null), "primary") : null;
        switch (_tab)
        {
            case "stock":
                {
                    int low = _ings.Count(i => i.Status == "low"), oos = _ings.Count(i => i.Status == "out");
                    var main = new DockPanel();
                    var k = KpiRow(Kpi("Giá trị tồn kho", Money(_ings.Sum(i => i.Value))), Kpi("Sắp hết (dưới mức tối thiểu)", low + " nguyên liệu", bg: low > 0 ? AmberL : null), Kpi("Đã hết", oos + " nguyên liệu", bg: oos > 0 ? RedL : null));
                    DockPanel.SetDock(k, Dock.Top); main.Children.Add(k);
                    main.Children.Add(Card(Table(_ings, new[]
                    {
                        new Col<IngredientRow>("Nguyên liệu", i => i.Ing.Name, Bold: true),
                        new Col<IngredientRow>("Nhóm", i => i.Ing.Group, Width: 100, Color: _ => Muted),
                        new Col<IngredientRow>("Tồn hiện tại", i => $"{Qty(i.Ing.Stock)} {i.Ing.Unit}", true, 120, true),
                        new Col<IngredientRow>("Tối thiểu", i => $"{Qty(i.Ing.MinStock)} {i.Ing.Unit}", true, 100, Color: _ => Muted),
                        new Col<IngredientRow>("Giá nhập", i => $"{Money(i.Ing.LastPrice)}/{i.Ing.Unit}", true, 130),
                        new Col<IngredientRow>("Nhà cung cấp", i => i.Supplier, Width: 140),
                        new Col<IngredientRow>("Tình trạng", i => i.StatusText, Width: 90, Bold: true, Color: i => i.Status == "ok" ? GreenD : i.Status == "low" ? B("#7A4B00") : Red),
                    }, onOpen: i => EditIng(i.Ing), rowBg: i => i.Status == "out" ? RedL : i.Status == "low" ? B("#FFF8E8") : null), 0));
                    _body.Content = Split(main, new ScrollViewer { Content = ReceiptForm() }, 420);
                    break;
                }
            case "receipts":
                {
                    var list = Store.Use(InventoryService.Receipts);
                    _body.Content = Split(Card(Table(list, new[]
                    {
                        new Col<ReceiptRow>("Số phiếu", r => r.Receipt.Code, Width: 90, Bold: true),
                        new Col<ReceiptRow>("Ngày", r => r.Receipt.Date.ToString("dd/MM HH:mm"), Width: 100),
                        new Col<ReceiptRow>("Nhà cung cấp", r => r.Receipt.SupplierName == "" ? "—" : r.Receipt.SupplierName, Width: 160),
                        new Col<ReceiptRow>("Nguyên liệu", r => string.Join(", ", r.Lines.Select(l => $"{l.Name} {Qty(l.Line.Qty)} {l.Unit}"))),
                        new Col<ReceiptRow>("Tổng", r => Num(r.Receipt.Total), true, 100, true),
                        new Col<ReceiptRow>("Trạng thái", r => r.Receipt.Status == "draft" ? "Nháp – nhấp đúp để nhập" : "Đã nhập kho", Width: 170, Color: r => r.Receipt.Status == "draft" ? B("#7A4B00") : GreenD),
                    }, onOpen: r => { if (r.Receipt.Status == "draft") { _draftId = r.Receipt.Id; _draftCode = r.Receipt.Code; _draftSup = r.Receipt.SupplierId; _draftLines = r.Lines.Select(l => new ReceiptLineEdit(l.Line.IngredientId, l.Line.Qty, l.Line.UnitPrice)).ToList(); _draftPaid = r.Receipt.Paid; _draftNote = r.Receipt.Note; Draw(); } },
                    rowBg: r => r.Receipt.Status == "draft" ? B("#FFF8E8") : null), 0), new ScrollViewer { Content = ReceiptForm() }, 420);
                    break;
                }
            case "waste":
                {
                    var w = Store.Use(db => InventoryService.Moves(db, DateTime.Today.AddDays(-30), DateTime.Today)).Where(m => m.Move.Type == "waste").ToList();
                    var ing = new ComboBox { ItemsSource = _ings.Select(i => $"{i.Ing.Name} (tồn {Qty(i.Ing.Stock)} {i.Ing.Unit})").ToList(), SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
                    var qty = Input(); var reason = Input("", "Ví dụ: sữa hết hạn");
                    var side = Col(12, T("Xuất huỷ nguyên liệu", "section"), T("Dùng khi nguyên liệu hư, đổ vỡ, hết hạn…", "muted"), Field("Nguyên liệu", ing), Field("Số lượng (đơn vị kho)", qty), Field("Lý do", reason),
                        Btn("Xuất huỷ", () => { Store.Use(db => InventoryService.Waste(db, App.Me, _ings[ing.SelectedIndex].Ing.Id, ParseNum(qty.Text), reason.Text ?? "")); Toast(this, "Đã xuất huỷ"); Load(); }, "dangerfill big"));
                    _body.Content = Split(Card(Col(8, T("Xuất huỷ 30 ngày gần nhất", "section"), Table(w, new[]
                    {
                        new Col<MoveRow>("Ngày", m => m.Move.Time.ToString("dd/MM HH:mm"), Width: 110),
                        new Col<MoveRow>("Nguyên liệu", m => m.Name, Bold: true),
                        new Col<MoveRow>("Số lượng", m => $"{Qty(-m.Move.Qty)} {m.Unit}", true, 110),
                        new Col<MoveRow>("Giá trị", m => Money((long)Math.Round(-m.Move.Qty * m.Move.UnitCost)), true, 110),
                        new Col<MoveRow>("Lý do", m => m.Move.Ref),
                        new Col<MoveRow>("Người huỷ", m => m.Move.ByName, Width: 130),
                    }))), side, 380);
                    break;
                }
            case "count":
                {
                    var inputs = new List<(IngredientRow i, TextBox box)>();
                    var rows = new StackPanel { Spacing = 2 };
                    rows.Children.Add(Cols("*,140,160,140", T("Nguyên liệu", "label"), T("Tồn trên sổ", "label"), T("Thực tế", "label"), T("Chênh lệch", "label")));
                    foreach (var i in _ings)
                    {
                        var box = Input("", Qty(i.Ing.Stock), 110); var diff = T("—", bold: true);
                        box.TextChanged += (_, _) =>
                        {
                            if (string.IsNullOrWhiteSpace(box.Text)) { diff.Text = "—"; diff.Foreground = Ink; return; }
                            var d = ParseNum(box.Text) - i.Ing.Stock;
                            diff.Text = (d > 0 ? "+" : "") + Qty(d); diff.Foreground = d < 0 ? Red : d > 0 ? GreenD : Ink;
                        };
                        inputs.Add((i, box));
                        rows.Children.Add(new Border { BorderBrush = B("#F0EEE8"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 3),
                            Child = Cols("*,140,160,140", T(i.Ing.Name, bold: true), T($"{Qty(i.Ing.Stock)} {i.Ing.Unit}"), Row(4, box, T(i.Ing.Unit, "muted")), diff) });
                    }
                    var note = Input("", "Ghi chú (ví dụ: kiểm kho cuối ngày)");
                    _body.Content = new ScrollViewer { Content = Col(12, Note("Đếm thực tế trong kho rồi nhập vào cột “Thực tế” (để trống = không đổi). Chênh lệch được ghi vào hao hụt (hoặc dư) và tồn kho được cập nhật đúng thực tế."),
                        Card(rows), Cols("*,10,Auto", note, null, Btn("Lưu kiểm kho", () =>
                        {
                            var lines = inputs.Where(x => !string.IsNullOrWhiteSpace(x.box.Text)).Select(x => (x.i.Ing.Id, ParseNum(x.box.Text))).ToList();
                            if (lines.Count == 0) { Toast(this, "Chưa nhập số thực tế", true); return; }
                            var n = Store.Use(db => InventoryService.Stocktake(db, App.Me, lines, note.Text));
                            Toast(this, $"Đã kiểm kho: {n} nguyên liệu có chênh lệch"); Load();
                        }, "primary big"))) };
                    break;
                }
            case "sup":
                _body.Content = Card(Table(_sups, new[]
                {
                    new Col<Supplier>("Nhà cung cấp", s => s.Name, Bold: true, Width: 220),
                    new Col<Supplier>("Điện thoại", s => s.Phone, Width: 140),
                    new Col<Supplier>("Ghi chú", s => s.Note, Width: 200),
                    new Col<Supplier>("Nguyên liệu", s => string.Join(", ", _ings.Where(i => i.Ing.SupplierId == s.Id).Select(i => i.Ing.Name))),
                }, onOpen: s => EditSup(s)), 0);
                break;
            case "moves":
                {
                    var moves = Store.Use(db => InventoryService.Moves(db, DateTime.Today.AddDays(-7), DateTime.Today));
                    var types = new Dictionary<string, string> { ["receipt"] = "Nhập kho", ["sale"] = "Bán", ["waste"] = "Huỷ", ["adjust"] = "Kiểm kho / điều chỉnh" };
                    _body.Content = Card(Col(8, T("Biến động kho 7 ngày gần nhất", "section"), Table(moves, new[]
                    {
                        new Col<MoveRow>("Thời gian", m => m.Move.Time.ToString("dd/MM HH:mm"), Width: 110),
                        new Col<MoveRow>("Nguyên liệu", m => m.Name, Bold: true),
                        new Col<MoveRow>("Loại", m => types.GetValueOrDefault(m.Move.Type, m.Move.Type), Width: 170),
                        new Col<MoveRow>("Số lượng", m => (m.Move.Qty > 0 ? "+" : "") + Qty(m.Move.Qty) + " " + m.Unit, true, 120, true, m => m.Move.Qty < 0 ? Red : GreenD),
                        new Col<MoveRow>("Tham chiếu", m => m.Move.Ref),
                        new Col<MoveRow>("Người", m => m.Move.ByName, Width: 130),
                    })));
                    break;
                }
        }
    }

    Control ReceiptForm()
    {
        var total = _draftLines.Sum(l => (long)Math.Round(l.Qty * l.UnitPrice));
        var sup = new ComboBox { ItemsSource = new[] { "— Không chọn —" }.Concat(_sups.Select(s => s.Name)).ToList(), SelectedIndex = _draftSup == null ? 0 : _sups.FindIndex(s => s.Id == _draftSup) + 1, HorizontalAlignment = HorizontalAlignment.Stretch };
        sup.SelectionChanged += (_, _) => _draftSup = sup.SelectedIndex <= 0 ? null : _sups[sup.SelectedIndex - 1].Id;
        var lines = new StackPanel { Spacing = 4 };
        for (int k = 0; k < _draftLines.Count; k++)
        {
            int idx = k; var l = _draftLines[k];
            var ing = _ings.FirstOrDefault(i => i.Ing.Id == l.IngredientId)?.Ing;
            var q = Input(Qty(l.Qty), width: 70); var pr = Input(Num(l.UnitPrice), width: 100);
            q.LostFocus += (_, _) => { _draftLines[idx] = l with { Qty = ParseNum(q.Text) }; _draftPaid = 0; Draw(); };
            pr.LostFocus += (_, _) => { _draftLines[idx] = _draftLines[idx] with { UnitPrice = ParseMoney(pr.Text) }; _draftPaid = 0; Draw(); };
            lines.Children.Add(Col(2, Cols("*,Auto", T(ing?.Name ?? "?", bold: true, size: 13), Btn("×", () => { _draftLines.RemoveAt(idx); Draw(); }, "small ghost")),
                Row(6, q, T(ing?.Unit ?? "", "muted"), T("×"), pr, T("= " + Money((long)Math.Round(l.Qty * l.UnitPrice)), size: 13))));
        }
        var add = new ComboBox { PlaceholderText = "+ Thêm nguyên liệu…", ItemsSource = _ings.Select(i => i.Ing.Name).ToList(), HorizontalAlignment = HorizontalAlignment.Stretch };
        add.SelectionChanged += (_, _) => { if (add.SelectedIndex >= 0) { var i = _ings[add.SelectedIndex].Ing; _draftLines.Add(new ReceiptLineEdit(i.Id, i.PackSize > 0 ? i.PackSize : 1, i.LastPrice)); _draftPaid = 0; Draw(); } };
        var paid = Input(Num(_draftPaid > 0 ? _draftPaid : total)); paid.TextChanged += (_, _) => _draftPaid = ParseMoney(paid.Text);
        var note = Input(_draftNote, "Ghi chú"); note.TextChanged += (_, _) => _draftNote = note.Text ?? "";
        void Save(bool draft)
        {
            if (_draftLines.Count == 0) { Toast(this, "Phiếu chưa có nguyên liệu", true); return; }
            var r = Store.Use(db => InventoryService.SaveReceipt(db, App.Me, _draftId, _draftSup, _draftLines, _draftPaid > 0 ? _draftPaid : draft ? 0 : total, _draftNote, draft));
            Toast(this, draft ? $"Đã lưu nháp {r.Code}" : $"Đã nhập kho {r.Code}");
            _draftId = null; _draftCode = ""; _draftLines = new(); _draftPaid = 0; _draftNote = "";
            Load();
        }
        var save = Btn("Lưu & cộng vào kho", () => Save(false), "primary big"); save.HorizontalAlignment = HorizontalAlignment.Stretch;
        return Col(12, T(_draftId != null ? "Phiếu nháp " + _draftCode : "Phiếu nhập kho mới", "section"), Field("Nhà cung cấp", sup), lines, add,
            Cols("*,Auto", T("Tổng tiền phiếu", bold: true), T(Money(total), size: 22, bold: true)), Field("Đã trả nhà cung cấp", paid), note,
            Cols("*,8,Auto", save, null, Btn("Lưu nháp", () => Save(true))),
            _draftId != null ? Row(8, Btn("Xoá phiếu nháp", async () => { if (await Confirm(this, "Xoá phiếu nháp này?", "Xoá", true)) { Store.Use(db => InventoryService.DeleteDraft(db, App.Me, _draftId!.Value)); _draftId = null; _draftLines = new(); Load(); } }, "small danger"),
                Btn("Phiếu mới", () => { _draftId = null; _draftLines = new(); Draw(); }, "small")) : null);
    }

    Task ExportStock() => ExportExcel(this, $"ton-kho-{DateTime.Today:yyyyMMdd}.xlsx", "Tồn kho " + DateTime.Today.ToString("dd/MM/yyyy"),
        new ExcelExport.Sheet("Ton kho", new[] { "Nguyên liệu", "Nhóm", "Tồn", "Đơn vị", "Tối thiểu", "Giá nhập", "Giá trị", "Nhà cung cấp", "Tình trạng" },
            _ings.Select(i => new object?[] { i.Ing.Name, i.Ing.Group, i.Ing.Stock, i.Ing.Unit, i.Ing.MinStock, i.Ing.LastPrice, i.Value, i.Supplier, i.StatusText })));

    async Task EditIng(Ingredient? i)
    {
        var r = await Dialog<(Ingredient ing, double stock, bool hide)?>(this, i == null ? "Thêm nguyên liệu" : "Sửa nguyên liệu", close =>
        {
            var n = Input(i?.Name ?? ""); var g = Input(i?.Group ?? "", "Pha chế / Bếp / Bao bì…");
            var u = Input(i?.Unit ?? "kg"); var ru = Input(i?.RecipeUnit ?? "g"); var fa = Input(Qty(i?.Factor ?? 1000));
            var p = Input(Num(i?.LastPrice ?? 0)); var mn = Input(Qty(i?.MinStock ?? 0)); var st = Input("0");
            var ps = Input(Qty(i?.PackSize ?? 1)); var pn = Input(i?.PackName ?? "", "gói 1kg, thùng 24 chai");
            var s = new ComboBox { ItemsSource = new[] { "—" }.Concat(_sups.Select(x => x.Name)).ToList(), SelectedIndex = i?.SupplierId == null ? 0 : _sups.FindIndex(x => x.Id == i.SupplierId) + 1, HorizontalAlignment = HorizontalAlignment.Stretch };
            Ingredient Get() => new() { Name = n.Text ?? "", Group = g.Text ?? "", Unit = u.Text ?? "", RecipeUnit = ru.Text ?? "", Factor = ParseNum(fa.Text), LastPrice = ParseMoney(p.Text), MinStock = ParseNum(mn.Text),
                PackSize = ParseNum(ps.Text), PackName = pn.Text ?? "", SupplierId = s.SelectedIndex <= 0 ? null : _sups[s.SelectedIndex - 1].Id, Active = true };
            return Col(12, Cols("*,10,*", Field("Tên", n), null, Field("Nhóm", g)),
                Cols("*,10,*,10,*", Field("Đơn vị kho", u), null, Field("Đơn vị trong công thức", ru), null, Field("1 đơn vị kho = ? đơn vị công thức", fa)),
                Cols("*,10,*,10,*", Field("Giá nhập / đơn vị kho", p), null, Field("Mức tối thiểu", mn), null, i == null ? Field("Tồn ban đầu", st) : null),
                Cols("*,10,*,10,*", Field("Mua theo bội số", ps), null, Field("Quy cách", pn), null, Field("Nhà cung cấp", s)),
                T("Ví dụ cà phê: đơn vị kho “kg”, công thức “g”, 1 kg = 1000 g. Nếu dùng cùng đơn vị (quả, chai) thì ghi 1.", "muted"),
                Footer(i != null ? Btn("Ngưng dùng", () => close((Get(), 0, true)), "danger") : new Control(), Btn("Huỷ", () => close(null)), Btn("Lưu", () => close((Get(), ParseNum(st.Text), false)), "primary")));
        }, 760);
        if (r is not { } x) return;
        if (x.hide)
        {
            if (!await Confirm(this, $"Ngưng dùng “{i!.Name}”? Nguyên liệu sẽ ẩn khỏi kho và dự trù.", "Ngưng dùng", true)) return;
            var ing = i; ing.Active = false;
            Store.Use(db => InventoryService.SaveIngredient(db, App.Me, i.Id, ing));
        }
        else Store.Use(db => InventoryService.SaveIngredient(db, App.Me, i?.Id, x.ing, x.stock));
        Toast(this, "Đã lưu"); Load();
    }

    async Task EditSup(Supplier? s)
    {
        var r = await Dialog<(string, string, string)?>(this, s == null ? "Thêm nhà cung cấp" : "Sửa nhà cung cấp", close =>
        {
            var n = Input(s?.Name ?? ""); var p = Input(s?.Phone ?? ""); var no = Input(s?.Note ?? "");
            return Col(12, Field("Tên", n), Field("Điện thoại", p), Field("Ghi chú", no), Footer(Btn("Huỷ", () => close(null)), Btn("Lưu", () => close((n.Text ?? "", p.Text ?? "", no.Text ?? "")), "primary")));
        }, 440);
        if (r is not { } x) return;
        Store.Use(db => InventoryService.SaveSupplier(db, App.Me, s?.Id, x.Item1, x.Item2, x.Item3));
        Toast(this, "Đã lưu"); Load();
    }
}

/// <summary>Sản lượng trong ngày: món đã bán + nguyên liệu theo công thức so với thực tế.</summary>
public sealed class UsageView : UserControl, IPage
{
    public string Title => "Sản lượng hôm nay";
    DateTime _date = DateTime.Today;
    readonly ContentControl _body = new();
    UsageResult? _r;

    public UsageView()
    {
        var tools = Row(8, Btn("Xuất Excel", () => Export(), "outline"), Btn("Xem dự trù ngày mai →", () => (Owner(this) as MainWindow)?.Navigate("forecast"), "primary"));
        Content = Page("Sản lượng trong ngày", DatePick(_date, d => { _date = d; Load(); }), tools, _body);
        Load();
    }

    void Load()
    {
        var r = _r = Store.Use(db => Reports.Usage(db, _date));
        var sold = SimpleTable("*,Auto,Auto", new[] { "Món", "Số phần", $"So {Reports.DayName(r.Date)} tuần trước" },
            r.Sold.Select(s => (new[] { s.Name, Qty(s.Qty), (s.Qty - s.PrevQty > 0 ? "+" : "") + Qty(s.Qty - s.PrevQty) }, false, (IBrush?)null))
                .Append((new[] { "Tổng số phần", Qty(r.TotalQty), "" }, true, Soft)), new[] { false, true, true });
        var use = SimpleTable("*,Auto,Auto,Auto,Auto", new[] { "Nguyên liệu", "Theo công thức", "Thực tế dùng", "Chênh lệch", "Tồn cuối ngày" },
            r.Rows.Select(x => (new[] { x.Name, $"{Qty(x.Theory)} {x.Unit}", $"{Qty(x.Actual)} {x.Unit}", x.Diff == 0 ? "0" : $"{(x.Diff > 0 ? "+" : "")}{Qty(x.Diff)} {x.Unit}{(x.DiffPct != null ? $" ({Pct(x.DiffPct.Value)})" : "")}", $"{Qty(x.Left)} {x.Unit}" }, x.Over, x.Over ? B("#FFF8F1") : null)),
            new[] { false, true, true, true, true });
        var over = r.Rows.Where(x => x.Over).ToList();
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("420,16,*") };
        var a = Card(Col(8, T("Món đã bán", "section"), r.Sold.Count == 0 ? T("Chưa bán món nào", "muted") : sold));
        var b = Card(Col(8, Row(10, T("Nguyên liệu đã dùng", "section"), T($"Theo công thức so với thực tế · hao hụt cho phép {Pct(r.AllowPct)}", "muted")),
            r.Rows.Count == 0 ? T("Chưa có nguyên liệu nào được dùng trong ngày", "muted") : use,
            over.Count > 0 ? Note($"{over.Count} nguyên liệu hao hụt vượt mức cho phép: {string.Join(", ", over.Select(x => x.Name))}. Nên kiểm tra lại định lượng hoặc cách pha chế.", "bad") : null,
            Note("“Thực tế dùng” = theo công thức + huỷ + chênh lệch khi kiểm kho. Kiểm kho cuối ngày để số này chính xác.")));
        Grid.SetColumn(a, 0); Grid.SetColumn(b, 2); grid.Children.Add(a); grid.Children.Add(b);
        _body.Content = Col(10, T($"{Ui.Day(r.Date)} · tính theo hoá đơn đã thanh toán", "muted"), grid);
    }

    Task Export()
    {
        var r = _r!;
        return ExportExcel(this, $"san-luong-{_date:yyyyMMdd}.xlsx", "Sản lượng " + _date.ToString("dd/MM/yyyy"),
            new ExcelExport.Sheet("Mon da ban", new[] { "Món", "Số phần", "Tuần trước" }, r.Sold.Select(s => new object?[] { s.Name, s.Qty, s.PrevQty })),
            new ExcelExport.Sheet("Nguyen lieu", new[] { "Nguyên liệu", "Đơn vị", "Theo công thức", "Thực tế", "Chênh lệch", "% chênh", "Tồn cuối ngày" }, r.Rows.Select(x => new object?[] { x.Name, x.Unit, x.Theory, x.Actual, x.Diff, x.DiffPct, x.Left })));
    }
}

/// <summary>Dự trù nguyên liệu cho ngày mai → danh sách đi chợ.</summary>
public sealed class ForecastView : UserControl, IPage
{
    public string Title => "Dự trù ngày mai";
    DateTime _date = DateTime.Today.AddDays(1);
    double? _buffer;
    readonly ContentControl _body = new();
    ForecastResult? _r;

    public ForecastView()
    {
        Content = Page("Dự trù nguyên liệu", DatePick(_date, d => { _date = d; Load(); }), null, _body);
        Load();
    }

    void Load()
    {
        var r = _r = Store.Use(db => Reports.Forecast(db, _date, _buffer));
        _buffer = r.BufferPct;
        var buf = Input(r.BufferPct.ToString("0.#"), width: 70);
        var basis = r.Weeks > 0 ? $"Trung bình {r.Weeks} {Reports.DayName(r.Date)} gần nhất" : r.Items.Count > 0 ? "Trung bình 7 ngày gần nhất (chưa đủ dữ liệu cùng thứ)" : "Chưa có dữ liệu bán hàng";
        var kpis = KpiRow(Kpi("Dựa trên", basis), Kpi("Cộng thêm khách đặt bàn", $"{r.ResvCount} lượt · {r.ResvPeople} người"),
            Card(Col(4, T("Dự phòng thêm (%)", "muted"), Row(6, buf, Btn("Tính lại", () => { _buffer = ParseNum(buf.Text); Load(); }, "small"))), 14),
            Kpi("Ước tính tiền cần mua", Money(r.TotalCost), bg: Ink, fg: Brushes.White));
        var rows = SimpleTable("*,Auto,Auto,Auto,Auto,Auto", new[] { "Nguyên liệu", "Cần dùng", "Đang tồn", "Cần mua", "Ước tiền", "Nhà cung cấp" },
            r.Rows.Select(x => (new[] { x.Name, $"{Qty(x.Need)} {x.Unit}", $"{Qty(x.Stock)} {x.Unit}", x.BuyText, x.Cost > 0 ? Money(x.Cost) : "—", x.Supplier == "" ? "—" : x.Supplier }, x.Buy > 0, x.Buy > 0 ? null : Soft)),
            new[] { false, true, true, true, true, false });
        var items = SimpleTable("*,Auto,Auto", new[] { "Món", "TB", "Dự kiến" }, r.Items.Select(i => (new[] { i.Name, i.Avg.ToString("0.#"), Qty(i.Forecast) }, false, (IBrush?)null)), new[] { false, true, true });
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,340") };
        var a = Card(Col(8, T($"Nguyên liệu cho {Ui.Day(r.Date)}", "section"), r.Rows.Count == 0 ? T("Chưa có dữ liệu để dự trù. Hãy bán hàng vài ngày và nhập định lượng món.", "muted") : rows));
        var b = Card(Col(8, T("Món dự kiến bán", "section"), items));
        Grid.SetColumn(a, 0); Grid.SetColumn(b, 2); grid.Children.Add(a); grid.Children.Add(b);
        var any = r.Rows.Any(x => x.Buy > 0);
        var print = Btn("In danh sách đi chợ", () => Printer.Print(this, Store.Use(db => PrintDocs.ShoppingList(db, _date, _buffer))), "outline"); print.IsEnabled = any;
        var toRc = Btn("Tạo phiếu nhập kho (nháp)", () =>
        {
            var codes = Store.Use(db => InventoryService.ForecastToReceipts(db, App.Me, _date, _buffer));
            Toast(this, "Đã tạo phiếu nháp: " + string.Join(", ", codes));
            (Owner(this) as MainWindow)?.Navigate("inventory", "receipts");
        }, "primary big"); toRc.IsEnabled = any;
        _body.Content = Col(14, kpis, grid,
            Footer(print, Btn("Xuất Excel", () => ExportExcel(this, $"du-tru-{_date:yyyyMMdd}.xlsx", "Dự trù " + _date.ToString("dd/MM/yyyy"),
                new ExcelExport.Sheet("Can mua", new[] { "Nguyên liệu", "Đơn vị", "Cần dùng", "Đang tồn", "Cần mua", "Ước tiền", "Nhà cung cấp" }, r.Rows.Select(x => new object?[] { x.Name, x.Unit, x.Need, x.Stock, x.Buy, x.Cost, x.Supplier }))), "outline"),
                App.Me.Has(Perm.Admin) ? toRc : new Control()),
            Note("Cách tính: số phần bán trung bình cùng thứ của 4 tuần gần nhất × (1 + khách đặt bàn) × (1 + % dự phòng) → nhân định lượng món → trừ tồn kho → làm tròn theo quy cách mua. Nguyên liệu dưới mức tối thiểu cũng được đề xuất mua."));
    }
}
