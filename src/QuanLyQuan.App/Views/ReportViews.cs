using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using QuanLyQuan.Data;
using QuanLyQuan.Services;
using static QuanLyQuan.App.Ui;
using static QuanLyQuan.App.Views.PageKit;

namespace QuanLyQuan.App.Views;

/// <summary>Báo cáo doanh thu – chỉ bảng số.</summary>
public sealed class ReportsView : UserControl, IPage
{
    public string Title => "Báo cáo doanh thu";
    string _mode = "today";
    DateTime _from = DateTime.Today, _to = DateTime.Today;
    readonly ContentControl _modes = new(), _body = new(), _custom = new();
    RevenueReport? _r;

    public ReportsView()
    {
        var tools = Row(8, _custom, Btn("Xuất Excel", () => Export(), "outline"));
        Content = Page("Báo cáo doanh thu", _modes, tools, _body);
        SetMode("today");
    }

    void SetMode(string m)
    {
        _mode = m; var now = DateTime.Today;
        switch (m)
        {
            case "today": _from = _to = now; break;
            case "yesterday": _from = _to = now.AddDays(-1); break;
            case "7d": _from = now.AddDays(-6); _to = now; break;
            case "month": _from = new DateTime(now.Year, now.Month, 1); _to = now; break;
            case "lastmonth": _from = new DateTime(now.Year, now.Month, 1).AddMonths(-1); _to = new DateTime(now.Year, now.Month, 1).AddDays(-1); break;
        }
        _modes.Content = Tabs(new[] { ("today", "Hôm nay"), ("yesterday", "Hôm qua"), ("7d", "7 ngày"), ("month", "Tháng này"), ("lastmonth", "Tháng trước"), ("custom", "Tuỳ chọn…") }, _mode, SetMode);
        _custom.Content = m == "custom" ? Row(6, DatePick(_from, d => { _from = d; Load(); }), T("–"), DatePick(_to, d => { _to = d; Load(); })) : null;
        Load();
    }

    void Load()
    {
        if (_to < _from) _to = _from;
        var r = _r = Store.Use(db => Reports.Revenue(db, _from, _to));
        double T0 = Math.Max(1, r.Revenue);
        string P(long v) => Pct(v * 100.0 / T0);
        var cmp = r.ChangePct == null ? "Chưa có số liệu kỳ trước" : $"{(r.ChangePct >= 0 ? "+" : "")}{Pct(r.ChangePct.Value)} so với {(_from == _to ? "cùng thứ tuần trước" : "kỳ trước")}";
        var kpis = KpiRow(Kpi("Doanh thu", Money(r.Revenue), cmp), Kpi("Số hoá đơn", Num(r.Bills), $"Khách: {r.Guests} người"),
            Kpi("Trung bình / hoá đơn", Money(r.AvgBill), r.Guests > 0 ? Money(r.AvgGuest) + " / khách" : null), Kpi("Order qua điện thoại", $"{r.PhoneBills} / {r.Bills}", r.Bills > 0 ? Pct(r.PhoneBills * 100.0 / r.Bills) + " số hoá đơn" : null));
        var hours = SimpleTable("*,Auto,Auto,Auto", new[] { "Khung giờ", "Hoá đơn", "Doanh thu", "%" },
            r.ByHour.Select(h => (new[] { h.Label, h.Bills.ToString(), Money(h.Revenue), P(h.Revenue) }, false, (IBrush?)null))
                .Append((new[] { "Cộng", r.Bills.ToString(), Money(r.Revenue), "100%" }, true, Soft)), new[] { false, true, true, true });
        var pay = SimpleTable("*,Auto,Auto,Auto", new[] { "Hình thức", "Hoá đơn", "Số tiền", "%" },
            r.ByPay.Select(h => (new[] { h.Label, h.Bills.ToString(), Money(h.Revenue), P(h.Revenue) }, false, (IBrush?)null)), new[] { false, true, true, true });
        var itemRows = r.ByItem.Select(i => (new[] { i.Name, Qty(i.Qty), Num(i.Price), Num(i.Amount), P(i.Amount) }, false, (IBrush?)null)).ToList();
        if (r.Discount > 0) itemRows.Add((new[] { "Giảm giá (thẻ thành viên, khuyến mãi)", "", "", "−" + Num(r.Discount), "−" + P(r.Discount) }, false, RedL));
        if (r.Fees != 0) itemRows.Add((new[] { "Phí dịch vụ, VAT, làm tròn", "", "", Num(r.Fees), P(r.Fees) }, false, null));
        itemRows.Add((new[] { "Doanh thu thực thu", "", "", Money(r.Revenue), "100%" }, true, Soft));
        var items = SimpleTable("*,Auto,Auto,Auto,Auto", new[] { "Món", "SL bán", "Đơn giá", "Thành tiền", "%" }, itemRows, new[] { false, true, true, true, true });
        var left = Col(16, Card(Col(8, T("Theo khung giờ", "section"), hours)), Card(Col(8, T("Theo hình thức thanh toán", "section"), pay)),
            Card(Pair("Món bị huỷ trong kỳ", $"{r.CancelCount} lần · {Money(r.CancelAmount)}", true)));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,*") };
        Grid.SetColumn(left, 0); var right = Card(Col(8, T("Theo món", "section"), items)); Grid.SetColumn(right, 2);
        grid.Children.Add(left); grid.Children.Add(right);
        _body.Content = Col(0, T($"Từ {r.From:dd/MM/yyyy} đến {r.To:dd/MM/yyyy}", "muted"), new Border { Height = 10 }, kpis, grid);
    }

