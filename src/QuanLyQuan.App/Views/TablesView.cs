using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using QuanLyQuan.App.Printing;
using QuanLyQuan.Data;
using QuanLyQuan.Services;
using static QuanLyQuan.App.Ui;

namespace QuanLyQuan.App.Views;

/// <summary>Sơ đồ bàn theo khu vực + cột "Order từ điện thoại".</summary>
public sealed class TablesView : UserControl, IPage
{
    public string Title => "Sơ đồ bàn";
    static int? _area;  // nhớ khu vực đang xem
    readonly WrapPanel _tabs = new() { ItemSpacing = 4, LineSpacing = 4 };
    readonly WrapPanel _legend = new() { ItemSpacing = 14, LineSpacing = 4, VerticalAlignment = VerticalAlignment.Center };
    readonly WrapPanel _map = new() { ItemSpacing = 14, LineSpacing = 14 };
    readonly StackPanel _phone = new() { Spacing = 10 };
    TableMap? _data;
    string _phoneSig = "", _mapSig = "";

    public TablesView()
    {
        var head = Col(10, Row(14, T("Sơ đồ bàn", "title"), _tabs), _legend);
        var left = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        left.Children.Add(head);
        left.Children.Add(new ScrollViewer { Content = _map, Margin = new Thickness(0, 14, 0, 0) });
        var side = Card(new ScrollViewer { Content = _phone }, 16);
        side.Width = 350; side.Margin = new Thickness(16, 0, 0, 0);
        var root = new DockPanel();
        DockPanel.SetDock(side, Dock.Right);
        root.Children.Add(side); root.Children.Add(left);
        Content = root;
        Reload();
    }

    public void Reload()
    {
        try
        {
            _data = Store.Use(OrderService.Map);
            var sig = string.Join("|", _data.Tables.Select(t => $"{t.Table.Id}{t.Status}{t.Order?.Total}{t.Order?.Minutes}{t.Order?.Unsent}{t.Reservation?.Id}")) + "#" + string.Join(",", _data.Takeaway.Select(o => o.OrderId + ":" + o.Total));
            if (sig != _mapSig) { _mapSig = sig; DrawMap(); }
            DrawPhone();
        }
        catch (Exception e) { App.LogError(e); }
    }

