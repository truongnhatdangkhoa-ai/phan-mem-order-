using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using QuanLyQuan.App.Printing;
using QuanLyQuan.Data;
using QuanLyQuan.Services;
using static QuanLyQuan.App.Ui;
using static QuanLyQuan.App.Views.PageKit;

namespace QuanLyQuan.App.Views;

/// <summary>Cài đặt quán: thông tin, khu vực & bàn + mã QR, thuế phí, VietQR, máy in, order điện thoại, mạng, sao lưu.</summary>
public sealed class SettingsView : UserControl, IPage
{
    public string Title => "Cài đặt quán";
    readonly ContentControl _body = new();
    ShopSettings _s = null!;

    public SettingsView()
    {
        Content = Page("Cài đặt quán", T("Chỉ chủ quán / quản lý được sửa", "muted"), Btn("Lưu cài đặt", () => Save(), "primary"), _body);
        Load();
    }

    readonly Dictionary<string, Control> _f = new();
    TextBox Tx(string key, string value, string? ph = null) { var t = Input(value, ph); _f[key] = t; return t; }
    CheckBox Ck(string key, bool value, string text) { var c = new CheckBox { Content = text, IsChecked = value }; _f[key] = c; return c; }
    string S(string k) => (_f[k] as TextBox)?.Text ?? "";
    bool C(string k) => (_f[k] as CheckBox)?.IsChecked == true;

    void Load()
    {
        _s = Store.Use(db => db.GetSettings());
        var s = _s; _f.Clear();
        var areas = Store.Use(SettingsService.Areas);
        var info = Card(Col(10, T("Thông tin quán (in trên hoá đơn)", "section"), Field("Tên quán", Tx("name", s.ShopName)), Field("Địa chỉ", Tx("addr", s.Address)),
            Field("Số điện thoại", Tx("phone", s.Phone)), Field("Wi-Fi in cuối hoá đơn", Tx("wifi", s.Wifi, "Tên mạng · mật khẩu"))));

        var areaList = new StackPanel { Spacing = 6 };
        foreach (var (a, tables) in areas)
            areaList.Children.Add(new Border { BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 6),
                Child = Cols("*,Auto,8,Auto", T(a.Name, bold: true), T($"{tables.Count} bàn", "muted"), null, Btn("Sửa bàn", () => AreaDialog(a.Id), "small")) });
        var areaCard = Card(Col(10, T("Khu vực & bàn", "section"), areaList, Btn("+ Thêm khu vực", async () =>
        {
            var n = await Prompt(this, "Thêm khu vực", "Tên khu vực (ví dụ: Tầng 3)");
            if (string.IsNullOrWhiteSpace(n)) return;
            var a = Store.Use(db => SettingsService.SaveArea(db, App.Me, null, n)); Load(); await AreaDialog(a.Id);
        }), Note("Mỗi bàn có một mã QR riêng để khách gọi món."), Btn("In mã QR tất cả bàn", () => Printer.PrintQrCards(this, Store.Use(db => PrintDocs.TableQrCards(db))), "dark")));

        var round = new ComboBox { ItemsSource = new[] { "Không làm tròn", "Đến 100đ", "Đến 500đ", "Đến 1.000đ" }, SelectedIndex = s.RoundTo switch { 100 => 1, 500 => 2, 1000 => 3, _ => 0 }, HorizontalAlignment = HorizontalAlignment.Stretch };
        _f["round"] = round;
        var tax = Card(Col(10, T("Thuế, phí & làm tròn", "section"), Cols("*,10,*", Field("VAT (%)", Tx("vat", s.VatPct.ToString("0.#"))), null, Field("Phí dịch vụ (%)", Tx("svc", s.ServicePct.ToString("0.#")))),
            Field("Làm tròn tổng tiền", round), Field("Giảm giá thẻ thành viên (%)", Tx("member", s.MemberDiscountPct.ToString("0.#")))));