    Task Export()
    {
        var r = _r!;
        return ExportExcel(this, $"doanh-thu-{_from:yyyyMMdd}-{_to:yyyyMMdd}.xlsx", $"Báo cáo doanh thu {_from:dd/MM/yyyy} – {_to:dd/MM/yyyy}",
            new ExcelExport.Sheet("Tong hop", new[] { "Chỉ số", "Giá trị" }, new[] { new object?[] { "Doanh thu", r.Revenue }, new object?[] { "Số hoá đơn", r.Bills }, new object?[] { "Số khách", r.Guests }, new object?[] { "TB / hoá đơn", r.AvgBill }, new object?[] { "Order qua điện thoại", r.PhoneBills }, new object?[] { "Giảm giá", r.Discount }, new object?[] { "Huỷ món (tiền)", r.CancelAmount } }),
            new ExcelExport.Sheet("Theo khung gio", new[] { "Khung giờ", "Hoá đơn", "Doanh thu" }, r.ByHour.Select(h => new object?[] { h.Label, h.Bills, h.Revenue })),
            new ExcelExport.Sheet("Thanh toan", new[] { "Hình thức", "Hoá đơn", "Số tiền" }, r.ByPay.Select(h => new object?[] { h.Label, h.Bills, h.Revenue })),
            new ExcelExport.Sheet("Theo mon", new[] { "Món", "SL bán", "Đơn giá", "Thành tiền" }, r.ByItem.Select(i => new object?[] { i.Name, i.Qty, i.Price, i.Amount })));
    }
}

/// <summary>Lợi nhuận theo ngày / tháng – bảng kết quả kinh doanh + lịch sử.</summary>
public sealed class ProfitView : UserControl, IPage
{
    public string Title => "Lợi nhuận";
    string _mode = "day";
    DateTime _date = DateTime.Today;
    readonly ContentControl _head = new(), _body = new();
    ProfitReport? _r;

    public ProfitView()
    {
        Content = Page("Lợi nhuận", _head, Btn("Xuất Excel", () => Export(), "outline"), _body);
        Load();
    }

    void Load()
    {
        var monthPick = new ComboBox { ItemsSource = Enumerable.Range(0, 24).Select(k => DateTime.Today.AddMonths(-k)).Select(d => $"Tháng {d:MM/yyyy}").ToList(), SelectedIndex = Math.Max(0, (DateTime.Today.Year - _date.Year) * 12 + DateTime.Today.Month - _date.Month), Width = 160 };
        monthPick.SelectionChanged += (_, _) => { var d = DateTime.Today.AddMonths(-monthPick.SelectedIndex); var nd = new DateTime(d.Year, d.Month, 1); if (nd == _date) return; _date = nd; Load(); };
        _head.Content = Row(10, Tabs(new[] { ("day", "Theo ngày"), ("month", "Theo tháng") }, _mode, k => { _mode = k; if (k == "month") _date = new DateTime(_date.Year, _date.Month, 1); Load(); }),
            _mode == "day" ? DatePick(_date, d => { _date = d; Load(); }) : monthPick);
        var r = _r = Store.Use(db => Reports.Profit(db, _mode, _date));
        string P(long v) => r.Revenue != 0 ? Pct(v * 100.0 / r.Revenue) : "—";
        var kpis = KpiRow(Kpi("Doanh thu", Money(r.Revenue)), Kpi("Tổng chi phí", Money(r.TotalCost)), Kpi("Lợi nhuận ròng", Money(r.Net), bg: Green, fg: Brushes.White), Kpi("Tỷ suất lợi nhuận", Pct(r.MarginPct)));
        var pl = SimpleTable("*,Auto,Auto", new[] { "Khoản mục", "Số tiền", "% DT" },
            r.Lines.Select(l => (new[] { l.Label, Money(l.Value), P(l.Value) }, l.Kind != "", l.Kind == "sub" ? Bg : l.Kind == "total" ? GreenL : null)), new[] { false, true, true });
        long sr = r.History.Sum(h => h.Revenue), sc = r.History.Sum(h => h.Cost), sp = r.History.Sum(h => h.Profit);
        var hist = SimpleTable("*,Auto,Auto,Auto,Auto", new[] { _mode == "day" ? "Ngày" : "Tháng", "Doanh thu", "Chi phí", "Lợi nhuận", "%" },
            r.History.Select((h, i) => (new[] { h.Label, Money(h.Revenue), Money(h.Cost), Money(h.Profit), h.Revenue != 0 ? Pct(h.Profit * 100.0 / h.Revenue) : "—" }, i == r.History.Count - 1, i == r.History.Count - 1 ? B("#F3F8F5") : h.Profit < 0 ? B("#FFF8F1") : null))
                .Append((new[] { "Cộng", Money(sr), Money(sc), Money(sp), sr != 0 ? Pct(sp * 100.0 / sr) : "—" }, true, Soft)), new[] { false, true, true, true, true });
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,*") };
        var a = Card(Col(8, T("Kết quả kinh doanh · " + r.Period, "section"), pl)); var b = Card(Col(8, T(_mode == "day" ? "14 ngày gần nhất" : "6 tháng gần nhất", "section"), hist));
        Grid.SetColumn(a, 0); Grid.SetColumn(b, 2); grid.Children.Add(a); grid.Children.Add(b);
        _body.Content = Col(12, kpis, grid, Note("Giá vốn tính theo định lượng món × giá nhập kho gần nhất. Lương lấy từ chấm công. Chi phí cố định (mặt bằng, điện nước…) chia đều theo ngày, tính từ ngày đầu tiên bán hàng trên phần mềm – sửa trong Sổ chi phí."));
    }

