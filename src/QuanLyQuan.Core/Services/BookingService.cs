using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;

namespace QuanLyQuan.Services;

public record SlotInfo(string Time, bool Full, bool Past);
public record TableChoice(int Id, string Name, int Seats, string Area, bool Taken, bool Selected);

/// <summary>Đặt bàn trước: khách đặt online + quầy quản lý.</summary>
public static class BookingService
{
    public static readonly string[] Slots = { "07:00", "08:00", "09:00", "10:00", "11:00", "11:30", "12:00", "13:00", "17:00", "17:30", "18:00", "18:30", "19:00", "19:30", "20:00", "20:30" };

    public static DateTime ParseDT(string date, string time)
    {
        if (!DateTime.TryParseExact($"{date} {time}", "yyyy-MM-dd HH:mm", null, System.Globalization.DateTimeStyles.None, out var dt))
            throw new BusinessException("Ngày giờ không hợp lệ");
        return dt;
    }

    static string Digits(string? s) => new((s ?? "").Where(char.IsDigit).ToArray());
    public static List<int> Ids(this Reservation r) => r.TableIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();

    public static string TableNames(AppDb db, Reservation r)
    {
        var ids = r.Ids();
        var names = db.Tables.Where(t => ids.Contains(t.Id)).ToDictionary(t => t.Id, t => t.Name);
        return string.Join(" + ", ids.Select(i => names.GetValueOrDefault(i, "?")));
    }

    public static List<SlotInfo> SlotsFor(AppDb db, DateTime day)
    {
        day = day.Date;
        var seats = db.Tables.Where(t => t.Active).Sum(t => t.Seats);
        var resv = db.Reservations.Where(r => r.Time >= day && r.Time < day.AddDays(1) && (r.Status == "pending" || r.Status == "confirmed")).ToList();
        return Slots.Select(t =>
        {
            var dt = ParseDT(day.ToString("yyyy-MM-dd"), t);
            var people = resv.Where(r => Math.Abs((r.Time - dt).TotalMinutes) < 60).Sum(r => r.People);
            return new SlotInfo(t, people >= seats * 0.6, dt < DateTime.Now.AddMinutes(30));
        }).ToList();
    }

    public static Reservation CustomerBook(AppDb db, string date, string time, int people, string? name, string? phone, string? note)
    {
        var s = db.GetSettings();
        if (!s.OnlineBooking) throw new BusinessException("Quán đang tạm ngưng nhận đặt bàn online");
        var dt = ParseDT(date, time);
        if (dt < DateTime.Now) throw new BusinessException("Giờ đặt đã qua");
        if (dt > DateTime.Now.AddDays(60)) throw new BusinessException("Chỉ nhận đặt trước tối đa 60 ngày");
        if (people < 1 || people > 100) throw new BusinessException("Số người không hợp lệ");
        var n = (name ?? "").Trim(); var p = Digits(phone);
        if (n.Length < 2) throw new BusinessException("Vui lòng nhập họ tên");
        if (p.Length < 9 || p.Length > 12) throw new BusinessException("Số điện thoại không hợp lệ");
        var r = new Reservation { Code = db.NextCode("DB"), Time = dt, People = people, Name = n, Phone = p, Note = (note ?? "").Trim(), Source = "Website" };
        db.Reservations.Add(r); db.SaveChanges();
        return r;
    }

    public static Reservation Lookup(AppDb db, string code, string? phone)
    {
        var p = Digits(phone);
        return db.Reservations.FirstOrDefault(x => x.Code == code && x.Phone == p) ?? throw new BusinessException("Không tìm thấy lượt đặt bàn", 404);
    }

    public static void CustomerCancel(AppDb db, string code, string? phone)
    {
        var r = Lookup(db, code, phone);
        if (r.Status is "arrived" or "noshow") throw new BusinessException("Lượt đặt này đã kết thúc");
        r.Status = "cancelled"; db.SaveChanges();
    }

    public static List<Reservation> ForDay(AppDb db, DateTime day) =>
        db.Reservations.AsNoTracking().Where(r => r.Time >= day.Date && r.Time < day.Date.AddDays(1)).OrderBy(r => r.Time).ToList();

