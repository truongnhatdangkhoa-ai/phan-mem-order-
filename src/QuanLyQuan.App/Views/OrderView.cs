using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using QuanLyQuan.App.Printing;
using QuanLyQuan.Data;
using QuanLyQuan.Services;
using static QuanLyQuan.App.Ui;

namespace QuanLyQuan.App.Views;

/// <summary>Gọi món & tính tiền cho một bàn / đơn mang về.</summary>
public sealed class OrderView : UserControl, IPage
{
    public string Title => "Gọi món";
    public static readonly string[] Reasons = { "Khách đổi ý", "Hết món / hết nguyên liệu", "Nhập nhầm", "Món làm hỏng / khách phàn nàn", "Khách đợi lâu", "Khác" };
    static int _cat;
    readonly int _id;
    readonly MenuData _menu;
    readonly TextBox _q = Input("", "Tìm món (gõ tên hoặc mã, ví dụ: cfsd) – Enter để thêm món đầu tiên");
    readonly WrapPanel _cats = new() { ItemSpacing = 8, LineSpacing = 8 };
    readonly WrapPanel _grid = new() { ItemSpacing = 12, LineSpacing = 12 };
    readonly Border _bill = new() { Width = 450, Background = Brushes.White, CornerRadius = new CornerRadius(14), Margin = new Thickness(16, 0, 0, 0) };
    OrderData _o = null!;
    string _pay = "cash";

    public OrderView(int orderId)
    {
        _id = orderId;
        _menu = Store.Use(db => OrderService.Menu(db));
        var back = Btn("← Sơ đồ bàn", () => Nav("tables"));
        _q.TextChanged += (_, _) => DrawGrid();
        _q.KeyDown += (_, e) => { if (e.Key == Key.Enter) { var first = Filtered().FirstOrDefault(i => !i.Item.OutOfStock); if (first != null) _ = Add(first); } };
        var head = Cols("Auto,12,*", back, null, _q);
        var left = new DockPanel();
        var top = Col(12, head, _cats);
        DockPanel.SetDock(top, Dock.Top);
        left.Children.Add(top);
        left.Children.Add(new ScrollViewer { Content = _grid, Margin = new Thickness(0, 12, 0, 0) });
        var root = new DockPanel();
        DockPanel.SetDock(_bill, Dock.Right);
        root.Children.Add(_bill); root.Children.Add(left);
        Content = root;
        DrawCats(); DrawGrid(); Load();
        AttachedToVisualTree += (_, _) => { if (_o.IsOpen) _q.Focus(); };
    }

    void Nav(string key, object? arg = null) => (Owner(this) as MainWindow)?.Navigate(key, arg);

    void Load() { _o = Store.Use(db => OrderService.View(db, _id)); DrawBill(); }

    static string Norm(string s) => Qr.RemoveDiacritics(s).ToLowerInvariant();

    IEnumerable<MenuEntry> Filtered()
    {
        var s = Norm((_q.Text ?? "").Trim());
        if (s != "") return _menu.Items.Where(i => Norm(i.Item.Name).Contains(s) || Norm(i.Item.Code).StartsWith(s));
        return _cat == 0 ? _menu.Items : _menu.Items.Where(i => i.Item.CategoryId == _cat);
    }

    void DrawCats()
    {
        _cats.Children.Clear();
        foreach (var (id, name) in new[] { (0, "Tất cả") }.Concat(_menu.Categories.Select(c => (c.Id, c.Name))))
            _cats.Children.Add(Toggle(name, _cat == id, () => { _cat = id; _q.Text = ""; DrawCats(); DrawGrid(); }, "pill"));
    }

    void DrawGrid()
    {
        _grid.Children.Clear();
        foreach (var e in Filtered())
        {
            var i = e.Item;
            var c = new DockPanel { LastChildFill = false };
            var code = T(i.Code + (i.OutOfStock ? " · HẾT" : ""), size: 12, bold: true, fg: i.OutOfStock ? Red : Muted);
            var name = T(i.Name, size: 15, bold: true);
            var price = T(Money(i.Price), size: 15, bold: true, fg: Green);
            DockPanel.SetDock(code, Dock.Top); DockPanel.SetDock(name, Dock.Top); DockPanel.SetDock(price, Dock.Bottom);
            c.Children.Add(code); c.Children.Add(name); c.Children.Add(price);
            var b = new Button { Width = 160, Height = 108, Content = c, Padding = new Thickness(12), CornerRadius = new CornerRadius(12), HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, Opacity = i.OutOfStock ? 0.5 : 1 };
            b.Click += async (_, _) => await Add(e);
            _grid.Children.Add(b);
        }
        if (_grid.Children.Count == 0) _grid.Children.Add(T("Không tìm thấy món", "muted"));
    }