    void DrawMap()
    {
        var d = _data!;
        if (_area == null || (_area != -1 && !d.Areas.Any(a => a.Id == _area))) _area = d.Areas.FirstOrDefault()?.Id ?? -1;
        _tabs.Children.Clear();
        foreach (var a in d.Areas) _tabs.Children.Add(Toggle(a.Name, _area == a.Id, () => { _area = a.Id; DrawMap(); }));
        _tabs.Children.Add(Toggle(d.Takeaway.Count > 0 ? $"Mang về ({d.Takeaway.Count})" : "Mang về", _area == -1, () => { _area = -1; DrawMap(); }));
        int Cnt(string s) => d.Tables.Count(t => t.Status == s);
        _legend.Children.Clear();
        foreach (var (bg, border, label) in new[] { (Brushes.White as IBrush, B("#B5B2A8"), $"Trống ({Cnt("free")})"), (BlueL, Blue, $"Đặt trước ({Cnt("res")})"), (Green, Green, $"Có khách ({Cnt("busy")})"), (Amber, Amber, $"Chờ tính tiền ({Cnt("pay")})") })
            _legend.Children.Add(Row(6, new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), Background = bg, BorderBrush = border, BorderThickness = new Thickness(1.5) }, T(label, size: 13, fg: Muted)));

        _map.Children.Clear();
        if (_area == -1)
        {
            _map.Children.Add(Tile("+ Đơn mang về", "", "", Brushes.White, Ink, B("#B5B2A8"), () => Open(null)));
            foreach (var o in d.Takeaway)
                _map.Children.Add(Tile(o.TableName, $"{Qty(o.ItemCount)} món · {Mins(o.Minutes)}", Money(o.Total), o.PrintRequested ? Amber : Green, o.PrintRequested ? Ink : Brushes.White, null, () => Go(o.OrderId)));
            return;
        }
        var list = d.Tables.Where(t => t.Table.AreaId == _area).ToList();
        if (list.Count == 0) { _map.Children.Add(T("Khu vực này chưa có bàn. Thêm bàn trong Cài đặt quán.", "muted")); return; }
        foreach (var t in list)
        {
            var o = t.Order; var r = t.Reservation;
            var info = o != null ? $"{(o.Guests > 0 ? o.Guests + " khách · " : "")}{Mins(o.Minutes)}{(o.Unsent > 0 ? $" · {o.Unsent} món chưa gửi" : "")}"
                : r != null ? $"{r.Time:HH:mm} · {r.Name} · {r.People} người" : $"{t.Table.Seats} chỗ";
            var (bg, fg, border) = t.Status switch
            {
                "busy" => (Green as IBrush, Brushes.White as IBrush, (IBrush?)null),
                "pay" => (Amber, Ink, null),
                "res" => (BlueL, Ink, Blue),
                _ => (Brushes.White, Ink, B("#D6D3CA")),
            };
            var label = t.Status switch { "busy" => "Có khách", "pay" => "Chờ tính tiền", "res" => "Đặt trước", _ => "Trống" };
            var tile = Tile(t.Table.Name, info, o != null ? Money(o.Total) : "", bg, fg, border, () => ClickTable(t), label, t.Status);
            _map.Children.Add(tile);
        }
    }

    static string Mins(int m) => m < 60 ? $"{m} phút" : $"{m / 60} giờ {m % 60}";

    static Button Tile(string name, string info, string total, IBrush bg, IBrush fg, IBrush? border, Action click, string? badge = null, string status = "")
    {
        var top = new DockPanel();
        if (badge != null)
        {
            var bk = status switch { "busy" => "okwhite", "res" => "blue", "pay" => "dark", _ => "gray" };
            var bd = bk == "okwhite" ? new Border { Background = Brushes.White, CornerRadius = new CornerRadius(99), Padding = new Thickness(9, 2), Child = new TextBlock { Text = badge, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = GreenD } } : Badge(badge, bk);
            DockPanel.SetDock(bd, Dock.Right); top.Children.Add(bd);
        }
        top.Children.Add(new TextBlock { Text = name, FontSize = 19, FontWeight = FontWeight.Bold, Foreground = fg, TextWrapping = TextWrapping.Wrap });
        var content = new DockPanel { LastChildFill = false };
        var tot = new TextBlock { Text = total, FontSize = 17, FontWeight = FontWeight.Bold, Foreground = fg };
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(tot, Dock.Bottom);
        content.Children.Add(top);
        content.Children.Add(tot);
        var inf = new TextBlock { Text = info, FontSize = 13, Foreground = fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        DockPanel.SetDock(inf, Dock.Top); content.Children.Insert(1, inf);
        var b = new Button { Width = 190, Height = 132, Background = bg, BorderBrush = border ?? bg, BorderThickness = new Thickness(border == Blue ? 2 : 1), CornerRadius = new CornerRadius(14),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(14), Content = content };
        b.Click += (_, _) => click();
        return b;
    }

    void Go(int orderId) => (Owner(this) as MainWindow)?.Navigate("order", orderId);

    void Open(int? tableId)
    {
        if (!App.Me.Has(Perm.Order)) { Toast(this, "Bạn không có quyền mở bàn", true); return; }
        var o = Store.Use(db => OrderService.OpenForTable(db, tableId, 0, App.Me.Name));
        Go(o.Id);
    }

    async void ClickTable(TableTile t)
    {
        if (t.Order != null) { Go(t.Order.OrderId); return; }
        if (t.Reservation is { } r)
        {
            var ans = await Dialog<string>(this, t.Table.Name + " đã được đặt trước", close => Col(14,
                T($"{r.Time:HH:mm} · {r.Name} · {r.People} người ({r.Code})", bold: true),
                Footer(Btn("Huỷ", () => close(null)), Btn("Khách khác ngồi", () => close("other")), Btn("Khách đặt đã đến", () => close("arr"), "primary"))), 520);
            if (ans == null) return;
            if (ans == "arr")
            {
                try { Go(Store.Use(db => BookingService.Arrive(db, App.Me, r.Id))); } catch (BusinessException e) { await Message(this, e.Message); }
                return;
            }
        }
        Open(t.Table.Id);
    }

    void DrawPhone()
    {
        var inbox = Store.Use(OrderService.PhoneInbox);
        var calls = Server.PhoneServer.Bell.All().ToList();
        var sig = string.Join(",", inbox.Select(i => i.Order.Id + i.Order.Status)) + "#" + string.Join(",", calls.Select(c => c.Id));
        if (sig == _phoneSig) return;
        _phoneSig = sig;
        var pend = inbox.Where(i => i.Order.Status == "pending").ToList();
        var rest = inbox.Where(i => i.Order.Status != "pending").Take(6).ToList();
        _phone.Children.Clear();
        var h = new DockPanel();
        if (pend.Count > 0) { var bd = new Border { Background = B("#C2410C"), CornerRadius = new CornerRadius(99), Padding = new Thickness(10, 2), Child = new TextBlock { Text = $"{pend.Count} mới", Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = 13 } }; DockPanel.SetDock(bd, Dock.Right); h.Children.Add(bd); }
        h.Children.Add(T("Order từ điện thoại", "section"));
        _phone.Children.Add(h);
        _phone.Children.Add(T("Khách quét QR trên bàn và tự gọi món. Xác nhận để gửi xuống bếp.", "muted"));
        foreach (var c in calls)
            _phone.Children.Add(new Border { Background = AmberL, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8),
                Child = Cols("*,Auto", T($"{c.TableName} gọi nhân viên {c.Time:HH:mm}{(c.Note != "" ? " – " + c.Note : "")}", bold: true, size: 13), Btn("Đã xử lý", () => { Server.PhoneServer.Bell.Done(c.Id); _phoneSig = ""; DrawPhone(); }, "small")) });
        foreach (var p in pend)
        {
            var o = p.Order;
            var lines = string.Join("\n", p.Lines.Select(l => $"{Qty(l.Qty)} × {l.Name}{(l.Size != "" ? $" ({l.Size})" : "")}{(l.Options != "" ? " – " + l.Options : "")}{(l.Note != "" ? $" “{l.Note}”" : "")}"));
            var box = Col(6, Pair(o.TableName, Ago(o.CreatedAt), true), T(lines, size: 13),
                o.Note != "" ? T("Ghi chú: " + o.Note, size: 13) : null,
                Pair(o.PayPref == "transfer" ? "Khách muốn chuyển khoản" : "Trả tại quầy", Money(o.Total), false, 13),
                App.Me.Has(Perm.Order) ? Cols("*,8,Auto", Btn("Xác nhận", () => Accept(o.Id), "primary"), null, Btn("Từ chối", () => Reject(o.Id))) : null);
            _phone.Children.Add(new Border { BorderBrush = B("#C2410C"), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(12), Padding = new Thickness(12), Child = box });
        }
        if (pend.Count == 0 && calls.Count == 0) _phone.Children.Add(T("Chưa có order mới.", "muted"));
        foreach (var p in rest)
        {
            var st = p.Order.Status switch { "accepted" => "Đã xác nhận", "rejected" => "Đã từ chối", "cancelled" => "Khách đã huỷ", _ => "Đã xong" };
            _phone.Children.Add(new Border { BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8),
                Child = Col(2, Pair(p.Order.TableName, st, true, 13, p.Order.Status is "accepted" or "done" ? GreenD : Red), T($"{p.Lines.Count} món · {Ago(p.Order.CreatedAt)}{(p.Order.Reason != "" && p.Order.Status != "accepted" ? " · " + p.Order.Reason : "")}", "muted")) });
        }
    }

    static string Ago(DateTime t) { var m = (int)(DateTime.Now - t).TotalMinutes; return m < 1 ? "vừa xong" : m < 60 ? $"{m} phút" : t.ToString("HH:mm"); }

    async Task Accept(int id)
    {
        var (orderId, batch) = Store.Use(db => OrderService.AcceptMobile(db, id, App.Me.Name));
        Toast(this, "Đã xác nhận, gửi phiếu xuống bếp");
        var s = Store.Use(db => db.GetSettings());
        if (s.AutoPrintKitchen) await Printer.Print(this, Store.Use(db => PrintDocs.Kitchen(db, orderId, batch)));
        _phoneSig = ""; Reload();
    }

    async Task Reject(int id)
    {
        var reason = await Dialog<string>(this, "Từ chối order", close => Col(12, Wrap(8, new[] { "Hết món", "Quán sắp đóng cửa", "Gọi nhầm bàn", "Khác" }.Select(x => (Control)Btn(x, () => close(x))).ToArray()), Footer(Btn("Quay lại", () => close(null)))), 460);
        if (reason == null) return;
        Store.Use(db => OrderService.RejectMobile(db, id, reason));
        _phoneSig = ""; Reload();
    }
}
