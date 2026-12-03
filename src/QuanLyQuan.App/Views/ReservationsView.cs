using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using QuanLyQuan.App.Printing;
using QuanLyQuan.Data;
using QuanLyQuan.Services;
using static QuanLyQuan.App.Ui;
using static QuanLyQuan.App.Views.PageKit;

namespace QuanLyQuan.App.Views;

/// <summary>Quản lý đặt bàn trước.</summary>
public sealed class ReservationsView : UserControl, IPage
{
    public string Title => "Đặt bàn";
    static readonly Dictionary<string, (string text, string kind)> St = new()
    {
        ["pending"] = ("Chờ xác nhận", "warn"), ["confirmed"] = ("Đã xác nhận", "ok"), ["arrived"] = ("Đã đến", "dark"), ["noshow"] = ("Không đến", "gray"), ["cancelled"] = ("Đã huỷ", "gray"),
    };
    DateTime _day;
    string _filter = "all";
    int? _sel;
    readonly ContentControl _filters = new(), _list = new(), _detail = new();
    readonly CalendarDatePicker _pick;
    List<Reservation> _rows = new();
    List<int> _selTables = new();

    public ReservationsView(DateTime? day)
    {
        _day = (day ?? DateTime.Today).Date;
        _pick = DatePick(_day, d => { _day = d; Load(); });
        var left = Row(6, Btn("‹", () => { _day = _day.AddDays(-1); _pick.SelectedDate = _day; }, "small"), _pick, Btn("›", () => { _day = _day.AddDays(1); _pick.SelectedDate = _day; }, "small"), Btn("Hôm nay", () => { _day = DateTime.Today; _pick.SelectedDate = _day; }, "small"));
        var tools = Row(8, Btn("Link / QR đặt bàn", () => LinkDialog(), "outline"), App.Me.Has(Perm.Order) ? Btn("+ Đặt bàn cho khách gọi điện", () => Edit(null), "primary") : null);
        var main = new DockPanel();
        DockPanel.SetDock(_filters, Dock.Top);
        main.Children.Add(_filters);
        main.Children.Add(Card(_list, 0));
        Content = Page("Đặt bàn", left, tools, Split(main, new ScrollViewer { Content = _detail }, 400), scroll: false);
        Load();
    }

    void Load()
    {
        _rows = Store.Use(db => BookingService.ForDay(db, _day));
        if (!_rows.Any(r => r.Id == _sel)) _sel = _rows.FirstOrDefault(r => r.Status == "pending")?.Id ?? _rows.FirstOrDefault()?.Id;
        Draw();
    }