    async Task Add(MenuEntry e)
    {
        if (!_o.IsOpen) return;
        if (e.Item.OutOfStock) { Toast(this, "Món đang tạm hết", true); return; }
        (int? size, List<int> opts, double qty, string note)? r = (e.Sizes.FirstOrDefault()?.Id, new List<int>(), 1, "");
        if (e.Sizes.Count > 1 || e.Options.Count > 0) r = await ChooseOptions(e);
        if (r == null) return;
        await Do(db => OrderService.AddItem(db, App.Me, _id, e.Item.Id, r.Value.size, r.Value.opts, r.Value.qty, r.Value.note));
    }

    async Task Do(Func<AppDb, OrderData> f)
    {
        try { _o = Store.Use(f); DrawBill(); }
        catch (BusinessException ex) { await Message(this, ex.Message, "Không thực hiện được"); }
    }

    // ================= Hoá đơn bên phải =================
    void DrawBill()
    {
        var o = _o.Order; var closed = !_o.IsOpen;
        var head = Col(4,
            T(o.TableName, size: 21, bold: true),
            T($"{o.Code} · vào {o.OpenedAt:HH:mm}{(o.Guests > 0 ? $" · {o.Guests} khách" : "")}{(closed ? (o.Status == "paid" ? " · ĐÃ THANH TOÁN" : " · ĐÃ HUỶ") : "")}", "muted"),
            closed ? null : Wrap(6, Btn("Số khách / ghi chú", () => InfoDialog(), "small"), Btn("Chuyển / gộp bàn", () => MoveDialog(), "small"), Btn("Tách món", () => SplitDialog(), "small"), Btn("Huỷ", () => CancelDialog(null), "small danger")),
            o.Note != "" ? T("Ghi chú: " + o.Note, size: 13) : null);
        var lines = new StackPanel();
        foreach (var it in _o.Items)
        {
            var sub = string.Join(" · ", new[] { it.Options, it.Note != "" ? $"“{it.Note}”" : "" }.Where(x => x != ""));
            var tags = Row(4, it.Status == "new" ? Badge("Chưa gửi", "gray") : Badge("Đã gửi " + (it.Station == "kitchen" ? "Bếp" : "Pha chế"), "warn"), it.Source == "qr" ? Badge("QR", "blue") : null);
            var info = Col(2, T(it.Name + (it.SizeName != "" ? $" ({it.SizeName})" : ""), bold: true), sub != "" ? T(sub, "muted") : null, tags);
            Control qty = closed ? T(Qty(it.Qty)) : Row(4,
                Btn("−", () => Minus(it), "small"), new TextBlock { Text = Qty(it.Qty), Width = 26, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold },
                Btn("+", () => Do(db => OrderService.SetQty(db, App.Me, _id, it.Id, it.Qty + 1)), "small"));
            var amount = T(Num((long)Math.Round(it.UnitPrice * it.Qty)), bold: true, align: HorizontalAlignment.Right);
            amount.Width = 80;
            var note = !closed && it.Status == "new" ? Btn("✎", () => NoteDialog(it), "small ghost", "Ghi chú món") : null;
            lines.Children.Add(new Border { BorderBrush = B("#F0EEE8"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 8),
                Child = Cols("*,Auto,Auto,Auto", info, qty, amount, note) });
        }
        if (_o.Items.Count == 0) lines.Children.Add(T("Chọn món bên trái để thêm vào hoá đơn", "muted"));

        var t = _o.Totals; var st = _o.Settings;
        var foot = Col(6,
            Pair($"Tạm tính ({Qty(_o.ItemCount)} món)", Money(t.Subtotal)),
            closed ? Pair("Giảm giá", t.Discount > 0 ? "−" + Money(t.Discount) : "0đ")
                : Cols("*,Auto", Btn(o.Member ? $"Giảm giá (thẻ thành viên {o.DiscountPct:0.#}%)" : o.DiscountPct > 0 || o.DiscountAmount > 0 ? $"Giảm giá ({(o.DiscountPct > 0 ? o.DiscountPct.ToString("0.#") + "%" : Num(o.DiscountAmount))})" : "Giảm giá…", () => DiscountDialog(), "small ghost"),
                    T(t.Discount > 0 ? "−" + Money(t.Discount) : "0đ")),
            t.ServiceFee > 0 ? Pair($"Phí dịch vụ ({st.ServicePct:0.#}%)", Money(t.ServiceFee)) : null,
            t.Vat > 0 ? Pair($"VAT ({st.VatPct:0.#}%)", Money(t.Vat)) : null,
            t.Rounding != 0 ? Pair("Làm tròn", (t.Rounding > 0 ? "+" : "") + Money(t.Rounding)) : null,
            Cols("*,Auto", T("Khách cần trả", bold: true), T(Money(_o.Total), size: 28, bold: true)));
        if (closed)
        {
            foot.Children.Add(Cols("*,8,*", o.Status == "paid" ? Btn("In lại hoá đơn", () => Printer.Print(this, Store.Use(db => PrintDocs.Invoice(db, _id)))) : null, null, Btn("Về sơ đồ bàn", () => Nav("tables"), "primary")));
        }
        else
        {
            var methods = new UniformGrid { Columns = 3 };
            foreach (var (k, l) in new[] { ("cash", "Tiền mặt"), ("transfer", "Chuyển khoản"), ("card", "Thẻ") })
            {
                var tb = Toggle(l, _pay == k, () => { _pay = k; DrawBill(); }); tb.Margin = new Thickness(2); tb.HorizontalAlignment = HorizontalAlignment.Stretch; tb.HorizontalContentAlignment = HorizontalAlignment.Center;
                methods.Children.Add(tb);
            }
            foot.Children.Add(methods);
            var send = Btn(_o.Unsent > 0 ? $"Gửi bếp ({_o.Unsent})" : "Gửi bếp", () => Send(), "outline big"); send.IsEnabled = _o.Unsent > 0; send.HorizontalAlignment = HorizontalAlignment.Stretch;
            var temp = Btn("In tạm tính", () => TempBill(), "big");
            foot.Children.Add(Cols("*,8,Auto", send, null, temp));
            if (App.Me.Has(Perm.Pay))
            {
                var pay = Btn("Thanh toán & in hoá đơn", () => PayDialog(), "primary big"); pay.HorizontalAlignment = HorizontalAlignment.Stretch; pay.IsEnabled = _o.Items.Count > 0;
                foot.Children.Add(pay);
            }
        }
        var footBox = new Border { Background = Soft, Padding = new Thickness(18, 14), CornerRadius = new CornerRadius(0, 0, 14, 14), BorderBrush = Line, BorderThickness = new Thickness(0, 1, 0, 0), Child = foot };
        var headBox = new Border { Padding = new Thickness(18, 16, 18, 10), BorderBrush = B("#EDEBE5"), BorderThickness = new Thickness(0, 0, 0, 1), Child = head };
        var dock = new DockPanel();
        DockPanel.SetDock(headBox, Dock.Top); DockPanel.SetDock(footBox, Dock.Bottom);
        dock.Children.Add(headBox); dock.Children.Add(footBox);
        dock.Children.Add(new ScrollViewer { Content = lines, Padding = new Thickness(18, 4) });
        _bill.Child = dock;
    }

    async Task Minus(OrderItem it)
    {
        if (it.Status != "new") { await CancelDialog(it.Id); return; }
        await Do(db => OrderService.SetQty(db, App.Me, _id, it.Id, it.Qty - 1));
    }

    async Task Send()
    {
        var (v, batch) = Store.Use(db => OrderService.Send(db, App.Me, _id));
        _o = v; DrawBill();
        Toast(this, "Đã gửi bếp");
        if (_o.Settings.AutoPrintKitchen) await Printer.Print(this, Store.Use(db => PrintDocs.Kitchen(db, _id, batch)));
    }

    async Task TempBill()
    {
        if (_o.Unsent > 0 && await Confirm(this, "Còn món chưa gửi bếp. Gửi bếp luôn rồi in tạm tính?", "Gửi bếp & in")) await Send();
        _o = Store.Use(db => OrderService.RequestBill(db, App.Me, _id)); DrawBill();
        await Printer.Print(this, Store.Use(db => PrintDocs.Invoice(db, _id, temp: true)));
    }

    // ================= Hộp thoại =================
    Task<(int? size, List<int> opts, double qty, string note)?> ChooseOptions(MenuEntry e) =>
        Dialog<(int? size, List<int> opts, double qty, string note)?>(this, e.Item.Name, close =>
        {
            int? size = e.Sizes.FirstOrDefault()?.Id; var opts = new HashSet<int>(); int n = 1;
            var sizeRow = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 }; var optRow = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
            var nText = T("1", bold: true); nText.Width = 30; nText.TextAlignment = TextAlignment.Center;
            var ok = new Button { Classes = { "primary", "big" }, HorizontalAlignment = HorizontalAlignment.Stretch };
            var note = Input("", "Ghi chú: ít ngọt, mang về…");
            void Draw()
            {
                sizeRow.Children.Clear(); optRow.Children.Clear();
                foreach (var s in e.Sizes) sizeRow.Children.Add(Toggle(s.Name + (s.Extra != 0 ? " +" + Num(s.Extra) : ""), s.Id == size, () => { size = s.Id; Draw(); }));
                foreach (var x in e.Options) optRow.Children.Add(Toggle(x.Name + (x.Extra != 0 ? " +" + Num(x.Extra) : ""), opts.Contains(x.Id), () => { if (!opts.Remove(x.Id)) opts.Add(x.Id); Draw(); }));
                nText.Text = n.ToString();
                ok.Content = "Thêm – " + Money(e.PriceFor(size, opts) * n);
            }
            ok.Click += (_, _) => close((size, opts.ToList(), n, note.Text ?? ""));
            Draw();
            return Col(14,
                e.Sizes.Count > 1 ? Field("Size", sizeRow) : null,
                e.Options.Count > 0 ? Field("Tuỳ chọn", optRow) : null,
                Field("Ghi chú", note),
                Cols("*,Auto", T("Số lượng", bold: true), Row(6, Btn("−", () => { n = Math.Max(1, n - 1); Draw(); }), nText, Btn("+", () => { n++; Draw(); }))),
                ok, Footer(Btn("Huỷ", () => close(null))));
        }, 500);