        var banks = Qr.Banks.ToList();
        var bank = new ComboBox { ItemsSource = new[] { "— Chọn ngân hàng —" }.Concat(banks.Select(b => b.name)).ToList(), SelectedIndex = banks.FindIndex(b => b.bin == s.BankBin) + 1, HorizontalAlignment = HorizontalAlignment.Stretch };
        _f["bank"] = bank;
        var vietqr = Card(Col(10, T("Thanh toán chuyển khoản (VietQR)", "section"), Field("Ngân hàng", bank), Field("Số tài khoản", Tx("acc", s.BankAccount)), Field("Tên chủ tài khoản", Tx("owner", s.BankOwner)),
            T("Mã QR trên hoá đơn và trên điện thoại khách tự điền số tiền + số hoá đơn. Khách quét bằng bất kỳ app ngân hàng nào.", "muted")));

        var printers = Printer.Installed();
        ComboBox Pr(string key, string value)
        {
            var list = new[] { "(Máy in mặc định của Windows)" }.Concat(printers).ToList();
            if (value != "" && !printers.Contains(value)) list.Add(value);
            var cb = new ComboBox { ItemsSource = list, SelectedIndex = value == "" ? 0 : list.IndexOf(value), HorizontalAlignment = HorizontalAlignment.Stretch };
            _f[key] = cb; return cb;
        }
        var testPrint = Btn("In thử", () => Printer.Print(this, new PrintDoc("In thử", "receipt", new() { PLine.C(_s.ShopName, true, 1.3), PLine.C("IN THỬ MÁY IN HOÁ ĐƠN"), PLine.Rule(), PLine.R("Cà phê sữa đá", "25.000"), PLine.R("TỔNG CỘNG", "25.000đ", true, 1.3), PLine.Rule(), PLine.C(DateTime.Now.ToString("HH:mm dd/MM/yyyy")) })));
        var printerCard = Card(Col(10, T("Máy in", "section"),
            printers.Count == 0 && !OperatingSystem.IsWindows() ? Note("Chỉ chọn được máy in khi chạy trên Windows.", "warn") : null,
            Field("Máy in hoá đơn (quầy thu ngân)", Pr("prReceipt", s.PrinterReceipt)), Field("Máy in phiếu bếp", Pr("prKitchen", s.PrinterKitchen)), Field("Máy in phiếu pha chế", Pr("prBar", s.PrinterBar)),
            Ck("autoKitchen", s.AutoPrintKitchen, "Gửi bếp là in phiếu bếp / pha chế luôn"), Ck("preview", s.PrintPreview, "Xem trước khi in"),
            T("Máy in nhiệt khổ 80mm: cài driver của máy in trên Windows rồi chọn ở đây. Bếp / pha chế để trống = in chung máy hoá đơn.", "muted"), testPrint));

        var phone = Card(Col(8, T("Order điện thoại & đặt bàn", "section"), Ck("qr", s.QrOrderEnabled, "Cho khách gọi món qua mã QR"), Ck("auto", s.QrAutoAccept, "Tự gửi bếp, không cần thu ngân xác nhận"),
            Ck("cancel", s.CustomerCanCancel, "Cho khách tự huỷ khi quán chưa xác nhận"), Ck("booking", s.OnlineBooking, "Nhận đặt bàn online"),
            Cols("*,10,*,10,*", Field("Giữ bàn sau giờ hẹn (phút)", Tx("hold", s.HoldMinutes.ToString())), null, Field("Hao hụt cho phép (%)", Tx("waste", s.WasteAllowPct.ToString("0.#"))), null, Field("Dự phòng dự trù (%)", Tx("buffer", s.ForecastBufferPct.ToString("0.#"))))));

