using Avalonia;
using Avalonia.Controls;
using Microsoft.EntityFrameworkCore;
using QuanLyQuan.App.Printing;
using QuanLyQuan.Data;
using QuanLyQuan.Services;
using static QuanLyQuan.App.Ui;
using static QuanLyQuan.App.Views.PageKit;

namespace QuanLyQuan.App.Views;

/// <summary>Hoá đơn đã thanh toán / đang mở / đã huỷ + nhật ký huỷ món.</summary>
public sealed class InvoicesView : UserControl, IPage
{
    public string Title => "Hoá đơn";
    static readonly Dictionary<string, string> Pay = new() { ["cash"] = "Tiền mặt", ["transfer"] = "Chuyển khoản", ["card"] = "Thẻ" };
    string _tab = "paid";
    DateTime _from = DateTime.Today, _to = DateTime.Today;
    readonly ContentControl _tabs = new(), _kpi = new(), _body = new();
    Action? _export;

    public InvoicesView()
    {
        var tools = Row(8, T("Từ"), DatePick(_from, d => { _from = d; if (_to < _from) _to = _from; Load(); }), T("đến"), DatePick(_to, d => { _to = d; Load(); }), Btn("Xuất Excel", () => _export?.Invoke(), "outline"));
        var main = new DockPanel();
        DockPanel.SetDock(_kpi, Dock.Top);
        main.Children.Add(_kpi); main.Children.Add(Card(_body, 0));
        Content = Page("Hoá đơn", _tabs, tools, main, scroll: false);
        Load();
    }

    void Load()
    {
        _tabs.Content = Tabs(new[] { ("paid", "Đã thanh toán"), ("open", "Đang mở"), ("cancelled", "Đã huỷ / gộp"), ("cancels", "Nhật ký huỷ món") }, _tab, k => { _tab = k; Load(); });
        _kpi.Content = null;
        if (_tab == "cancels")
        {
            if (!App.Me.Has(Perm.ViewReports)) { _body.Content = T("Bạn không có quyền xem nhật ký huỷ.", "muted"); return; }
            var list = Store.Use(db => db.CancelLogs.AsNoTracking().Where(c => c.Time >= _from && c.Time < _to.AddDays(1)).OrderByDescending(c => c.Time).ToList());
            _kpi.Content = KpiRow(Kpi("Số lần huỷ", list.Count.ToString()), Kpi("Tiền bị huỷ", Money(list.Sum(c => c.Amount))), Kpi("Huỷ món đã gửi bếp", list.Count(c => c.WasSent).ToString()), Kpi("Khách tự huỷ qua điện thoại", list.Count(c => c.Source == "phone").ToString()));
            _body.Content = Table(list, new[]
            {
                new Col<CancelLog>("Thời gian", c => c.Time.ToString("HH:mm dd/MM"), Width: 110),
                new Col<CancelLog>("Bàn / hoá đơn", c => $"{c.TableName} · {c.OrderCode}", Width: 190),
                new Col<CancelLog>("Món bị huỷ", c => c.ItemsText + (c.WasSent ? "  [đã gửi bếp]" : "")),
                new Col<CancelLog>("Số tiền", c => Num(c.Amount), true, 100, true),
                new Col<CancelLog>("Lý do", c => c.Reason + (c.Note != "" ? " – " + c.Note : ""), Width: 200),
                new Col<CancelLog>("Người huỷ", c => c.ByName, Width: 150),
                new Col<CancelLog>("Người duyệt", c => c.Approver == "" ? "—" : c.Approver, Width: 130),
            });
            _export = () => _ = ExportExcel(this, $"nhat-ky-huy-{_from:yyyyMMdd}.xlsx", "Nhật ký huỷ món", new ExcelExport.Sheet("Huy mon", new[] { "Thời gian", "Bàn", "Hoá đơn", "Món", "Số tiền", "Lý do", "Người huỷ", "Người duyệt", "Đã gửi bếp", "Nguồn" },
                list.Select(c => new object?[] { c.Time, c.TableName, c.OrderCode, c.ItemsText, c.Amount, c.Reason, c.ByName, c.Approver, c.WasSent, c.Source == "phone" ? "Điện thoại" : "Quầy" })));
            return;
        }
        var orders = Store.Use(db => OrderService.List(db, _tab, _from, _to));
        if (_tab == "paid")
            _kpi.Content = KpiRow(Kpi("Số hoá đơn", orders.Count.ToString()), Kpi("Tổng thu", Money(orders.Sum(o => o.Total))),
                Kpi("Tiền mặt", Money(orders.Where(o => o.PayMethod == "cash").Sum(o => o.Total))), Kpi("Chuyển khoản", Money(orders.Where(o => o.PayMethod == "transfer").Sum(o => o.Total))), Kpi("Thẻ", Money(orders.Where(o => o.PayMethod == "card").Sum(o => o.Total))));
        _body.Content = orders.Count == 0 ? new Border { Padding = new Thickness(30), Child = T("Không có hoá đơn.", "muted") } : Table(orders, new[]
        {
            new Col<Order>("Số HĐ", o => o.Code, Width: 100, Bold: true),
            new Col<Order>("Bàn", o => o.TableName),
            new Col<Order>("Giờ", o => $"{o.OpenedAt:HH:mm}{(o.ClosedAt != null ? " – " + o.ClosedAt.Value.ToString("HH:mm") : "")}  {o.OpenedAt:dd/MM}", Width: 150),
            new Col<Order>("Khách", o => o.Guests > 0 ? o.Guests.ToString() : "—", Width: 70),
            new Col<Order>("Tổng", o => _tab == "open" ? "" : Num(o.Total), true, 110, true),
            new Col<Order>("Thanh toán", o => Pay.GetValueOrDefault(o.PayMethod, "—"), Width: 120),
            new Col<Order>("Thu ngân / ghi chú", o => (o.Cashier != "" ? o.Cashier : o.OpenedBy) + (o.Note != "" ? " · " + o.Note : "")),
        }, onOpen: o => View(o));
        _export = () => _ = ExportExcel(this, $"hoa-don-{_from:yyyyMMdd}.xlsx", "Hoá đơn", new ExcelExport.Sheet("Hoa don", new[] { "Số HĐ", "Bàn", "Giờ vào", "Giờ ra", "Khách", "Tạm tính", "Giảm giá", "Tổng", "Thanh toán", "Thu ngân" },
            orders.Select(o => new object?[] { o.Code, o.TableName, o.OpenedAt, o.ClosedAt, o.Guests, o.Subtotal, o.Discount, o.Total, Pay.GetValueOrDefault(o.PayMethod, ""), o.Cashier })));
    }

    async void View(Order o)
    {
        if (_tab == "open") { (Owner(this) as MainWindow)?.Navigate("order", o.Id); return; }
        var doc = Store.Use(db => PrintDocs.Invoice(db, o.Id));
        await Dialog<bool>(this, $"Hoá đơn {o.Code}", close => Col(12,
            new Border { Background = Avalonia.Media.Brushes.White, Padding = new Thickness(14), BorderBrush = Line, BorderThickness = new Thickness(1), Child = Printer.Render(doc) },
            Footer(o.Status == "paid" ? Btn("In lại", () => Printer.Print(this, doc)) : new Control(), Btn("Đóng", () => close(true), "primary"))), 420);
    }
}