    Task Export()
    {
        var r = _r!;
        return ExportExcel(this, $"loi-nhuan-{_date:yyyyMMdd}.xlsx", "Lợi nhuận " + r.Period,
            new ExcelExport.Sheet("Ket qua kinh doanh", new[] { "Khoản mục", "Số tiền", "% doanh thu" }, r.Lines.Select(l => new object?[] { l.Label, l.Value, r.Revenue != 0 ? Math.Round(l.Value * 100.0 / r.Revenue, 1) : 0 })),
            new ExcelExport.Sheet(_mode == "day" ? "14 ngay" : "6 thang", new[] { "Kỳ", "Doanh thu", "Chi phí", "Lợi nhuận" }, r.History.Select(h => new object?[] { h.Label, h.Revenue, h.Cost, h.Profit })));
    }
}

/// <summary>Sổ chi phí: cố định hàng tháng + phát sinh.</summary>
public sealed class ExpensesView : UserControl, IPage
{
    public string Title => "Sổ chi phí";
    DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    readonly ContentControl _body = new();
    static readonly string[] Groups = { "Sửa chữa", "Quảng cáo", "Dụng cụ", "Vận chuyển", "Khác" };

    public ExpensesView()
    {
        var month = new ComboBox { ItemsSource = Enumerable.Range(0, 24).Select(k => DateTime.Today.AddMonths(-k)).Select(d => $"Tháng {d:MM/yyyy}").ToList(), SelectedIndex = 0, Width = 160 };
        month.SelectionChanged += (_, _) => { var d = DateTime.Today.AddMonths(-month.SelectedIndex); var nm = new DateTime(d.Year, d.Month, 1); if (nm == _month) return; _month = nm; Load(); };
        var tools = Row(8, Btn("+ Chi phí cố định", () => Edit("fixed", null)), Btn("+ Khoản chi phát sinh", () => Edit("extra", null), "primary"));
        Content = Page("Sổ chi phí", month, tools, _body);
        Load();
    }

    void Load()
    {
        var (fixedList, extra, days) = Store.Use(db => ExpenseService.Month(db, _month));
        var ft = fixedList.Where(x => x.Active).Sum(x => x.Amount);
        var fixedCard = Card(Col(8, Row(10, T("Chi phí cố định hàng tháng", "section"), T($"Tự chia đều theo {days} ngày để tính lợi nhuận từng ngày", "muted")),
            RowsWithEdit(fixedList.Select(x => (new[] { x.Name, x.How, Money(x.Amount), Money((long)Math.Round(x.Amount / (double)days)), x.Active ? "Có" : "Tạm tắt" }, x)).ToList(), "*,Auto,Auto,Auto,Auto,Auto",
                new[] { "Khoản chi", "Cách nhập", "Mỗi tháng", "Mỗi ngày", "Đang tính", "" }, "fixed"),
            Pair("Tổng cố định", $"{Money(ft)} / tháng · {Money((long)Math.Round(ft / (double)days))} / ngày", true)));
        var extraCard = Card(Col(8, Cols("*,Auto", Row(10, T("Chi phát sinh", "section"), T("Tính vào đúng ngày chi", "muted")), T(Money(extra.Sum(x => x.Amount)), bold: true)),
            extra.Count == 0 ? T("Chưa có khoản chi phát sinh trong tháng", "muted") :
            RowsWithEdit(extra.Select(x => (new[] { x.Date.ToString("dd/MM"), x.Name, x.Group, x.Source, x.ByName, Money(x.Amount) }, x)).ToList(), "Auto,*,Auto,Auto,Auto,Auto,Auto",
                new[] { "Ngày", "Nội dung", "Nhóm", "Chi từ", "Người nhập", "Số tiền", "" }, "extra")));
        _body.Content = Col(16, fixedCard, extraCard, Note("Không cần nhập ở đây: lương (tự tính từ chấm công) và tiền mua nguyên liệu (đã có trong phiếu nhập kho, được tính vào giá vốn khi bán món)."));
    }

