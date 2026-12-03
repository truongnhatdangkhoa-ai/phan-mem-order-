using System.Drawing;
using System.Drawing.Printing;
using System.Runtime.Versioning;
using Avalonia.Controls;
using Avalonia.Layout;
using QuanLyQuan.Services;
using static QuanLyQuan.App.Ui;
using AvColor = Avalonia.Media;
using AvVisual = Avalonia.Visual;

namespace QuanLyQuan.App.Printing;

/// <summary>
/// In phiếu khổ 80mm thẳng ra máy in Windows (máy in nhiệt hoặc máy in thường).
/// Máy in theo vai trò: hoá đơn / bếp / pha chế (chọn trong Cài đặt quán). Có chế độ xem trước.
/// </summary>
public static class Printer
{
    /// <summary>Danh sách máy in đã cài trên máy.</summary>
    public static List<string> Installed()
    {
        if (!OperatingSystem.IsWindows()) return new();
        try { return PrinterSettings.InstalledPrinters.Cast<string>().ToList(); } catch { return new(); }
    }

    public static string PrinterFor(Data.ShopSettings s, string role) => role switch
    {
        "kitchen" => s.PrinterKitchen != "" ? s.PrinterKitchen : s.PrinterReceipt,
        "bar" => s.PrinterBar != "" ? s.PrinterBar : s.PrinterReceipt,
        _ => s.PrinterReceipt,
    };

    /// <summary>In 1 hoặc nhiều phiếu. Bật "Xem trước" trong cài đặt (hoặc preview=true) thì mở cửa sổ xem trước có nút In.</summary>
    public static async Task Print(AvVisual owner, IEnumerable<PrintDoc> docs, bool preview = false)
    {
        var s = Store.Use(db => db.GetSettings());
        foreach (var d in docs)
        {
            if (preview || s.PrintPreview || !OperatingSystem.IsWindows()) await Preview(owner, d, PrinterFor(s, d.Role));
            else
            {
                try { PrintNow(d, PrinterFor(s, d.Role)); Toast(owner, $"Đang in: {d.Title}"); }
                catch (Exception e) { App.LogError(e); await Message(owner, $"Không in được \"{d.Title}\": {e.Message}\n\nKiểm tra máy in trong Cài đặt quán → Máy in.", "Lỗi in"); }
            }
        }
    }

    public static Task Print(AvVisual owner, PrintDoc doc, bool preview = false) => Print(owner, new[] { doc }, preview);

    static async Task Preview(AvVisual owner, PrintDoc doc, string printer)
    {
        await Dialog<bool>(owner, doc.Title, close =>
        {
            var paper = new Border { Background = AvColor.Brushes.White, Width = 330, Padding = new Avalonia.Thickness(14), HorizontalAlignment = HorizontalAlignment.Center, BoxShadow = AvColor.BoxShadows.Parse("0 1 6 0 #33000000"), Child = Render(doc) };
            var buttons = new List<Control> { Btn("Đóng", () => close(false)) };
            if (OperatingSystem.IsWindows())
                buttons.Add(Btn("In" + (printer != "" ? $" ({printer})" : ""), () => { PrintNow(doc, printer); close(true); }, "primary"));
            else buttons.Insert(0, T("(Chỉ in được trên Windows)", "muted"));
            return Col(14, new Border { Background = Bg, Padding = new Avalonia.Thickness(16), Child = paper }, Footer(buttons.ToArray()));
        }, 420);
    }

