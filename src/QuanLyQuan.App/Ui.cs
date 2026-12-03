using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using QuanLyQuan.Services;

namespace QuanLyQuan.App;

/// <summary>Cột của bảng: tiêu đề, lấy chữ, căn phải (số), độ rộng, đậm, màu.</summary>
public record Col<T>(string Header, Func<T, string> Get, bool Right = false, double Width = 0, bool Bold = false, Func<T, IBrush?>? Color = null);

/// <summary>Tiện ích dựng giao diện bằng code, hộp thoại, định dạng số.</summary>
public static class Ui
{
    public static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    static readonly Dictionary<string, IBrush> _brushes = new();
    public static IBrush B(string hex) { if (!_brushes.TryGetValue(hex, out var b)) _brushes[hex] = b = new SolidColorBrush(Color.Parse(hex)); return b; }

    public static readonly IBrush Green = B("#1E6B52"), GreenD = B("#154D3B"), GreenL = B("#E7F1EC"), Red = B("#9A3412"), RedL = B("#FDEBD3"),
        Amber = B("#F2B84B"), AmberL = B("#FCEFCF"), Blue = B("#2F5DA8"), BlueL = B("#EAF0FA"), Ink = B("#1C1B19"), Muted = B("#5C5A54"), Line = B("#E0DED7"), Soft = B("#FAFAF7"), Bg = B("#F4F3EF");

    public static string Money(long v) => Calc.Money(v);
    public static string Num(long v) => Calc.Num(v);
    public static string Qty(double v) => Calc.Qty(v);
    public static string Pct(double v) => v.ToString("0.#", Vi) + "%";
    public static string Day(DateTime d) => $"{Reports.DayName(d)}, {d:dd/MM/yyyy}";

    public static long ParseMoney(string? s) { var d = new string((s ?? "").Where(c => char.IsDigit(c) || c == '-').ToArray()); return long.TryParse(d, out var v) ? v : 0; }
    public static double ParseNum(string? s)
    {
        var t = (s ?? "").Trim().Replace(" ", "");
        if (t == "") return 0;
        if (t.Contains(',') && !t.Contains('.')) t = t.Replace(',', '.');
        else t = t.Replace(",", "");
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    // ---------------- Dựng control ----------------
    public static TextBlock T(string text, string? cls = null, double size = 0, bool bold = false, IBrush? fg = null, bool wrap = true, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var t = new TextBlock { Text = text, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center };
        if (cls != null) foreach (var c in cls.Split(' ')) t.Classes.Add(c);
        if (size > 0) t.FontSize = size;
        if (bold) t.FontWeight = FontWeight.Bold;
        if (fg != null) t.Foreground = fg;
        return t;
    }

    public static Button Btn(string text, Func<Task> onClick, string? cls = null, string? tip = null)
    {
        var b = new Button { Content = text };
        if (cls != null) foreach (var c in cls.Split(' ')) b.Classes.Add(c);
        if (tip != null) ToolTip.SetTip(b, tip);
        b.Click += async (_, _) =>
        {
            if (!b.IsEnabled) return;
            b.IsEnabled = false;
            try { await onClick(); }
            catch (BusinessException e) { await Message(b, e.Message, "Không thực hiện được"); }
            catch (Exception e) { App.LogError(e); await Message(b, e.Message, "Lỗi"); }
            finally { b.IsEnabled = true; }
        };
        return b;
    }
    public static Button Btn(string text, Action onClick, string? cls = null, string? tip = null) => Btn(text, () => { onClick(); return Task.CompletedTask; }, cls, tip);

    public static ToggleButton Toggle(string text, bool on, Action onClick, string? cls = null)
    {
        var b = new ToggleButton { Content = text, IsChecked = on };
        if (cls != null) foreach (var c in cls.Split(' ')) b.Classes.Add(c);
        b.Click += (_, _) => onClick();
        return b;
    }

    public static Border Card(Control child, double pad = 16, string? cls = null)
    {
        var b = new Border { Child = child, Padding = new Thickness(pad) };
        b.Classes.Add("card");
        if (cls != null) b.Classes.Add(cls);
        return b;
    }

    public static StackPanel Row(double spacing, params Control?[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        foreach (var c in children) if (c != null) p.Children.Add(c);
        return p;
    }
    public static StackPanel Col(double spacing, params Control?[] children)
    {
        var p = new StackPanel { Spacing = spacing };
        foreach (var c in children) if (c != null) p.Children.Add(c);
        return p;
    }
    public static WrapPanel Wrap(double spacing, params Control?[] children)
    {
        var p = new WrapPanel { ItemSpacing = spacing, LineSpacing = spacing };
        foreach (var c in children) if (c != null) p.Children.Add(c);
        return p;
    }
    /// <summary>Lưới 1 hàng theo định nghĩa cột (vd "*,Auto").</summary>
    public static Grid Cols(string defs, params Control?[] children)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(defs) };
        for (int i = 0; i < children.Length; i++) if (children[i] is { } c) { Grid.SetColumn(c, i); g.Children.Add(c); }
        return g;
    }
    /// <summary>Hàng: chữ trái – chữ phải.</summary>
    public static Grid Pair(string left, string right, bool bold = false, double size = 0, IBrush? fg = null)
        => Cols("*,Auto", T(left, bold: bold, size: size, fg: fg), T(right, bold: bold, size: size, fg: fg, wrap: false));