    async Task NoteDialog(OrderItem it)
    {
        var v = await Dialog<string>(this, "Ghi chú món: " + it.Name, close =>
        {
            var box = Input(it.Note);
            var quick = Wrap(8, new[] { "Ít đường", "Ít đá", "Không đá", "Không hành", "Không cay", "Mang về" }.Select(x => (Control)Btn(x, () => box.Text = string.IsNullOrEmpty(box.Text) ? x : box.Text + ", " + x, "small")).ToArray());
            return Col(12, quick, Field("Ghi chú", box), Footer(Btn("Huỷ", () => close(null)), Btn("Lưu", () => close(box.Text ?? ""), "primary")));
        }, 480);
        if (v != null) await Do(db => OrderService.SetQty(db, App.Me, _id, it.Id, it.Qty, v));
    }

    async Task InfoDialog()
    {
        var r = await Dialog<(int, string)?>(this, "Số khách & ghi chú", close =>
        {
            var g = Input(_o.Order.Guests.ToString()); var n = Input(_o.Order.Note);
            return Col(12, Field("Số khách", g), Field("Ghi chú hoá đơn", n), Footer(Btn("Huỷ", () => close(null)), Btn("Lưu", () => close(((int)ParseNum(g.Text), n.Text ?? "")), "primary")));
        }, 420);
        if (r is { } x) await Do(db => OrderService.SetInfo(db, App.Me, _id, x.Item1, x.Item2));
    }

