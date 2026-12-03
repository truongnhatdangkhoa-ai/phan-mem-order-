using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using QuanLyQuan.Data;
using QuanLyQuan.Services;
using static QuanLyQuan.App.Ui;
using static QuanLyQuan.App.Views.PageKit;

namespace QuanLyQuan.App.Views;

/// <summary>Nhân viên: danh sách & quyền, lịch ca, chấm công, bảng lương.</summary>
public sealed class StaffView : UserControl, IPage
{
    public string Title => "Nhân viên";
    static readonly (string label, string start, string end)[] ShiftPresets = { ("Sáng", "06:00", "14:00"), ("Chiều", "14:00", "22:00"), ("Hành chính", "08:00", "17:00"), ("Gãy", "10:00", "20:00") };
    string _tab = "list";
    int? _sel; bool _new;
    DateTime _week = Monday(DateTime.Today), _tsFrom = DateTime.Today.AddDays(-6), _tsTo = DateTime.Today, _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    readonly ContentControl _tabs = new(), _tools = new(), _body = new();
    List<StaffRow> _staff = new();

    static DateTime Monday(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    public StaffView()
    {
        Content = Page("Nhân viên", _tabs, _tools, _body, scroll: false);
        Load();
    }

    void Load()
    {
        _staff = Store.Use(StaffService.List);
        _tabs.Content = Tabs(new[] { ("list", "Danh sách"), ("shift", "Lịch ca"), ("time", "Chấm công"), ("pay", "Bảng lương") }, _tab, k => { _tab = k; Load(); });
        _tools.Content = null;
        switch (_tab)
        {
            case "list":
                _tools.Content = Btn("+ Thêm nhân viên", () => { _new = true; _sel = null; DrawList(); }, "primary");
                DrawList(); break;
            case "shift": DrawShifts(); break;
            case "time": DrawTime(); break;
            case "pay": DrawPay(); break;
        }
    }

    void DrawList()
    {
        var table = Table(_staff, new[]
        {
            new Col<StaffRow>("Họ tên", s => s.Staff.Name, Bold: true),
            new Col<StaffRow>("Vai trò", s => s.Staff.Role, Width: 110),
            new Col<StaffRow>("Điện thoại", s => s.Staff.Phone == "" ? "—" : s.Staff.Phone, Width: 120),
            new Col<StaffRow>("Ca hôm nay", s => s.Shift, Width: 120),
            new Col<StaffRow>("Lương / giờ", s => Money(s.Staff.HourlyWage), true, 110),
            new Col<StaffRow>("Trạng thái", s => s.StatusText + (s.ClockIn != null ? $" (vào {s.ClockIn:HH:mm})" : ""), Width: 200, Color: s => s.Status == "on" ? GreenD : s.Status == "late" ? Red : Muted),
        }, s => { _sel = s.Staff.Id; _new = false; DrawList(); }, rowBg: s => s.Staff.Id == _sel ? B("#F3F8F5") : null);
        _body.Content = Split(Card(table, 0), new ScrollViewer { Content = Editor() }, 400);
    }

    Control Editor()
    {
        var row = _staff.FirstOrDefault(x => x.Staff.Id == _sel);
        if (row == null && !_new) return T("Chọn nhân viên để xem và sửa.", "muted");
        var s = row?.Staff ?? new Staff { Role = "Phục vụ", Perms = Perm.Order, Active = true };
        var name = Input(s.Name); var phone = Input(s.Phone); var wage = Input(Num(s.HourlyWage));
        var pin = PinBox(_new ? "4–8 chữ số" : "•••• (để trống = giữ nguyên)");
        var role = new ComboBox { ItemsSource = StaffService.RolePerms.Keys.ToList(), SelectedItem = StaffService.RolePerms.ContainsKey(s.Role) ? s.Role : "Phục vụ", HorizontalAlignment = HorizontalAlignment.Stretch };
        var checks = StaffService.PermList.Select(p => (p.perm, box: new CheckBox { Content = p.text, IsChecked = (s.Perms & p.perm) != 0 })).ToList();
        role.SelectionChanged += (_, _) => { var v = StaffService.RolePerms[(string)role.SelectedItem!]; foreach (var c in checks) c.box.IsChecked = (v & c.perm) != 0; };
        var active = new CheckBox { Content = "Đang làm việc", IsChecked = s.Active };
        var save = Btn("Lưu thay đổi", () =>
        {
            var perms = checks.Where(c => c.box.IsChecked == true).Aggregate(0, (a, c) => a | c.perm);
            var id = Store.Use(db => StaffService.Save(db, App.Me, _new ? null : s.Id, name.Text ?? "", phone.Text ?? "", (string)role.SelectedItem!, perms, ParseMoney(wage.Text), active.IsChecked == true, pin.Text));
            if (id == App.Me.Id) App.Me = Store.Use(db => db.Staff.Find(id)!);
            _sel = id; _new = false; Toast(this, "Đã lưu"); Load();
        }, "primary big");
        save.HorizontalAlignment = HorizontalAlignment.Stretch;
        return Col(12, T(_new ? "Nhân viên mới" : s.Name, "section"), Field("Họ tên", name), Cols("*,10,*", Field("Vai trò", role), null, Field("Điện thoại", phone)),
            Cols("*,10,*", Field("Mã PIN đăng nhập", pin), null, Field("Lương / giờ", wage)),
            Field("Quyền được làm", Col(2, checks.Select(c => (Control)c.box).ToArray())), active, save);
    }

    void DrawShifts()
    {
        var shifts = Store.Use(db => StaffService.Shifts(db, _week));
        var days = Enumerable.Range(0, 7).Select(k => _week.AddDays(k)).ToList();
        _tools.Content = Row(8, Btn("‹ Tuần trước", () => { _week = _week.AddDays(-7); Load(); }, "small"), T($"{days[0]:dd/MM} – {days[6]:dd/MM}", bold: true), Btn("Tuần sau ›", () => { _week = _week.AddDays(7); Load(); }, "small"));
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("200," + string.Join(",", Enumerable.Repeat("*", 7))) };
        g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int c = 0; c < 7; c++) { var h = T($"{Reports.DayName(days[c])}\n{days[c]:dd/MM}", "label", align: HorizontalAlignment.Center); h.TextAlignment = TextAlignment.Center; Grid.SetColumn(h, c + 1); g.Children.Add(h); }
        int r = 1;
        foreach (var st in _staff.Where(x => x.Staff.Active))
        {
            g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var nm = Col(0, T(st.Staff.Name, bold: true), T(st.Staff.Role, "muted")); Grid.SetRow(nm, r); g.Children.Add(nm);
            for (int c = 0; c < 7; c++)
            {
                var day = days[c];
                var x = shifts.FirstOrDefault(z => z.StaffId == st.Staff.Id && z.Date == day);
                var b = new Button { Content = x == null ? "+" : x.Label == "Nghỉ" ? "Nghỉ" : $"{x.Label}\n{x.Start}–{x.End}", Margin = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 48, FontSize = 12,
                    Background = x == null ? Brushes.White : x.Label == "Nghỉ" ? B("#EDEBE5") : Green, Foreground = x != null && x.Label != "Nghỉ" ? Brushes.White : Ink };
                var sid = st.Staff.Id;
                b.Click += async (_, _) => await ShiftDialog(sid, day);
                Grid.SetRow(b, r); Grid.SetColumn(b, c + 1); g.Children.Add(b);
            }
            r++;
        }
        _body.Content = new ScrollViewer { Content = Col(10, Card(g), T("Bấm vào ô để xếp ca. Trạng thái “Chưa chấm công” hiện khi đến giờ ca mà nhân viên chưa bấm Vào ca.", "muted")) };
    }

    async Task ShiftDialog(int staffId, DateTime day)
    {
        var r = await Dialog<(string, string, string)?>(this, $"Xếp ca {day:dd/MM/yyyy}", close =>
        {
            var l = Input("", "Ví dụ: Sáng"); var a = Input("", "06:00"); var b = Input("", "14:00");
            return Col(12, Wrap(8, ShiftPresets.Select(p => (Control)Btn($"{p.label} {p.start}–{p.end}", () => close((p.label, p.start, p.end)))).Append(Btn("Nghỉ", () => close(("Nghỉ", "", "")))).ToArray()),
                Cols("*,8,*,8,*", Field("Tên ca", l), null, Field("Bắt đầu", a), null, Field("Kết thúc", b)),
                Footer(Btn("Xoá ca", () => close(("", "", "")), "danger"), Btn("Huỷ", () => close(null)), Btn("Lưu", () => close((l.Text is { Length: > 0 } t ? t : "Ca", a.Text ?? "", b.Text ?? "")), "primary")));
        }, 560);
        if (r is not { } x) return;
        Store.Use(db => StaffService.SetShift(db, App.Me, staffId, day, x.Item1, x.Item2, x.Item3));
        Load();
    }

    void DrawTime()
    {
        var list = Store.Use(db => StaffService.Timesheet(db, _tsFrom, _tsTo));
        _tools.Content = Row(8, T("Từ"), DatePick(_tsFrom, d => { _tsFrom = d; Load(); }), T("đến"), DatePick(_tsTo, d => { _tsTo = d; Load(); }), Btn("+ Thêm giờ công", () => TimeDialog(null), "primary"));
        _body.Content = new DockPanel
        {
            Children =
            {
                Card(Table(list, new[]
                {
                    new Col<TimeRow>("Nhân viên", x => x.Name, Bold: true),
                    new Col<TimeRow>("Ngày", x => $"{Reports.DayName(x.Entry.In)} {x.Entry.In:dd/MM}", Width: 120),
                    new Col<TimeRow>("Vào ca", x => x.Entry.In.ToString("HH:mm"), Width: 90),
                    new Col<TimeRow>("Ra ca", x => x.Entry.Out?.ToString("HH:mm") ?? "Đang trong ca", Width: 120, Color: x => x.Entry.Out == null ? GreenD : null),
                    new Col<TimeRow>("Số giờ", x => x.Hours.ToString("0.##"), true, 90, true),
                }, onOpen: x => _ = TimeDialog(x)), 0)
            }
        };
        _body.Content = Col(8, T($"Tổng: {list.Sum(x => x.Hours):0.##} giờ · nhấp đúp một dòng để sửa / xoá", "muted"), _body.Content as Control);
    }

    async Task TimeDialog(TimeRow? x)
    {
        var r = await Dialog<(int staff, DateTime i, DateTime? o, bool del)?>(this, x == null ? "Thêm giờ công" : "Sửa giờ công", close =>
        {
            var staff = new ComboBox { ItemsSource = _staff.Select(s => s.Staff.Name).ToList(), SelectedIndex = Math.Max(0, _staff.FindIndex(s => s.Staff.Id == x?.Entry.StaffId)), IsEnabled = x == null, HorizontalAlignment = HorizontalAlignment.Stretch };
            var i = Input((x?.Entry.In ?? DateTime.Now).ToString("dd/MM/yyyy HH:mm")); var o = Input(x?.Entry.Out?.ToString("dd/MM/yyyy HH:mm") ?? "", "trống = đang trong ca");
            (int, DateTime, DateTime?, bool)? Get(bool del)
            {
                if (!DateTime.TryParseExact(i.Text, "dd/MM/yyyy HH:mm", null, System.Globalization.DateTimeStyles.None, out var a)) { Toast(this, "Giờ vào không hợp lệ (dd/MM/yyyy HH:mm)", true); return null; }
                DateTime? b = null;
                if (!string.IsNullOrWhiteSpace(o.Text)) { if (!DateTime.TryParseExact(o.Text, "dd/MM/yyyy HH:mm", null, System.Globalization.DateTimeStyles.None, out var bb)) { Toast(this, "Giờ ra không hợp lệ", true); return null; } b = bb; }
                return (_staff[staff.SelectedIndex].Staff.Id, a, b, del);
            }
            return Col(12, Field("Nhân viên", staff), Cols("*,10,*", Field("Vào ca (dd/MM/yyyy HH:mm)", i), null, Field("Ra ca", o)),
                Footer(x != null ? Btn("Xoá", () => close(Get(true))) : new Control(), Btn("Huỷ", () => close(null)), Btn("Lưu", () => { if (Get(false) is { } v) close(v); }, "primary")));
        }, 520);
        if (r is not { } v) return;
        if (v.del) { if (await Confirm(this, "Xoá giờ công này?", "Xoá", true)) Store.Use(db => StaffService.DeleteTime(db, App.Me, x!.Entry.Id)); }
        else Store.Use(db => StaffService.SaveTime(db, App.Me, x?.Entry.Id, v.staff, v.i, v.o));
        Load();
    }

    void DrawPay()
    {
        var r = Store.Use(db => Reports.Payroll(db, _month));
        var month = new ComboBox { ItemsSource = Enumerable.Range(0, 24).Select(k => DateTime.Today.AddMonths(-k)).Select(d => $"Tháng {d:MM/yyyy}").ToList(), SelectedIndex = (DateTime.Today.Year - _month.Year) * 12 + DateTime.Today.Month - _month.Month, Width = 160 };
        month.SelectionChanged += (_, _) => { var d = DateTime.Today.AddMonths(-month.SelectedIndex); var nm = new DateTime(d.Year, d.Month, 1); if (nm == _month) return; _month = nm; Load(); };
        _tools.Content = Row(8, month, Btn("Xuất Excel", () => ExportExcel(this, $"bang-luong-{_month:yyyyMM}.xlsx", $"Bảng lương {_month:MM/yyyy}",
            new ExcelExport.Sheet("Bang luong", new[] { "Nhân viên", "Vai trò", "Số ngày", "Số giờ", "Lương/giờ", "Thành tiền" }, r.Rows.Select(x => new object?[] { x.Name, x.Role, x.Days, x.Hours, x.HourlyWage, x.Amount }))), "outline"));
        var t = SimpleTable("*,Auto,Auto,Auto,Auto,Auto", new[] { "Nhân viên", "Vai trò", "Số ngày làm", "Số giờ", "Lương / giờ", "Thành tiền" },
            r.Rows.Select(x => (new[] { x.Name + (x.Open ? " (đang trong ca)" : ""), x.Role, x.Days.ToString(), x.Hours.ToString("0.##"), Money(x.HourlyWage), Money(x.Amount) }, false, (IBrush?)null))
                .Append((new[] { "Tổng lương tháng", "", "", "", "", Money(r.Total) }, true, Soft)), new[] { false, false, true, true, true, true });
        _body.Content = new ScrollViewer { Content = Col(10, Card(t), T("Lương = số giờ chấm công × lương theo giờ. Sửa giờ công ở tab Chấm công nếu nhân viên quên bấm.", "muted")) };
    }
}