    void Draw()
    {
        int C(params string[] s) => _rows.Count(r => s.Contains(r.Status));
        var w = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var (k, t) in new[] { ("all", $"Tất cả ({_rows.Count})"), ("pending", $"Chờ xác nhận ({C("pending")})"), ("confirmed", $"Đã xác nhận ({C("confirmed")})"), ("arrived", $"Đã đến ({C("arrived")})"), ("closed", $"Không đến / huỷ ({C("noshow", "cancelled")})") })
            w.Children.Add(Toggle(t, _filter == k, () => { _filter = k; Draw(); }, "pill"));
        _filters.Content = w;
        var shown = _rows.Where(r => _filter == "all" || (_filter == "closed" ? r.Status is "noshow" or "cancelled" : r.Status == _filter)).ToList();
        var names = Store.Use(db => shown.ToDictionary(r => r.Id, r => BookingService.TableNames(db, r)));
        _list.Content = shown.Count == 0 ? new Border { Padding = new Thickness(30), Child = T($"Không có lượt đặt bàn nào ngày {_day:dd/MM/yyyy}.", "muted") }
            : Table(shown, new[]
            {
                new Col<Reservation>("Giờ", r => r.Time.ToString("HH:mm"), Width: 70, Bold: true),
                new Col<Reservation>("Khách", r => $"{r.Name} · {r.Phone}", Bold: true),
                new Col<Reservation>("Số người", r => r.People + " người", Width: 90),
                new Col<Reservation>("Bàn", r => r.TableIds == "" ? "Chưa gán" : names[r.Id], Width: 120, Color: r => r.TableIds == "" ? Red : null),
                new Col<Reservation>("Ghi chú", r => r.Note == "" ? "—" : r.Note),
                new Col<Reservation>("Nguồn", r => r.Source, Width: 100),
                new Col<Reservation>("Trạng thái", r => St[r.Status].text, Width: 130, Color: r => r.Status == "pending" ? Red : r.Status == "confirmed" ? GreenD : Muted),
            }, r => { _sel = r.Id; DrawDetail(); }, rowBg: r => r.Id == _sel ? B("#F3F8F5") : null);
        DrawDetail();
    }

    void DrawDetail()
    {
        var r = _rows.FirstOrDefault(x => x.Id == _sel);
        if (r == null) { _detail.Content = T("Chọn một lượt đặt bàn để xem chi tiết, gán bàn và xác nhận.", "muted"); return; }
        var open = r.Status is "pending" or "confirmed";
        var choices = Store.Use(db => BookingService.TablesFor(db, r.Id));
        _selTables = choices.Where(c => c.Selected).Select(c => c.Id).ToList();
        var p = new StackPanel { Spacing = 12 };
        p.Children.Add(Col(4, T($"{r.Code} · {r.Source} · đặt lúc {r.CreatedAt:HH:mm dd/MM}", "muted"), T($"{r.Name} · {r.People} người", size: 21, bold: true),
            T($"{r.Time:HH:mm} {Reports.DayName(r.Time)} {r.Time:dd/MM/yyyy} · {r.Phone}"), Badge(St[r.Status].text, St[r.Status].kind)));
        if (r.Note != "") p.Children.Add(Note($"Ghi chú của khách: “{r.Note}”", "warn"));
        TextBox? dep = null;
        if (open)
        {
            p.Children.Add(T("Gán bàn (chọn nhiều bàn để ghép)", bold: true));
            foreach (var g in choices.GroupBy(c => c.Area))
            {
                var w = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
                foreach (var c in g)
                {
                    var tb = new ToggleButton { IsChecked = c.Selected, IsEnabled = !c.Taken || c.Selected, Width = 82, Content = Col(0, T(c.Name.Replace("Bàn ", "B"), bold: true, align: HorizontalAlignment.Center), T(c.Taken && !c.Selected ? "đã đặt" : c.Seats + " chỗ", size: 11, align: HorizontalAlignment.Center)) };
                    tb.Click += (_, _) => { if (tb.IsChecked == true) _selTables.Add(c.Id); else _selTables.Remove(c.Id); };
                    w.Children.Add(tb);
                }
                p.Children.Add(Col(4, T(g.Key, "muted"), w));
            }
            dep = Input(r.Deposit > 0 ? Num(r.Deposit) : "", "0đ");
            p.Children.Add(Field("Tiền cọc", dep));
            p.Children.Add(Btn("Lưu bàn & tiền cọc", () => { Store.Use(db => BookingService.SetTables(db, App.Me, r.Id, _selTables, ParseMoney(dep.Text))); Toast(this, "Đã lưu"); Load(); }));
        }
        else p.Children.Add(T($"Bàn: {(r.TableIds == "" ? "—" : Store.Use(db => BookingService.TableNames(db, r)))}{(r.Deposit > 0 ? " · Cọc " + Money(r.Deposit) : "")}"));
        if (App.Me.Has(Perm.Order) && open)
        {
            if (r.Status == "pending") p.Children.Add(Stretch(Btn("Xác nhận & soạn tin nhắn cho khách", async () =>
            {
                Store.Use(db => BookingService.SetTables(db, App.Me, r.Id, _selTables, ParseMoney(dep?.Text)));
                await SetStatus(r, "confirmed");
            }, "primary big")));
            p.Children.Add(Cols("*,8,*", Stretch(Btn("Khách đã đến", async () =>
            {
                Store.Use(db => BookingService.SetTables(db, App.Me, r.Id, _selTables, ParseMoney(dep?.Text)));
                var oid = Store.Use(db => BookingService.Arrive(db, App.Me, r.Id));
                (Owner(this) as MainWindow)?.Navigate("order", oid);
            }, "outline")), null, Stretch(Btn("Không đến", () => SetStatus(r, "noshow")))));
            p.Children.Add(Cols("*,8,*", Stretch(Btn("Sửa ngày giờ / số người", () => Edit(r), "small")), null, Stretch(Btn("Huỷ đặt bàn", () => SetStatus(r, "cancelled"), "small danger"))));
        }
        if (r.OrderId is int oid2) p.Children.Add(Btn("Xem hoá đơn của bàn", () => (Owner(this) as MainWindow)?.Navigate("order", oid2)));
        _detail.Content = p;
    }

    static Button Stretch(Button b) { b.HorizontalAlignment = HorizontalAlignment.Stretch; return b; }

    async Task SetStatus(Reservation r, string status)
    {
        var msg = Store.Use(db => BookingService.SetStatus(db, App.Me, r.Id, status));
        if (msg != "") await ShowMessage(this, msg, r.Phone);
        Load();
    }

    public static Task ShowMessage(Visual v, string text, string phone) => Dialog<bool>(v, "Tin nhắn gửi khách", close =>
    {
        var box = new TextBox { Text = text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 110 };
        return Col(12, T($"Sao chép rồi gửi qua Zalo / SMS cho khách{(phone != "" ? " (" + phone + ")" : "")}.", "muted"), box,
            Footer(Btn("Sao chép", () => CopyText(v, text)), Btn("Xong", () => close(true), "primary")));
    }, 520);

    async Task Edit(Reservation? r)
    {
        var res = await Dialog<(DateTime time, int people, string name, string phone, string note, string source)?>(this, r == null ? "Đặt bàn cho khách gọi điện" : "Sửa đặt bàn " + r.Code, close =>
        {
            var t = r?.Time ?? DateTime.Now.AddHours(1);
            var date = new CalendarDatePicker { SelectedDate = r == null ? _day : t.Date, SelectedDateFormat = CalendarDatePickerFormat.Custom, CustomDateFormatString = "dd/MM/yyyy" };
            var time = Input(t.ToString("HH:mm"), "18:30"); var people = Input((r?.People ?? 2).ToString());
            var name = Input(r?.Name ?? ""); var phone = Input(r?.Phone ?? ""); var note = Input(r?.Note ?? "");
            var src = new ComboBox { ItemsSource = new[] { "Điện thoại", "Zalo", "Facebook", "Khách đến hẹn" }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
            return Col(12, Cols("*,10,*,10,*", Field("Ngày", date), null, Field("Giờ (HH:mm)", time), null, Field("Số người", people)),
                Cols("*,10,*", Field("Tên khách", name), null, Field("Số điện thoại", phone)), Field("Ghi chú", note), r == null ? Field("Nguồn", src) : null,
                Footer(Btn("Huỷ", () => close(null)), Btn("Lưu", () =>
                {
                    if (!TimeSpan.TryParse(time.Text, out var ts)) { Toast(this, "Giờ không hợp lệ (ví dụ 18:30)", true); return; }
                    close(((date.SelectedDate ?? _day).Date + ts, (int)ParseNum(people.Text), name.Text ?? "", phone.Text ?? "", note.Text ?? "", src.SelectedItem as string ?? ""));
                }, "primary")));
        }, 560);
        if (res is not { } x) return;
        var saved = Store.Use(db => BookingService.Save(db, App.Me, r?.Id, x.time, x.people, x.name, x.phone, x.note, x.source, r == null ? new List<int>() : null, null));
        _sel = saved.Id; _day = x.time.Date; _pick.SelectedDate = _day;
        Toast(this, "Đã lưu"); Load();
    }

    async Task LinkDialog()
    {
        var url = Net.BaseUrl(Store.Use(db => db.GetSettings())) + "/dat-ban";
        await Dialog<bool>(this, "Link đặt bàn online", close => Col(12,
            T("Gửi link này cho khách hoặc dán lên Facebook / Zalo. Khách dùng Wi-Fi của quán (hoặc cấu hình tên miền trong Cài đặt) mới mở được.", "muted"),
            new TextBox { Text = url, IsReadOnly = true },
            new Border { HorizontalAlignment = HorizontalAlignment.Center, Child = QrImage(url, 200) },
            Footer(Btn("Sao chép link", () => CopyText(this, url)), Btn("In mã QR", () => Printer.Print(this, new PrintDoc("QR đặt bàn", "receipt", new() { PLine.C(Store.Use(db => db.GetSettings().ShopName), true, 1.3), PLine.C("Quét mã để đặt bàn trước"), PLine.Qr(url), PLine.C(url, false, 0.8) }))),
                Btn("Xong", () => close(true), "primary"))), 480);
    }
}