    public static TextBox Input(string text = "", string? watermark = null, double width = 0)
    {
        var t = new TextBox { Text = text, Watermark = watermark };
        if (width > 0) t.Width = width;
        return t;
    }
    public static TextBox PinBox(string? watermark = "Mã PIN") => new() { PasswordChar = '•', Watermark = watermark };

    public static Control Field(string label, Control input) => Col(4, T(label, "label"), input);

    public static Border Badge(string text, string kind)
    {
        var (bg, fg) = kind switch
        {
            "ok" => (GreenL, GreenD), "low" => (AmberL, B("#7A4B00")), "out" => (Red, Brushes.White), "warn" => (RedL, Red),
            "blue" => (Blue, Brushes.White), "dark" => (Ink, Brushes.White), _ => (B("#EDEBE5"), B("#4A4843")),
        };
        return new Border { Background = bg, CornerRadius = new CornerRadius(99), Padding = new Thickness(9, 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = fg } };
    }

    public static Border Kpi(string label, string value, string? sub = null, IBrush? bg = null, IBrush? fg = null)
    {
        var c = Col(2, T(label, "muted", fg: fg), T(value, "kpi", fg: fg), sub == null ? null : T(sub, "muted", fg: fg));
        var b = Card(c, 14);
        b.MinWidth = 200;
        if (bg != null) b.Background = bg;
        return b;
    }