    async Task DiscountDialog()
    {
        var o = _o.Order;
        var r = await Dialog<(bool member, double pct, long amount, string? pin)?>(this, "Giảm giá", close =>
        {
            var mem = new CheckBox { Content = $"Khách có thẻ thành viên (giảm {_o.Settings.MemberDiscountPct:0.#}%)", IsChecked = o.Member };
            var pct = Input(o.Member ? "0" : o.DiscountPct.ToString("0.#")); var amt = Input(o.DiscountAmount > 0 ? Num(o.DiscountAmount) : "", "0");
            var pin = PinBox("Mã PIN quản lý");
            return Col(12, mem, Cols("*,12,*", Field("Giảm theo %", pct), null, Field("Giảm số tiền", amt)),
                App.Me.Has(Perm.CancelSent) ? null : Field("Mã PIN quản lý (bắt buộc khi giảm tuỳ chọn)", pin),
                Footer(Btn("Bỏ giảm giá", () => close((false, 0, 0, null))), Btn("Huỷ", () => close(null)),
                    Btn("Áp dụng", () => close((mem.IsChecked == true, mem.IsChecked == true ? 0 : ParseNum(pct.Text), ParseMoney(amt.Text), pin.Text)), "primary")));
        }, 480);
        if (r is { } x) await Do(db => OrderService.Discount(db, App.Me, _id, x.member, x.pct, x.amount, x.pin));
    }