        var net = Card(Col(8, T("Mạng & địa chỉ cho điện thoại khách", "section"),
            App.PhoneError != "" ? Note(App.PhoneError, "bad") : null,
            T("Địa chỉ đang dùng trong mã QR: " + Net.BaseUrl(s), bold: true),
            T($"IP của máy này: {string.Join(", ", Net.LanIps().DefaultIfEmpty("không tìm thấy"))} · cổng {Net.Port}. Điện thoại khách phải bắt cùng Wi-Fi. Lần đầu chạy, Windows có thể hỏi cho phép mạng – hãy chọn “Allow”.", "muted"),
            Field("Địa chỉ cố định (không bắt buộc)", Tx("base", s.PublicBaseUrl, $"Ví dụ: http://192.168.1.10:{Net.Port}")),
            T("Nên đặt IP tĩnh cho máy quầy trong router để mã QR in ra dùng lâu dài.", "muted")));

        var backup = Card(Col(10, T("Sao lưu dữ liệu", "section"), Field("Tự sao lưu mỗi ngày lúc (giờ)", Tx("bhour", s.BackupHour.ToString())),
            T("Lần sao lưu gần nhất: " + (s.LastBackup?.ToString("HH:mm dd/MM/yyyy") ?? "chưa có")),
            T("Dữ liệu ở: " + Store.DataDir, "muted"),
            Row(8, Btn("Sao lưu ngay", () => { var f = Store.RunBackup(); Store.Use(db => { db.GetSettings().LastBackup = DateTime.Now; db.SaveChanges(); }); Toast(this, "Đã sao lưu: " + Path.GetFileName(f)); Load(); }),
                Btn("Mở thư mục sao lưu", () => OpenPath(Path.Combine(Store.DataDir, "backups")))),
            new Border { Height = 1, Background = Line },
            T("Bắt đầu dùng thật: xoá toàn bộ hoá đơn, đặt bàn, chấm công, lịch sử kho đã thử. Giữ lại thực đơn, bàn, nhân viên, nguyên liệu.", size: 13),
            Btn("Xoá dữ liệu bán hàng thử…", () => Reset(), "danger")));

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,*,16,*") };
        Control ColOf(params Control[] cs) => Col(16, cs);
        var c1 = ColOf(info, tax, vietqr); var c2 = ColOf(areaCard, phone); var c3 = ColOf(printerCard, net, backup);
        Grid.SetColumn(c1, 0); Grid.SetColumn(c2, 2); Grid.SetColumn(c3, 4);
        grid.Children.Add(c1); grid.Children.Add(c2); grid.Children.Add(c3);
        _body.Content = grid;
    }

    void Save()
    {
        string P(string k) { var cb = (ComboBox)_f[k]; return cb.SelectedIndex <= 0 ? "" : cb.SelectedItem as string ?? ""; }
        var bankIdx = ((ComboBox)_f["bank"]).SelectedIndex;
        var r = new ShopSettings
        {
            ShopName = S("name"), Address = S("addr"), Phone = S("phone"), Wifi = S("wifi"),
            VatPct = ParseNum(S("vat")), ServicePct = ParseNum(S("svc")), MemberDiscountPct = ParseNum(S("member")),
            RoundTo = ((ComboBox)_f["round"]).SelectedIndex switch { 1 => 100, 2 => 500, 3 => 1000, _ => 0 },
            BankBin = bankIdx > 0 ? Qr.Banks[bankIdx - 1].bin : "", BankAccount = S("acc"), BankOwner = S("owner"),
            QrOrderEnabled = C("qr"), QrAutoAccept = C("auto"), CustomerCanCancel = C("cancel"), OnlineBooking = C("booking"),
            HoldMinutes = (int)ParseNum(S("hold")), WasteAllowPct = ParseNum(S("waste")), ForecastBufferPct = ParseNum(S("buffer")),
            PublicBaseUrl = S("base"), BackupHour = (int)ParseNum(S("bhour")),
            PrinterReceipt = P("prReceipt"), PrinterKitchen = P("prKitchen"), PrinterBar = P("prBar"), AutoPrintKitchen = C("autoKitchen"), PrintPreview = C("preview"),
        };
        Store.Use(db => SettingsService.Save(db, App.Me, r));
        Toast(this, "Đã lưu cài đặt"); Load();
    }

    async Task AreaDialog(int areaId)
    {
        var (area, tables) = Store.Use(SettingsService.Areas).First(x => x.area.Id == areaId);
        var res = await Dialog<string>(this, "Khu vực: " + area.Name, close =>
        {
            var name = Input(area.Name);
            var rows = new StackPanel { Spacing = 4 };
            var edits = new List<(DiningTable t, TextBox n, TextBox s)>();
            foreach (var t in tables)
            {
                var n = Input(t.Name); var s = Input(t.Seats.ToString(), width: 70);
                edits.Add((t, n, s));
                rows.Children.Add(Cols("*,8,Auto,8,Auto", n, null, Row(4, s, T("chỗ", "muted")), null, Row(4,
                    Btn("In QR", () => Printer.PrintQrCards(this, Store.Use(db => PrintDocs.TableQrCards(db, tableId: t.Id))), "small"),
                    Btn("Đổi mã QR", async () => { if (await Confirm(this, "Tạo mã QR mới cho bàn này? Mã QR cũ đã in sẽ không dùng được nữa.", "Tạo mã mới")) { Store.Use(db => SettingsService.NewToken(db, App.Me, t.Id)); Toast(this, "Đã đổi mã – nhớ in lại QR"); } }, "small"),
                    Btn("Xoá", () => { Store.Use(db => SettingsService.DeleteTable(db, App.Me, t.Id)); close("reopen"); }, "small danger"))));
            }
            var cnt = Input("1", width: 70); var seats = Input("4", width: 70);
            return Col(12, Cols("*,8,Auto", Field("Tên khu vực", name), null, Btn("Đổi tên", () => { Store.Use(db => SettingsService.SaveArea(db, App.Me, area.Id, name.Text ?? "")); close("reload"); })),
                rows.Children.Count > 0 ? (Control)Card(rows, 10) : T("Chưa có bàn", "muted"),
                Row(8, T("Thêm"), cnt, T("bàn, mỗi bàn"), seats, T("chỗ"), Btn("+ Thêm bàn", () => { Store.Use(db => SettingsService.AddTables(db, App.Me, area.Id, (int)ParseNum(cnt.Text), (int)ParseNum(seats.Text))); close("reopen"); })),
                Footer(Btn("Xoá khu vực", () => { Store.Use(db => SettingsService.DeleteArea(db, App.Me, area.Id)); close("reload"); }, "danger"), Btn("Đóng", () => close(null)),
                    Btn("Lưu tên & số chỗ", () => { Store.Use(db => { foreach (var e in edits) SettingsService.SaveTable(db, App.Me, e.t.Id, e.n.Text ?? "", (int)ParseNum(e.s.Text)); }); close("reload"); }, "primary")));
        }, 760);
        if (res == null) return;
        Load();
        if (res == "reopen") await AreaDialog(areaId);
    }

    async Task Reset()
    {
        var r = await Dialog<(string, string)?>(this, "Xoá dữ liệu bán hàng thử", close =>
        {
            var pin = PinBox("Mã PIN của bạn"); var c = Input("", "Gõ XOA");
            return Col(12, Note("Sẽ xoá tất cả hoá đơn, order điện thoại, nhật ký huỷ, đặt bàn, chấm công, phiếu nhập và lịch sử kho. Phần mềm tự sao lưu trước khi xoá.", "bad"),
                Field("Mã PIN của bạn", pin), Field("Gõ chữ XOA để xác nhận", c),
                Footer(Btn("Huỷ", () => close(null)), Btn("Xoá dữ liệu", () => close((pin.Text ?? "", c.Text ?? "")), "dangerfill")));
        }, 480);
        if (r is not { } x) return;
        Store.Use(db => SettingsService.ResetSales(db, App.Me, x.Item1, x.Item2));
        Toast(this, "Đã xoá dữ liệu bán hàng thử");
    }
}