    public static Border Note(string text, string kind = "info")
    {
        var (bg, fg) = kind switch { "warn" => (AmberL, Ink), "bad" => (B("#FDF3E7"), Ink), _ => (GreenL, GreenD) };
        return new Border { Background = bg, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8), Child = T(text, size: 13, fg: fg) };
    }

    public static Image QrImage(string payload, double size = 200)
    {
        using var ms = new MemoryStream(Qr.Png(payload, 8));
        return new Image { Source = new Bitmap(ms), Width = size, Height = size };
    }

    public static Control ImageFile(string? relPath, double size)
    {
        var path = relPath == null ? null : Path.Combine(Store.ImagesDir, Path.GetFileName(relPath));
        if (path != null && File.Exists(path))
        {
            try { return new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Width = size, Height = size, Child = new Image { Source = new Bitmap(path), Stretch = Stretch.UniformToFill } }; }
            catch { }
        }
        return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(8), Background = B("#E6E4DD") };
    }

    /// <summary>Bảng chỉ đọc. onSelect = chọn dòng; onOpen = nhấp đúp.</summary>
    public static DataGrid Table<T>(IEnumerable<T> rows, IEnumerable<Col<T>> cols, Action<T>? onSelect = null, Action<T>? onOpen = null, Func<T, IBrush?>? rowBg = null)
    {
        var g = new DataGrid { ItemsSource = rows.ToList(), HeadersVisibility = DataGridHeadersVisibility.Column, AutoGenerateColumns = false };
        foreach (var c in cols)
        {
            var col = new DataGridTemplateColumn
            {
                Header = c.Header,
                CellTemplate = new FuncDataTemplate<T>((x, _) =>
                {
                    if (x == null) return new TextBlock();
                    var t = new TextBlock { Text = c.Get(x), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0), TextTrimming = TextTrimming.CharacterEllipsis,
                        HorizontalAlignment = c.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left, FontWeight = c.Bold ? FontWeight.SemiBold : FontWeight.Normal };
                    if (c.Color?.Invoke(x) is { } fg) t.Foreground = fg;
                    ToolTip.SetTip(t, t.Text);
                    return t;
                })
            };
            col.Width = c.Width > 0 ? new DataGridLength(c.Width) : new DataGridLength(1, DataGridLengthUnitType.Star);
            g.Columns.Add(col);
        }
        if (rowBg != null) g.LoadingRow += (_, e) => { if (e.Row.DataContext is T x) e.Row.Background = rowBg(x) ?? Brushes.Transparent; };
        if (onSelect != null) g.SelectionChanged += (_, _) => { if (g.SelectedItem is T x) onSelect(x); };
        if (onOpen != null) g.DoubleTapped += (_, _) => { if (g.SelectedItem is T x) onOpen(x); };
        return g;
    }

    /// <summary>Bảng đơn giản không cuộn riêng (dùng trong thẻ / báo cáo): dòng tiêu đề + các dòng chữ.</summary>
    public static Grid SimpleTable(string colDefs, string[] headers, IEnumerable<(string[] cells, bool bold, IBrush? bg)> rows, bool[]? right = null)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(colDefs) };
        int r = 0;
        void AddRow(string[] cells, bool head, bool bold, IBrush? bg)
        {
            g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var back = new Border { Background = head ? Soft : bg ?? Brushes.Transparent, BorderBrush = B("#F0EEE8"), BorderThickness = new Thickness(0, 0, 0, 1) };
            Grid.SetRow(back, r); Grid.SetColumnSpan(back, Math.Max(1, cells.Length)); g.Children.Add(back);
            for (int c = 0; c < cells.Length; c++)
            {
                var t = new TextBlock { Text = cells[c], Margin = new Thickness(10, 8), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = head || bold ? FontWeight.SemiBold : FontWeight.Normal, FontSize = head ? 13 : 14, Foreground = head ? Muted : Ink,
                    TextAlignment = right != null && c < right.Length && right[c] ? TextAlignment.Right : TextAlignment.Left };
                Grid.SetRow(t, r); Grid.SetColumn(t, c); g.Children.Add(t);
            }
            r++;
        }
        AddRow(headers, true, true, null);
        foreach (var (cells, bold, bg) in rows) AddRow(cells, false, bold, bg);
        return g;
    }

    // ---------------- Hộp thoại ----------------
    public static Window? Owner(Visual v) => TopLevel.GetTopLevel(v) as Window;

    /// <summary>Hộp thoại có kết quả: build(close) dựng nội dung, gọi close(kết quả) để đóng.</summary>
    public static async Task<TRes?> Dialog<TRes>(Visual owner, string title, Func<Action<TRes?>, Control> build, double width = 520)
    {
        var tcs = new TaskCompletionSource<TRes?>();
        var w = new Window { Title = title, Width = width, SizeToContent = SizeToContent.Height, MaxHeight = 860, WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = true, ShowInTaskbar = false };
        bool done = false;
        void Close(TRes? r) { if (done) return; done = true; tcs.TrySetResult(r); w.Close(); }
        var content = build(Close);
        w.Content = new ScrollViewer { Content = new Border { Padding = new Thickness(22), Child = content } };
        w.Closed += (_, _) => { if (!done) { done = true; tcs.TrySetResult(default); } };
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(default); };
        var o = Owner(owner);
        if (o != null) _ = w.ShowDialog(o); else w.Show();
        return await tcs.Task;
    }

    public static Task Message(Visual owner, string text, string title = "Thông báo") =>
        Dialog<bool>(owner, title, close => Col(16, T(text), Footer(Btn("Đóng", () => close(true), "primary"))), 440);

    public static async Task<bool> Confirm(Visual owner, string text, string ok = "Đồng ý", bool danger = false) =>
        await Dialog<bool>(owner, "Xác nhận", close => Col(16, T(text), Footer(Btn("Không", () => close(false)), Btn(ok, () => close(true), danger ? "dangerfill" : "primary"))), 440);

    public static Task<string?> Prompt(Visual owner, string title, string label, string value = "", bool password = false) =>
        Dialog<string>(owner, title, close =>
        {
            var box = password ? PinBox(null) : Input(value);
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) close(box.Text ?? ""); };
            box.AttachedToVisualTree += (_, _) => box.Focus();
            return Col(14, Field(label, box), Footer(Btn("Huỷ", () => close(null)), Btn("OK", () => close(box.Text ?? ""), "primary")));
        }, 420);

    public static Control Footer(params Control[] buttons)
    {
        var p = Row(8, buttons);
        p.HorizontalAlignment = HorizontalAlignment.Right;
        p.Margin = new Thickness(0, 6, 0, 0);
        return p;
    }

    /// <summary>Thông báo nhỏ góc dưới cửa sổ chính.</summary>
    public static void Toast(Visual v, string text, bool error = false) => (Owner(v) as MainWindow)?.ShowToast(text, error);

    public static async Task<string?> SaveFile(Visual v, string suggestedName, string ext = "xlsx")
    {
        var top = TopLevel.GetTopLevel(v); if (top == null) return null;
        var f = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = suggestedName, DefaultExtension = ext,
            FileTypeChoices = new[] { new FilePickerFileType(ext == "xlsx" ? "Excel" : ext.ToUpperInvariant()) { Patterns = new[] { "*." + ext } } }
        });
        return f?.TryGetLocalPath();
    }

    public static async Task<string?> OpenFile(Visual v, string title, params string[] patterns)
    {
        var top = TopLevel.GetTopLevel(v); if (top == null) return null;
        var fs = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = false, FileTypeFilter = new[] { new FilePickerFileType(title) { Patterns = patterns } } });
        return fs.FirstOrDefault()?.TryGetLocalPath();
    }

    /// <summary>Xuất Excel: hỏi chỗ lưu, ghi file, mở luôn.</summary>
    public static async Task ExportExcel(Visual v, string fileName, string title, params ExcelExport.Sheet[] sheets)
    {
        var path = await SaveFile(v, fileName);
        if (path == null) return;
        ExcelExport.Save(path, title, sheets);
        Toast(v, "Đã lưu " + Path.GetFileName(path));
        OpenPath(path);
    }

    public static void OpenPath(string path)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }

    public static async Task CopyText(Visual v, string text)
    {
        if (TopLevel.GetTopLevel(v)?.Clipboard is { } cb) { await cb.SetTextAsync(text); Toast(v, "Đã sao chép"); }
    }
}