    async Task CancelDialog(int? preselect)
    {
        var items = _o.Items;
        var res = await Dialog<(bool all, List<CancelLineReq> lines, string reason, string note, string pin)?>(this, $"Huỷ món – {_o.Order.TableName} · {_o.Order.Code}", close =>
        {
            bool all = false; string reason = "";
            var rows = new List<(OrderItem it, CheckBox chk, TextBox qty)>();
            var table = new StackPanel { Spacing = 2 };
            var amount = T("−0đ", size: 20, bold: true, fg: Red);
            var pinBox = Col(6, T("Có món đã gửi bếp: cần mã PIN quản lý", bold: true), PinBox("Mã PIN quản lý"));
            var pinBorder = new Border { Background = B("#FDF3E7"), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Child = pinBox, IsVisible = false };
            var modeAll = new ToggleButton(); var modeItems = new ToggleButton();
            List<CancelLineReq> Picked() => all ? items.Select(i => new CancelLineReq(i.Id, i.Qty)).ToList()
                : rows.Where(r => r.chk.IsChecked == true).Select(r => new CancelLineReq(r.it.Id, Math.Min(r.it.Qty, ParseNum(r.qty.Text)))).Where(l => l.Qty > 0).ToList();
            void Upd()
            {
                var p = Picked();
                amount.Text = "−" + Money(p.Sum(l => (long)Math.Round(items.First(i => i.Id == l.ItemId).UnitPrice * l.Qty)));
                pinBorder.IsVisible = !App.Me.Has(Perm.CancelSent) && p.Any(l => items.First(i => i.Id == l.ItemId).Status == "sent");
                foreach (var r in rows) { r.chk.IsEnabled = !all; r.qty.IsEnabled = !all; }
                modeAll.IsChecked = all; modeItems.IsChecked = !all;
            }
            modeItems.Content = "Huỷ món đã chọn"; modeAll.Content = "Huỷ cả hoá đơn";
            modeItems.Click += (_, _) => { all = false; Upd(); }; modeAll.Click += (_, _) => { all = true; Upd(); };
            foreach (var it in items)
            {
                var chk = new CheckBox { IsChecked = preselect == it.Id };
                var q = Input(preselect == it.Id ? "1" : Qty(it.Qty), width: 64);
                chk.IsCheckedChanged += (_, _) => Upd(); q.TextChanged += (_, _) => Upd();
                rows.Add((it, chk, q));
                table.Children.Add(new Border { BorderBrush = B("#F0EEE8"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 4),
                    Child = Cols("Auto,*,Auto,Auto,Auto", chk, T(it.Name + (it.SizeName != "" ? $" ({it.SizeName})" : "")), it.Status == "sent" ? Badge("Đã gửi bếp", "warn") : Badge("Chưa gửi", "gray"),
                        Row(4, q, T("/ " + Qty(it.Qty), "muted")), T(Num(it.UnitPrice), align: HorizontalAlignment.Right)) });
            }
            var reasons = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
            void DrawReasons() { reasons.Children.Clear(); foreach (var x in Reasons) reasons.Children.Add(Toggle(x, reason == x, () => { reason = x; DrawReasons(); })); }
            DrawReasons();
            var note = Input("", "Ghi chú thêm");
            Upd();
            return Col(12, new UniformGrid { Columns = 2, Children = { modeItems, modeAll } }, Card(table, 8), Field("Lý do huỷ (bắt buộc)", reasons), note, pinBorder,
                Cols("Auto,12,*,Auto", T("Tổng tiền bị huỷ"), null, amount, Row(8, Btn("Quay lại", () => close(null)), Btn("Xác nhận huỷ", () =>
                {
                    if (reason == "") { Toast(this, "Chọn lý do huỷ", true); return; }
                    var p = Picked(); if (!all && p.Count == 0) { Toast(this, "Chọn món cần huỷ", true); return; }
                    close((all, p, reason, note.Text ?? "", (pinBox.Children[1] as TextBox)!.Text ?? ""));
                }, "dangerfill big"))));
        }, 780);
        if (res is not { } r) return;
        try
        {
            var c = Store.Use(db => OrderService.Cancel(db, App.Me, _id, r.lines, r.all, r.reason, r.note, r.pin));
            if (c.CancelLogId is int logId) await Printer.Print(this, Store.Use(db => PrintDocs.CancelTicket(db, logId)));
            Toast(this, "Đã huỷ");
            if (c.Closed) { Nav("tables"); return; }
            _o = c.Order; DrawBill();
        }
        catch (BusinessException e) { await Message(this, e.Message, "Không huỷ được"); }
    }