    public static int PendingCount(AppDb db) => db.Reservations.Count(r => r.Status == "pending" && r.Time >= DateTime.Today);

    public static Reservation Save(AppDb db, Staff me, int? id, DateTime time, int people, string name, string? phone, string? note, string? source, List<int>? tableIds, long? deposit)
    {
        me.Require(Perm.Order);
        if (string.IsNullOrWhiteSpace(name)) throw new BusinessException("Nhập tên khách");
        Reservation r;
        if (id == null) { r = new Reservation { Code = db.NextCode("DB"), Status = "confirmed", Source = string.IsNullOrWhiteSpace(source) ? "Điện thoại" : source! }; db.Reservations.Add(r); }
        else r = db.Reservations.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        r.Time = time; r.People = Math.Max(1, people); r.Name = name.Trim(); r.Phone = Digits(phone); r.Note = note ?? "";
        if (tableIds != null) r.TableIds = string.Join(",", tableIds.Distinct());
        if (deposit != null) r.Deposit = Math.Max(0, deposit.Value);
        db.SaveChanges();
        return r;
    }

    public static void SetTables(AppDb db, Staff me, int id, List<int> tableIds, long deposit)
    {
        me.Require(Perm.Order);
        var r = db.Reservations.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        r.TableIds = string.Join(",", tableIds.Distinct()); r.Deposit = Math.Max(0, deposit);
        db.SaveChanges();
    }

    /// <summary>Đổi trạng thái; trả về tin nhắn soạn sẵn cho khách (nếu có).</summary>
    public static string SetStatus(AppDb db, Staff me, int id, string status)
    {
        me.Require(Perm.Order);
        var r = db.Reservations.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        if (status is not ("confirmed" or "noshow" or "cancelled" or "pending")) throw new BusinessException("Trạng thái không hợp lệ");
        r.Status = status; db.SaveChanges();
        var s = db.GetSettings();
        var tables = TableNames(db, r);
        return status switch
        {
            "confirmed" => $"{s.ShopName} xác nhận đặt bàn {r.Code}: {r.Time:HH:mm} ngày {r.Time:dd/MM/yyyy}, {r.People} người{(r.TableIds != "" ? ", " + tables : "")}. Quán giữ bàn {s.HoldMinutes} phút sau giờ hẹn. Cảm ơn {r.Name}!",
            "cancelled" => $"{s.ShopName} xin thông báo lượt đặt bàn {r.Code} lúc {r.Time:HH:mm} {r.Time:dd/MM} đã được huỷ.",
            _ => ""
        };
    }

    public static int Arrive(AppDb db, Staff me, int id)
    {
        me.Require(Perm.Order);
        var r = db.Reservations.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        var ids = r.Ids();
        var o = OrderService.OpenForTable(db, ids.Count > 0 ? ids[0] : null, r.People, me.Name);
        if (o.Guests == 0) o.Guests = r.People;
        o.ReservationId = r.Id;
        if (ids.Count > 1) o.Note = $"Đặt bàn {r.Code} ({r.Name}) – ghép {ids.Count} bàn";
        r.Status = "arrived"; r.OrderId = o.Id;
        db.SaveChanges();
        return o.Id;
    }

    public static List<TableChoice> TablesFor(AppDb db, int id)
    {
        var r = db.Reservations.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        var tables = db.Tables.Where(t => t.Active).OrderBy(t => t.AreaId).ThenBy(t => t.Sort).ToList();
        var areas = db.Areas.ToDictionary(a => a.Id, a => a.Name);
        var taken = db.Reservations.Where(x => x.Id != r.Id && (x.Status == "pending" || x.Status == "confirmed") && x.Time > r.Time.AddHours(-2) && x.Time < r.Time.AddHours(2)).ToList()
            .SelectMany(x => x.Ids()).ToHashSet();
        var mine = r.Ids().ToHashSet();
        return tables.Select(t => new TableChoice(t.Id, t.Name, t.Seats, areas.GetValueOrDefault(t.AreaId, ""), taken.Contains(t.Id), mine.Contains(t.Id))).ToList();
    }
}
