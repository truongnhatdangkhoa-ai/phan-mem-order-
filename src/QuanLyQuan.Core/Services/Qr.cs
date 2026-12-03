using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using QRCoder;
using QuanLyQuan.Data;

namespace QuanLyQuan.Services;

public static class Qr
{
    public static byte[] Png(string text, int pixels = 8)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(pixels);
    }

    public static string DataUri(string text, int pixels = 6) => "data:image/png;base64," + Convert.ToBase64String(Png(text, pixels));

    public static readonly (string bin, string name)[] Banks =
    {
        ("970436", "Vietcombank"), ("970415", "VietinBank"), ("970418", "BIDV"), ("970405", "Agribank"),
        ("970407", "Techcombank"), ("970422", "MB Bank"), ("970416", "ACB"), ("970432", "VPBank"),
        ("970423", "TPBank"), ("970403", "Sacombank"), ("970441", "VIB"), ("970443", "SHB"),
        ("970437", "HDBank"), ("970448", "OCB"), ("970426", "MSB"), ("970440", "SeABank"),
        ("970431", "Eximbank"), ("970449", "LPBank"), ("970428", "Nam A Bank"), ("970409", "Bac A Bank"),
        ("970452", "KienlongBank"), ("970454", "Viet Capital Bank"), ("970429", "SCB"), ("970412", "PVcomBank"),
    };

    static string F(string id, string val) => id + val.Length.ToString("00") + val;

    /// <summary>Chuỗi VietQR (chuẩn EMVCo/NAPAS) – app ngân hàng quét sẽ tự điền số tài khoản, số tiền, nội dung.</summary>
    public static string VietQrPayload(string bin, string account, long amount, string info)
    {
        var acc = F("00", bin) + F("01", account);
        var mai = F("00", "A000000727") + F("01", acc) + F("02", "QRIBFTTA");
        var sb = new StringBuilder();
        sb.Append(F("00", "01"));
        sb.Append(F("01", amount > 0 ? "12" : "11"));
        sb.Append(F("38", mai));
        sb.Append(F("53", "704"));
        if (amount > 0) sb.Append(F("54", amount.ToString()));
        sb.Append(F("58", "VN"));
        var clean = RemoveDiacritics(info);
        if (!string.IsNullOrEmpty(clean)) sb.Append(F("62", F("08", clean.Length > 50 ? clean[..50] : clean)));
        sb.Append("6304");
        var s = sb.ToString();
        return s + Crc16(s).ToString("X4");
    }

    public static ushort Crc16(string s)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.ASCII.GetBytes(s))
        {
            crc ^= (ushort)(b << 8);
            for (int i = 0; i < 8; i++) crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc;
    }

    public static string RemoveDiacritics(string text)
    {
        var norm = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in norm)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            sb.Append(c == 'đ' ? 'd' : c == 'Đ' ? 'D' : c);
        }
        var r = new string(sb.ToString().Where(ch => ch < 128 && (char.IsLetterOrDigit(ch) || ch == ' ' || ch == '-')).ToArray());
        return r.Trim();
    }

    public static string? VietQrForSettings(ShopSettings s, long amount, string info)
    {
        if (string.IsNullOrWhiteSpace(s.BankBin) || string.IsNullOrWhiteSpace(s.BankAccount)) return null;
        return VietQrPayload(s.BankBin.Trim(), s.BankAccount.Trim(), amount, info);
    }
}

public static class Net
{
    public static int Port { get; set; } = 5000;

    public static List<string> LanIps()
    {
        var list = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                foreach (var a in ni.GetIPProperties().UnicastAddresses)
                    if (a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
                        list.Add(a.Address.ToString());
            }
        }
        catch { }
        // ưu tiên địa chỉ mạng LAN thường gặp
        return list.OrderBy(ip => ip.StartsWith("192.168.") ? 0 : ip.StartsWith("10.") ? 1 : ip.StartsWith("172.") ? 2 : 3).ToList();
    }

    public static string BaseUrl(ShopSettings s)
    {
        if (!string.IsNullOrWhiteSpace(s.PublicBaseUrl)) return s.PublicBaseUrl.TrimEnd('/');
        var ip = LanIps().FirstOrDefault() ?? "localhost";
        return $"http://{ip}:{Port}";
    }
}