    async Task<int?> PickTable(string title, bool allowTakeaway, Func<List<CancelLineReq>>? getLines = null, Control? top = null)
    {
        var map = Store.Use(OrderService.Map);
        var areas = map.Areas.ToDictionary(a => a.Id, a => a.Name);
        return await Dialog<int?>(this, title, close =>
        {
            var wrap = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
            if (allowTakeaway) wrap.Children.Add(Btn("Mang về (đơn mới)", () => close(0)));
            foreach (var t in map.Tables.Where(t => t.Table.Id != _o.Order.TableId))
            {
                var b = new Button { Width = 130, Height = 64, Content = Col(0, T(t.Table.Name, bold: true, fg: t.Status == "busy" ? Brushes.White : Ink), T(areas.GetValueOrDefault(t.Table.AreaId, "") + (t.Order != null ? " · " + Money(t.Order.Total) : ""), size: 12, fg: t.Status == "busy" ? Brushes.White : Muted)),
                    Background = t.Status == "busy" ? Green : t.Status == "res" ? BlueL : t.Status == "pay" ? Amber : Brushes.White, HorizontalContentAlignment = HorizontalAlignment.Left };
                b.Click += (_, _) => close(t.Table.Id);
                wrap.Children.Add(b);
            }
            return Col(12, top, T(allowTakeaway ? "Chọn bàn nhận các món tách ra:" : "Chọn bàn trống để chuyển, hoặc bàn đang có khách để GỘP hoá đơn.", "muted"), wrap, Footer(Btn("Huỷ", () => close(null))));
        }, 760);
    }

    async Task MoveDialog()
    {
        var target = await PickTable("Chuyển / gộp bàn", false);
        if (target is not int tid) return;
        try
        {
            var (orderId, merged) = Store.Use(db => OrderService.Move(db, App.Me, _id, tid));
            Toast(this, merged ? "Đã gộp bàn" : "Đã chuyển bàn");
            Nav("order", orderId);
        }
        catch (BusinessException e) { await Message(this, e.Message); }
    }

    async Task SplitDialog()
    {
        var rows = new List<(OrderItem it, CheckBox chk, TextBox qty)>();
        var list = new StackPanel { Spacing = 2 };
        foreach (var it in _o.Items)
        {
            var chk = new CheckBox(); var q = Input(Qty(it.Qty), width: 64);
            rows.Add((it, chk, q));
            list.Children.Add(Cols("Auto,*,Auto", chk, T(it.Name + (it.SizeName != "" ? $" ({it.SizeName})" : "")), Row(4, q, T("/ " + Qty(it.Qty), "muted"))));
        }
        var target = await PickTable("Tách món sang bàn khác", true, null, Card(list, 10));
        if (target is not int tid) return;
        var lines = rows.Where(r => r.chk.IsChecked == true).Select(r => new CancelLineReq(r.it.Id, ParseNum(r.qty.Text))).ToList();
        try
        {
            var newId = Store.Use(db => OrderService.Split(db, App.Me, _id, lines, tid == 0 ? null : tid));
            Toast(this, "Đã tách món");
            var still = Store.Use(db => db.Orders.Find(_id)!.Status == "open");
            if (still) Load(); else Nav("order", newId);
        }
        catch (BusinessException e) { await Message(this, e.Message); }
    }

