using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using QuanLyQuan.App.Views;
using QuanLyQuan.Data;
using QuanLyQuan.Services;
using static QuanLyQuan.App.Ui;

namespace QuanLyQuan.App;

public interface IPage
{
    string Title { get; }
    void OnHidden() { }
}

/// <summary>Cửa sổ chính: menu trái + màn hình đang mở.</summary>
public sealed class MainWindow : Window
{
    public event Action? LoggedOut;
    public bool LoggingOut { get; private set; }
    public ContentControl PageHost { get; } = new();
    public string CurrentKey { get; private set; } = "";
    readonly StackPanel _nav = new() { Spacing = 2 };
    readonly Dictionary<string, Button> _navButtons = new();
    readonly Border _toast = new() { IsVisible = false, CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 10), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 24) };
    readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(4) };
    readonly HashSet<int> _seenPhone = new();
    bool _firstPoll = true;
    IPage? _page;

    record NavItem(string Key, string Text, int Perm, bool Sub = false, string? Section = null);
    static readonly NavItem[] Items =
    {
        new("tables", "Sơ đồ bàn", 0), new("reservations", "Đặt bàn", 0), new("invoices", "Hoá đơn", 0),
        new("menu", "Thực đơn & giá", Perm.EditMenu, Section: "QUẢN TRỊ"),
        new("inventory", "Nguyên liệu", Perm.Admin), new("recipes", "Định lượng món", Perm.EditMenu, true),
        new("usage", "Sản lượng hôm nay", Perm.ViewReports, true), new("forecast", "Dự trù ngày mai", Perm.ViewReports, true),
        new("reports", "Báo cáo doanh thu", Perm.ViewReports), new("profit", "Lợi nhuận", Perm.ViewReports), new("expenses", "Sổ chi phí", Perm.Admin, true),
        new("staff", "Nhân viên", Perm.Admin), new("settings", "Cài đặt quán", Perm.Admin),
    };

    public MainWindow()
    {
        Title = "Quản Lý Quán";
        Width = 1400; Height = 880; MinWidth = 1000; MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowState = WindowState.Maximized;
        try { Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://QuanLyQuan/Assets/app.ico"))); } catch { }
        var shop = Store.Use(db => db.GetSettings().ShopName);
        Title = "Quản Lý Quán – " + shop;

        string? lastSection = null;
        foreach (var it in Items)
        {
            if (it.Perm != 0 && !App.Me.Has(it.Perm)) continue;
            if (it.Section != null && it.Section != lastSection)
            {
                _nav.Children.Add(new TextBlock { Text = it.Section, FontSize = 11, FontWeight = FontWeight.Bold, Foreground = B("#B5B2A8"), Margin = new Thickness(12, 14, 0, 4) });
                lastSection = it.Section;
            }
            var b = new Button { Content = it.Text, Tag = it.Key };
            b.Classes.Add("navitem"); if (it.Sub) b.Classes.Add("sub");
            b.Click += (_, _) => Navigate(it.Key);
            _navButtons[it.Key] = b;
            _nav.Children.Add(b);
        }
        var me = Col(6,
            new TextBlock { Text = $"Đăng nhập: {App.Me.Name}", Foreground = Brushes.White, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = App.Me.Role, Foreground = B("#B5B2A8"), FontSize = 12 },
            NavBtn("Chấm công vào / ra ca", () => ClockDialog()),
            NavBtn("Đăng xuất", () => { LoggingOut = true; _poll.Stop(); Close(); LoggedOut?.Invoke(); }));
        var navDock = new DockPanel { Margin = new Thickness(12, 18) };
        var shopText = new TextBlock { Text = shop, FontSize = 18, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 0, 14) };
        DockPanel.SetDock(shopText, Dock.Top); DockPanel.SetDock(me, Dock.Bottom);
        navDock.Children.Add(shopText); navDock.Children.Add(me);
        navDock.Children.Add(new ScrollViewer { Content = _nav });
        var nav = new Border { Width = 220, Child = navDock }; nav.Classes.Add("nav");

        var body = new DockPanel();
        DockPanel.SetDock(nav, Dock.Left);
        body.Children.Add(nav);
        body.Children.Add(new Border { Padding = new Thickness(20, 16), Child = PageHost });
        var root = new Grid(); root.Children.Add(body); root.Children.Add(_toast);
        Content = root;
        _toastTimer.Tick += (_, _) => { _toast.IsVisible = false; _toastTimer.Stop(); };
        _poll.Tick += (_, _) => Poll();
        Opened += (_, _) => { Navigate("tables"); Poll(); _poll.Start(); if (App.PhoneError != "") ShowToast(App.PhoneError, true); };
        Closed += (_, _) => _poll.Stop();
    }

    static Button NavBtn(string text, Action a)
    {
        var b = new Button { Content = text, Background = B("#2C2B28"), Foreground = B("#EDEBE5"), BorderThickness = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 13 };
        b.Click += (_, _) => a();
        return b;
    }

    public void Navigate(string key, object? arg = null)
    {
        try
        {
            _page?.OnHidden();
            Control view = key switch
            {
                "tables" => new TablesView(),
                "order" => new OrderView((int)arg!),
                "reservations" => new ReservationsView(arg as DateTime?),
                "invoices" => new InvoicesView(),
                "menu" => new MenuView(),
                "inventory" => new InventoryView(arg as string),
                "recipes" => new RecipesView(arg as int?),
                "usage" => new UsageView(),
                "forecast" => new ForecastView(),
                "reports" => new ReportsView(),
                "profit" => new ProfitView(),
                "expenses" => new ExpensesView(),
                "staff" => new StaffView(),
                "settings" => new SettingsView(),
                _ => new TablesView(),
            };
            _page = view as IPage;
            PageHost.Content = view;
            CurrentKey = key;
            var navKey = key == "order" ? "tables" : key;
            foreach (var (k, b) in _navButtons) b.Classes.Set("on", k == navKey);
        }
        catch (BusinessException e) { ShowToast(e.Message, true); }
    }

    public void ShowToast(string text, bool error = false)
    {
        _toast.Background = error ? Red : Ink;
        _toast.Child = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 15, TextWrapping = TextWrapping.Wrap, MaxWidth = 700 };
        _toast.IsVisible = true;
        _toastTimer.Stop(); _toastTimer.Start();
    }

    /// <summary>Kiểm tra order điện thoại mới / khách gọi nhân viên / đặt bàn chờ xác nhận.</summary>
    void Poll()
    {
        try
        {
            var (pending, resv) = Store.Use(db => (db.MobileOrders.Where(m => m.Status == "pending").Select(m => m.Id).ToList(), BookingService.PendingCount(db)));
            var calls = Server.PhoneServer.Bell.All().Count();
            var fresh = pending.Where(id => !_seenPhone.Contains(id)).ToList();
            foreach (var id in fresh) _seenPhone.Add(id);
            if (fresh.Count > 0 && !_firstPoll) { Beep(); ShowToast($"Có {fresh.Count} order mới từ điện thoại"); }
            _firstPoll = false;
            if (_navButtons.TryGetValue("tables", out var t)) t.Content = pending.Count + calls > 0 ? $"Sơ đồ bàn   ({pending.Count + calls} mới)" : "Sơ đồ bàn";
            if (_navButtons.TryGetValue("reservations", out var r)) r.Content = resv > 0 ? $"Đặt bàn   ({resv} chờ)" : "Đặt bàn";
            if (_page is TablesView tv) tv.Reload();
        }
        catch (Exception e) { App.LogError(e); }
    }

    public static void Beep()
    {
        try { if (OperatingSystem.IsWindows()) { Console.Beep(880, 180); Console.Beep(880, 180); } } catch { }
    }

    async void ClockDialog()
    {
        await Dialog<bool>(this, "Chấm công", close =>
        {
            var pin = PinBox();
            var msg = T("", size: 13);
            void Go(bool isIn)
            {
                try { ShowToast(Store.Use(db => StaffService.Clock(db, pin.Text ?? "", isIn))); close(true); }
                catch (BusinessException e) { msg.Text = e.Message; msg.Foreground = Red; }
            }
            return Col(12, T("Nhân viên nhập mã PIN của mình rồi chọn Vào ca hoặc Ra ca.", "muted"), Field("Mã PIN", pin), msg,
                Footer(Btn("Vào ca", () => Go(true)), Btn("Ra ca", () => Go(false), "primary")));
        }, 420);
    }
}
