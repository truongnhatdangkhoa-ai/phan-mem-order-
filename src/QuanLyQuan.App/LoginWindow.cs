using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using QuanLyQuan.Data;
using QuanLyQuan.Services;
using static QuanLyQuan.App.Ui;

namespace QuanLyQuan.App;

/// <summary>Đăng nhập bằng mã PIN + chấm công vào/ra ca.</summary>
public sealed class LoginWindow : Window
{
    public event Action<Staff>? LoggedIn;
    string _pin = "";
    readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, Height = 20 };
    readonly TextBlock _msg = new() { HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, FontSize = 13 };

    public LoginWindow()
    {
        Title = "Quản Lý Quán – Đăng nhập";
        Width = 460; Height = 720; CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Ink;
        Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://QuanLyQuan/Assets/app.ico")));
        var shop = Store.Use(db => db.GetSettings().ShopName);

        var pad = new UniformGrid { Columns = 3, Rows = 4 };
        foreach (var k in new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "⌫", "0", "Vào" })
        {
            var b = new Button { Content = k, Height = 64, FontSize = k == "Vào" ? 18 : 24, Margin = new Thickness(5), HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(14) };
            if (k == "Vào") b.Classes.Add("primary");
            b.Click += (_, _) => Press(k);
            pad.Children.Add(b);
        }
        var cin = Btn("Vào ca", () => Clock(true)); cin.HorizontalAlignment = HorizontalAlignment.Stretch;
        var cout = Btn("Ra ca", () => Clock(false)); cout.HorizontalAlignment = HorizontalAlignment.Stretch;
        var addr = App.PhoneError != "" ? App.PhoneError : $"Điện thoại khách: {Net.BaseUrl(Store.Use(db => db.GetSettings()))}";
        var box = Col(14,
            new Image { Source = new Avalonia.Media.Imaging.Bitmap(Avalonia.Platform.AssetLoader.Open(new Uri("avares://QuanLyQuan/Assets/logo.png"))), Width = 56, Height = 56, HorizontalAlignment = HorizontalAlignment.Center },
            T(shop, size: 22, bold: true, align: HorizontalAlignment.Center),
            T("Nhập mã PIN nhân viên", "muted", align: HorizontalAlignment.Center),
            _dots, pad,
            Cols("*,10,*", cin, null, cout),
            _msg,
            T("Lần đầu dùng: PIN chủ quán là 1234 – hãy đổi trong mục Nhân viên.", "muted", size: 12, align: HorizontalAlignment.Center),
            T(addr, "muted", size: 11, align: HorizontalAlignment.Center));
        Content = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(20), Padding = new Thickness(26), Margin = new Thickness(24), VerticalAlignment = VerticalAlignment.Center, Child = box };
        KeyDown += (_, e) =>
        {
            if (e.Key >= Key.D0 && e.Key <= Key.D9) Press(((int)(e.Key - Key.D0)).ToString());
            else if (e.Key >= Key.NumPad0 && e.Key <= Key.NumPad9) Press(((int)(e.Key - Key.NumPad0)).ToString());
            else if (e.Key == Key.Back) Press("⌫");
            else if (e.Key == Key.Enter) Press("Vào");
        };
        Draw();
    }

    void Draw()
    {
        _dots.Children.Clear();
        for (int i = 0; i < Math.Max(4, _pin.Length); i++)
            _dots.Children.Add(new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), BorderBrush = Ink, BorderThickness = new Thickness(2), Background = i < _pin.Length ? Ink : Brushes.Transparent });
    }

    void Show(string text, bool err) { _msg.Text = text; _msg.Foreground = err ? Red : GreenD; }

    void Press(string k)
    {
        if (k == "⌫") { if (_pin.Length > 0) _pin = _pin[..^1]; }
        else if (k == "Vào")
        {
            if (_pin == "") return;
            try
            {
                var staff = Store.Use(db => StaffService.Login(db, _pin));
                _pin = ""; Draw();
                LoggedIn?.Invoke(staff);
                return;
            }
            catch (BusinessException e) { Show(e.Message, true); _pin = ""; }
        }
        else if (_pin.Length < 8) _pin += k;
        Draw();
    }

    void Clock(bool isIn)
    {
        if (_pin == "") { Show("Nhập mã PIN trước rồi bấm Vào ca / Ra ca", true); return; }
        try { Show(Store.Use(db => StaffService.Clock(db, _pin, isIn)), false); }
        catch (BusinessException e) { Show(e.Message, true); }
        _pin = ""; Draw();
    }
}