    async Task PayDialog()
    {
        if (_o.Unsent > 0 && !await Confirm(this, "Còn món chưa gửi bếp. Vẫn thanh toán (các món này coi như đã phục vụ)?", "Vẫn thanh toán")) return;
        var total = _o.Total;
        var s = _o.Settings;
        var res = await Dialog<(string method, long given)?>(this, "Thanh toán · " + _o.Order.TableName, close =>
        {
            var method = _pay;
            var body = new StackPanel { Spacing = 12 };
            var given = Input(Num(total));
            var change = T("0đ", size: 26, bold: true);
            void Upd() { var g = ParseMoney(given.Text); change.Text = g >= total ? Money(g - total) : "Chưa đủ " + Money(total - g); change.Foreground = g >= total ? Ink : Red; }
            given.TextChanged += (_, _) => Upd();
            void Draw()
            {
                body.Children.Clear();
                body.Children.Add(Cols("*,Auto", T("Khách cần trả", bold: true, size: 16), T(Money(total), size: 30, bold: true)));
                var m = new UniformGrid { Columns = 3 };
                foreach (var (k, l) in new[] { ("cash", "Tiền mặt"), ("transfer", "Chuyển khoản QR"), ("card", "Thẻ") })
                { var tb = Toggle(l, method == k, () => { method = k; Draw(); }); tb.Margin = new Thickness(2); tb.HorizontalAlignment = HorizontalAlignment.Stretch; tb.HorizontalContentAlignment = HorizontalAlignment.Center; m.Children.Add(tb); }
                body.Children.Add(m);
                if (method == "cash")
                {
                    var quick = new[] { total, Up(total, 10000), Up(total, 50000), Up(total, 100000), Up(total, 500000) }.Distinct().Where(v => v >= total).Take(5);
                    body.Children.Add(Field("Tiền khách đưa", given));
                    body.Children.Add(Wrap(8, quick.Select(v => (Control)Btn(Num(v), () => { given.Text = Num(v); })).ToArray()));
                    body.Children.Add(Cols("*,Auto", T("Tiền thối lại", bold: true), change));
                    Upd();
                }
                else if (method == "transfer")
                {
                    var payload = Qr.VietQrForSettings(s, total, $"{_o.Order.Code} {_o.Order.TableName}");
                    body.Children.Add(payload == null ? Note("Chưa cài tài khoản ngân hàng (Cài đặt quán → Thanh toán chuyển khoản) nên chưa hiện được mã QR.", "warn")
                        : Col(6, new Border { HorizontalAlignment = HorizontalAlignment.Center, Child = QrImage(payload, 230) }, T($"{s.BankName} · {s.BankAccount} · {s.BankOwner}", align: HorizontalAlignment.Center),
                            T("Khách quét bằng app ngân hàng, số tiền tự điền. Kiểm tra tiền đã vào tài khoản rồi bấm xác nhận.", "muted", align: HorizontalAlignment.Center)));
                }
                body.Children.Add(Footer(Btn("Quay lại", () => close(null)), Btn("Xác nhận đã thu & in hoá đơn", () =>
                {
                    if (method == "cash" && ParseMoney(given.Text) < total) { Toast(this, "Tiền khách đưa chưa đủ", true); return; }
                    close((method, method == "cash" ? ParseMoney(given.Text) : 0));
                }, "primary big")));
            }
            Draw();
            return body;
        }, 520);
        if (res is not { } r) return;
        try
        {
            var p = Store.Use(db => OrderService.Pay(db, App.Me, _id, r.method, r.given));
            _pay = r.method;
            await Printer.Print(this, Store.Use(db => PrintDocs.Invoice(db, _id)));
            Toast(this, r.method == "cash" && p.Change > 0 ? $"Đã thanh toán · thối lại {Money(p.Change)}" : "Đã thanh toán");
            Nav("tables");
        }
        catch (BusinessException e) { await Message(this, e.Message, "Không thanh toán được"); }
    }

    static long Up(long v, long step) => (long)Math.Ceiling(v / (double)step) * step;
}
