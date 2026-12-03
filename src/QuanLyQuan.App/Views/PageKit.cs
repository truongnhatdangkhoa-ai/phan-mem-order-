using Avalonia.Controls.Primitives;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using static QuanLyQuan.App.Ui;

namespace QuanLyQuan.App.Views;

public static class PageKit
{
    /// <summary>Khung trang: tiêu đề + công cụ bên phải, nội dung bên dưới (cuộn nếu scroll = true).</summary>
    public static DockPanel Page(string title, Control? left, Control? tools, Control body, bool scroll = true)
    {
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        if (tools != null) { DockPanel.SetDock(tools, Dock.Right); tools.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(tools); }
        head.Children.Add(Row(14, T(title, "title"), left));
        var d = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        d.Children.Add(head);
        d.Children.Add(scroll ? new ScrollViewer { Content = body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled } : body);
        return d;
    }

    /// <summary>Hai cột: nội dung chính + khung bên phải cố định độ rộng.</summary>
    public static DockPanel Split(Control main, Control side, double sideWidth = 380)
    {
        var d = new DockPanel();
        var s = side is Border b && b.Classes.Contains("card") ? side : Card(side);
        s.Width = sideWidth; s.Margin = new Thickness(16, 0, 0, 0);
        DockPanel.SetDock(s, Dock.Right);
        d.Children.Add(s); d.Children.Add(main);
        return d;
    }

    public static CalendarDatePicker DatePick(DateTime d, Action<DateTime> changed)
    {
        var p = new CalendarDatePicker { SelectedDate = d, SelectedDateFormat = CalendarDatePickerFormat.Custom, CustomDateFormatString = "dd/MM/yyyy", Width = 150 };
        var last = d.Date;
        p.SelectedDateChanged += (_, _) => { if (p.SelectedDate is DateTime x && x.Date != last) { last = x.Date; changed(x.Date); } };
        return p;
    }

    public static Control Tabs(IEnumerable<(string key, string text)> items, string active, Action<string> pick)
    {
        var w = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
        foreach (var (k, t) in items) w.Children.Add(Toggle(t, k == active, () => pick(k)));
        return w;
    }

    public static Control KpiRow(params Control[] kpis)
    {
        var g = new UniformGrid { Columns = kpis.Length, Margin = new Thickness(0, 0, 0, 14) };
        foreach (var k in kpis) { k.Margin = new Thickness(0, 0, 12, 0); g.Children.Add(k); }
        return g;
    }
}