    Grid RowsWithEdit(List<(string[] cells, Expense e)> rows, string defs, string[] heads, string kind)
    {
        var right = kind == "fixed" ? new[] { false, false, true, true, false, false } : new[] { false, false, false, false, false, true, false };
        var g = SimpleTable(defs, heads, rows.Select(r => (r.cells, false, r.e.Active ? null : B("#FFF8F1"))), right);
        for (int i = 0; i < rows.Count; i++)
        {
            var e = rows[i].e;
            var b = Btn("Sửa", () => Edit(kind, e), "small"); b.Margin = new Thickness(4);
            Grid.SetRow(b, i + 1); Grid.SetColumn(b, heads.Length - 1); g.Children.Add(b);
        }
        return g;
    }

    async Task Edit(string kind, Expense? x)
    {
        bool fixedK = kind == "fixed";
        var res = await Dialog<(Expense e, bool del)?>(this, (x == null ? "Thêm " : "Sửa ") + (fixedK ? "chi phí cố định" : "khoản chi phát sinh"), close =>
        {
            var name = Input(x?.Name ?? "", fixedK ? "Ví dụ: Mặt bằng" : "Ví dụ: sửa máy xay");
            var amt = Input(x != null ? Num(x.Amount) : "");
            var how = new ComboBox { ItemsSource = new[] { "Cố định", "Theo hoá đơn tháng" }, SelectedItem = x?.How is "Theo hoá đơn tháng" ? "Theo hoá đơn tháng" : "Cố định", HorizontalAlignment = HorizontalAlignment.Stretch };
            var act = new CheckBox { Content = "Đang tính vào lợi nhuận", IsChecked = x?.Active ?? true };
            var date = new CalendarDatePicker { SelectedDate = x?.Date ?? DateTime.Today, SelectedDateFormat = CalendarDatePickerFormat.Custom, CustomDateFormatString = "dd/MM/yyyy" };
            var grp = new ComboBox { ItemsSource = Groups, SelectedItem = Groups.Contains(x?.Group) ? x!.Group : "Sửa chữa", HorizontalAlignment = HorizontalAlignment.Stretch };
            var src = new ComboBox { ItemsSource = new[] { "Tiền mặt quầy", "Chuyển khoản", "Tiền riêng chủ quán" }, SelectedItem = x?.Source is { Length: > 0 } s ? s : "Tiền mặt quầy", HorizontalAlignment = HorizontalAlignment.Stretch };
            Expense Get() => new() { Kind = kind, Name = name.Text ?? "", Amount = ParseMoney(amt.Text), How = fixedK ? how.SelectedItem as string ?? "" : "", Active = !fixedK || act.IsChecked == true,
                Date = fixedK ? DateTime.Today : (date.SelectedDate ?? DateTime.Today), Group = fixedK ? "" : grp.SelectedItem as string ?? "", Source = fixedK ? "" : src.SelectedItem as string ?? "" };
            return Col(12, Field("Nội dung", name),
                fixedK ? Cols("*,10,*", Field("Số tiền / tháng", amt), null, Field("Cách nhập", how)) : Cols("*,10,*", Field("Số tiền", amt), null, Field("Ngày chi", date)),
                fixedK ? act : Cols("*,10,*", Field("Nhóm", grp), null, Field("Chi từ", src)),
                Footer(x != null ? Btn("Xoá", () => close((Get(), true)), "danger") : new Control(), Btn("Huỷ", () => close(null)), Btn("Lưu", () => close((Get(), false)), "primary")));
        }, 520);
        if (res is not { } r) return;
        if (r.del) { if (await Confirm(this, "Xoá khoản chi này?", "Xoá", true)) Store.Use(db => ExpenseService.Delete(db, App.Me, x!.Id)); }
        else Store.Use(db => ExpenseService.Save(db, App.Me, x?.Id, r.e));
        Toast(this, "Đã lưu"); Load();
    }
}