    /// <summary>Dựng phiếu thành control (để xem trước / chụp ảnh).</summary>
    public static Control Render(PrintDoc doc)
    {
        var p = new StackPanel { Spacing = 2 };
        foreach (var l in doc.Lines)
        {
            double fs = 13 * l.Size;
            var w = l.Bold ? AvColor.FontWeight.Bold : AvColor.FontWeight.Normal;
            switch (l.Kind)
            {
                case PKind.Rule: p.Children.Add(new Border { Height = 1, BorderBrush = AvColor.Brushes.Black, BorderThickness = new Avalonia.Thickness(0, 0, 0, 1), Margin = new Avalonia.Thickness(0, 4) }); break;
                case PKind.Gap: p.Children.Add(new Border { Height = 8 }); break;
                case PKind.Qr: p.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Center, Child = QrImage(l.QrText!, 150) }); break;
                case PKind.Row:
                    var g = Cols("*,Auto", new TextBlock { Text = l.Left, FontSize = fs, FontWeight = w, TextWrapping = AvColor.TextWrapping.Wrap, Foreground = AvColor.Brushes.Black },
                        new TextBlock { Text = l.Right, FontSize = fs, FontWeight = w, Margin = new Avalonia.Thickness(8, 0, 0, 0), Foreground = AvColor.Brushes.Black });
                    p.Children.Add(g); break;
                default:
                    p.Children.Add(new TextBlock { Text = l.Left, FontSize = fs, FontWeight = w, TextWrapping = AvColor.TextWrapping.Wrap, Foreground = AvColor.Brushes.Black,
                        TextAlignment = l.Align == PAlign.Center ? AvColor.TextAlignment.Center : l.Align == PAlign.Right ? AvColor.TextAlignment.Right : AvColor.TextAlignment.Left });
                    break;
            }
        }
        return p;
    }

    // ================= In thật trên Windows =================
    const float WidthMm = 72f;   // vùng in của giấy 80mm

    [SupportedOSPlatform("windows")]
    public static void PrintNow(PrintDoc doc, string printer)
    {
        using var pd = new PrintDocument { DocumentName = doc.Title };
        if (printer != "") pd.PrinterSettings.PrinterName = printer;
        if (!pd.PrinterSettings.IsValid) throw new BusinessException($"Không tìm thấy máy in \"{printer}\"");
        PrintWith(pd, doc);
    }

    [SupportedOSPlatform("windows")]
    public static void PrintWith(PrintDocument pd, PrintDoc doc)
    {
        pd.DocumentName = doc.Title;
        pd.PrintController = new StandardPrintController();
        // chiều dài giấy cuộn: đo trước nội dung
        float heightMm;
        using (var bmp = new Bitmap(10, 10))
        using (var g = Graphics.FromImage(bmp)) { g.PageUnit = GraphicsUnit.Millimeter; heightMm = Draw(g, doc, measureOnly: true) + 12; }
        pd.DefaultPageSettings.Margins = new Margins(10, 10, 10, 10);
        pd.DefaultPageSettings.PaperSize = new PaperSize("Phieu 80mm", 315, (int)Math.Ceiling(heightMm / 25.4f * 100));
        pd.PrintPage += (_, e) => { e.Graphics!.PageUnit = GraphicsUnit.Millimeter; Draw(e.Graphics, doc, false); e.HasMorePages = false; };
        pd.Print();
    }

    [SupportedOSPlatform("windows")]
    static float Draw(Graphics g, PrintDoc doc, bool measureOnly)
    {
        float y = 2, x = 2, w = WidthMm;
        using var brush = new SolidBrush(System.Drawing.Color.Black);
        using var pen = new Pen(System.Drawing.Color.Black, 0.2f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
        foreach (var l in doc.Lines)
        {
            using var font = new Font("Arial", 9f * (float)l.Size, l.Bold ? System.Drawing.FontStyle.Bold : System.Drawing.FontStyle.Regular);
            switch (l.Kind)
            {
                case PKind.Rule:
                    if (!measureOnly) g.DrawLine(pen, x, y + 1.5f, x + w, y + 1.5f);
                    y += 3; break;
                case PKind.Gap: y += 3; break;
                case PKind.Qr:
                    {
                        var size = 38f;
                        if (!measureOnly)
                        {
                            using var ms = new MemoryStream(Qr.Png(l.QrText!, 6));
                            using var img = System.Drawing.Image.FromStream(ms);
                            g.DrawImage(img, x + (w - size) / 2, y, size, size);
                        }
                        y += size + 1; break;
                    }
                case PKind.Row:
                    {
                        var rightW = string.IsNullOrEmpty(l.Right) ? 0 : g.MeasureString(l.Right, font).Width;
                        var leftRect = new RectangleF(x, y, w - rightW - 1, 1000);
                        var leftH = g.MeasureString(l.Left, font, (int)Math.Max(1, leftRect.Width)).Height;
                        if (!measureOnly)
                        {
                            g.DrawString(l.Left, font, brush, leftRect);
                            if (rightW > 0) g.DrawString(l.Right, font, brush, x + w - rightW, y);
                        }
                        y += Math.Max(leftH, font.GetHeight(g)) + 0.3f; break;
                    }
                default:
                    {
                        var fmt = new StringFormat { Alignment = l.Align == PAlign.Center ? StringAlignment.Center : l.Align == PAlign.Right ? StringAlignment.Far : StringAlignment.Near };
                        var rect = new RectangleF(x, y, w, 1000);
                        var h = g.MeasureString(l.Left, font, (int)w, fmt).Height;
                        if (!measureOnly) g.DrawString(l.Left, font, brush, rect, fmt);
                        y += h + 0.3f; break;
                    }
            }
        }
        return y;
    }

    /// <summary>In mã QR các bàn trên giấy A4 (3 cột × 4 hàng mỗi trang) bằng máy in hoá đơn hoặc máy in mặc định.</summary>
    public static async Task PrintQrCards(AvVisual owner, List<QrCard> cards)
    {
        if (cards.Count == 0) return;
        if (!OperatingSystem.IsWindows()) { await Message(owner, "Chỉ in được trên Windows.", "In mã QR"); return; }
        var printers = Installed();
        var chosen = await Dialog<string>(owner, "In mã QR các bàn", close =>
        {
            var cb = new ComboBox { ItemsSource = printers, SelectedIndex = printers.Count > 0 ? 0 : -1, HorizontalAlignment = HorizontalAlignment.Stretch };
            try { var def = new PrinterSettings().PrinterName; var i = printers.IndexOf(def); if (i >= 0) cb.SelectedIndex = i; } catch { }
            return Col(12, T($"In {cards.Count} mã QR trên giấy A4 (12 mã mỗi trang). Nên dùng máy in thường, không dùng máy in nhiệt 80mm."),
                Field("Máy in", cb), Footer(Btn("Huỷ", () => close(null)), Btn("In", () => close(cb.SelectedItem as string ?? ""), "primary")));
        }, 460);
        if (chosen == null) return;
        try { PrintQrNow(cards, chosen); Toast(owner, "Đang in mã QR"); }
        catch (Exception e) { await Message(owner, "Không in được: " + e.Message, "Lỗi in"); }
    }

    [SupportedOSPlatform("windows")]
    static void PrintQrNow(List<QrCard> cards, string printer)
    {
        using var pd = new PrintDocument { DocumentName = "Ma QR cac ban" };
        if (printer != "") pd.PrinterSettings.PrinterName = printer;
        int idx = 0;
        pd.PrintPage += (_, e) =>
        {
            var g = e.Graphics!; g.PageUnit = GraphicsUnit.Millimeter;
            float cw = 62, ch = 68, x0 = 8, y0 = 8;
            using var big = new Font("Arial", 16, System.Drawing.FontStyle.Bold);
            using var small = new Font("Arial", 8);
            using var pen = new Pen(System.Drawing.Color.Black, 0.4f);
            var center = new StringFormat { Alignment = StringAlignment.Center };
            for (int k = 0; k < 12 && idx < cards.Count; k++, idx++)
            {
                var c = cards[idx];
                float x = x0 + (k % 3) * (cw + 4), y = y0 + (k / 3) * (ch + 4);
                g.DrawRectangle(pen, x, y, cw, ch);
                g.DrawString(c.Shop, small, Brushes.Black, new RectangleF(x, y + 2, cw, 5), center);
                g.DrawString(c.Table, big, Brushes.Black, new RectangleF(x, y + 6, cw, 9), center);
                using var ms = new MemoryStream(Qr.Png(c.Url, 6));
                using var img = System.Drawing.Image.FromStream(ms);
                g.DrawImage(img, x + (cw - 38) / 2, y + 16, 38, 38);
                g.DrawString("Quét mã để xem menu & gọi món\nKhông cần cài app", small, Brushes.Black, new RectangleF(x, y + 55, cw, 10), center);
            }
            e.HasMorePages = idx < cards.Count;
        };
        pd.Print();
    }
}
