using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;

namespace QuanLyQuan.Services;

public record StaffRow(Staff Staff, string Status, string Shift, DateTime? ClockIn)
{
    public string StatusText => Status switch { "on" => "Đang trong ca", "late" => "Chưa chấm công", "done" => "Đã về", "inactive" => "Đã nghỉ việc", _ => "Nghỉ / chưa tới ca" };
}
public record TimeRow(TimeEntry Entry, string Name)
{
    public double Hours => Math.Round(((Entry.Out ?? DateTime.Now) - Entry.In).TotalHours, 2);
}

/// <summary>Nhân viên, mã PIN, quyền, lịch ca, chấm công, lương.</summary>
public static class StaffService
{
    public static readonly (int perm, string text)[] PermList =
    {
        (Perm.Order, "Gọi món, nhận order điện thoại"), (Perm.Pay, "Thanh toán, in hoá đơn"), (Perm.CancelSent, "Giảm giá, huỷ món đã gửi bếp"),
        (Perm.EditMenu, "Sửa thực đơn, giá, định lượng"), (Perm.ViewReports, "Xem báo cáo, lợi nhuận, sản lượng"), (Perm.Admin, "Quản trị: nhân viên, kho, chi phí, cài đặt"),
    };
    public static readonly Dictionary<string, int> RolePerms = new() { ["Chủ quán"] = Perm.All, ["Quản lý"] = 31, ["Thu ngân"] = 3, ["Phục vụ"] = 1, ["Pha chế"] = 1, ["Bếp"] = 1 };

    public static Staff Login(AppDb db, string pin) => Security.ByPin(db, pin) ?? throw new BusinessException("Mã PIN không đúng");

    public static string Clock(AppDb db, string pin, bool clockIn)
    {
        var staff = Security.ByPin(db, pin) ?? throw new BusinessException("Mã PIN không đúng");
        var open = db.TimeEntries.Where(t => t.StaffId == staff.Id && t.Out == null).OrderByDescending(t => t.In).FirstOrDefault();
        string msg;
        if (clockIn)
        {
            if (open != null) throw new BusinessException($"{staff.Name} đã vào ca lúc {open.In:HH:mm}");
            db.TimeEntries.Add(new TimeEntry { StaffId = staff.Id, In = DateTime.Now });
            msg = $"{staff.Name} vào ca lúc {DateTime.Now:HH:mm}";
        }
        else
        {
            if (open == null) throw new BusinessException($"{staff.Name} chưa vào ca");
            open.Out = DateTime.Now;
            msg = $"{staff.Name} ra ca lúc {DateTime.Now:HH:mm} · làm {(open.Out.Value - open.In).TotalHours:0.0} giờ";
        }
        db.SaveChanges();
        return msg;
    }

    public static List<StaffRow> List(AppDb db)
    {
        var staff = db.Staff.AsNoTracking().OrderByDescending(s => s.Active).ThenBy(s => s.Id).ToList();
        var today = DateTime.Today;
        var entries = db.TimeEntries.Where(e => e.In >= today || e.Out == null).ToList();
        var shifts = db.Shifts.Where(s => s.Date == today).ToList();
        var now = DateTime.Now;
        return staff.Select(s =>
        {
            var open = entries.FirstOrDefault(e => e.StaffId == s.Id && e.Out == null);
            var shift = shifts.FirstOrDefault(x => x.StaffId == s.Id);
            string st;
            if (!s.Active) st = "inactive";
            else if (open != null) st = "on";
            else if (entries.Any(e => e.StaffId == s.Id && e.In >= today)) st = "done";
            else if (shift != null && shift.Label != "Nghỉ" && TimeSpan.TryParse(shift.Start, out var start) && now.TimeOfDay > start) st = "late";
            else st = "off";
            return new StaffRow(s, st, shift == null ? "—" : shift.Label == "Nghỉ" ? "Nghỉ" : $"{shift.Start}–{shift.End}", open?.In);
        }).ToList();
    }

    public static int Save(AppDb db, Staff me, int? id, string name, string phone, string role, int perms, long wage, bool active, string? pin)
    {
        me.Require(Perm.Admin);
        if (string.IsNullOrWhiteSpace(name)) throw new BusinessException("Nhập họ tên");
        var s = id == null ? new Staff() : db.Staff.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        if (s.Id == me.Id && (!active || (perms & Perm.Admin) == 0)) throw new BusinessException("Không thể tự khoá hoặc bỏ quyền quản trị của chính mình");
        s.Name = name.Trim(); s.Phone = (phone ?? "").Trim(); s.Role = string.IsNullOrWhiteSpace(role) ? "Phục vụ" : role.Trim();
        s.Perms = perms & Perm.All; s.HourlyWage = Math.Max(0, wage); s.Active = active;
        if (!string.IsNullOrWhiteSpace(pin))
        {
            pin = pin.Trim();
            if (pin.Length < 4 || pin.Length > 8 || !pin.All(char.IsDigit)) throw new BusinessException("Mã PIN phải là 4–8 chữ số");
            var h = AppDb.HashPin(pin);
            if (db.Staff.Any(x => x.PinHash == h && x.Id != s.Id)) throw new BusinessException("Mã PIN này đã có người dùng, chọn mã khác");
            s.PinHash = h;
        }
        else if (id == null) throw new BusinessException("Đặt mã PIN cho nhân viên mới");
        if (id == null) db.Staff.Add(s);
        db.SaveChanges();
        return s.Id;
    }

    public static List<ShiftPlan> Shifts(AppDb db, DateTime weekStart) => db.Shifts.AsNoTracking().Where(s => s.Date >= weekStart.Date && s.Date < weekStart.Date.AddDays(7)).ToList();

    /// <summary>label "Nghỉ" = nghỉ; start trống và label trống = xoá ca.</summary>
    public static void SetShift(AppDb db, Staff me, int staffId, DateTime date, string label, string start, string end)
    {
        me.Require(Perm.Admin);
        db.Shifts.RemoveRange(db.Shifts.Where(s => s.StaffId == staffId && s.Date == date.Date));
        if (label == "Nghỉ") db.Shifts.Add(new ShiftPlan { StaffId = staffId, Date = date.Date, Label = "Nghỉ" });
        else if (!string.IsNullOrWhiteSpace(start))
        {
            if (!TimeSpan.TryParse(start, out _) || !TimeSpan.TryParse(end, out _)) throw new BusinessException("Giờ ca không hợp lệ (ví dụ 06:00)");
            db.Shifts.Add(new ShiftPlan { StaffId = staffId, Date = date.Date, Label = label ?? "", Start = start, End = end });
        }
        db.SaveChanges();
    }

    public static List<TimeRow> Timesheet(AppDb db, DateTime from, DateTime to)
    {
        var names = db.Staff.ToDictionary(s => s.Id, s => s.Name);
        return db.TimeEntries.AsNoTracking().Where(e => e.In >= from.Date && e.In < to.Date.AddDays(1)).OrderByDescending(e => e.In).ToList()
            .Select(e => new TimeRow(e, names.GetValueOrDefault(e.StaffId, "?"))).ToList();
    }

    public static void SaveTime(AppDb db, Staff me, int? id, int staffId, DateTime @in, DateTime? @out)
    {
        me.Require(Perm.Admin);
        if (@out != null && @out <= @in) throw new BusinessException("Giờ ra phải sau giờ vào");
        var e = id == null ? new TimeEntry { StaffId = staffId } : db.TimeEntries.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        e.In = @in; e.Out = @out;
        if (id == null) db.TimeEntries.Add(e);
        db.SaveChanges();
    }

    public static void DeleteTime(AppDb db, Staff me, int id)
    {
        me.Require(Perm.Admin);
        var e = db.TimeEntries.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        db.TimeEntries.Remove(e); db.SaveChanges();
    }
}

/// <summary>Sổ chi phí cố định hàng tháng và chi phát sinh.</summary>
public static class ExpenseService
{
    public static (List<Expense> fixedList, List<Expense> extra, int days) Month(AppDb db, DateTime month)
    {
        var m = new DateTime(month.Year, month.Month, 1);
        return (db.Expenses.AsNoTracking().Where(x => x.Kind == "fixed").OrderByDescending(x => x.Active).ThenBy(x => x.Id).ToList(),
            db.Expenses.AsNoTracking().Where(x => x.Kind == "extra" && x.Date >= m && x.Date < m.AddMonths(1)).OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).ToList(),
            DateTime.DaysInMonth(m.Year, m.Month));
    }

    public static int Save(AppDb db, Staff me, int? id, Expense r)
    {
        me.Require(Perm.Admin);
        if (string.IsNullOrWhiteSpace(r.Name)) throw new BusinessException("Nhập nội dung khoản chi");
        if (r.Amount <= 0) throw new BusinessException("Nhập số tiền");
        var e = id == null ? new Expense { ByName = me.Name } : db.Expenses.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        e.Kind = r.Kind == "fixed" ? "fixed" : "extra"; e.Name = r.Name.Trim(); e.Group = (r.Group ?? "").Trim(); e.Amount = r.Amount;
        e.How = r.How ?? ""; e.Source = r.Source ?? ""; e.Active = r.Active; e.Date = r.Date.Date;
        if (id == null) db.Expenses.Add(e);
        db.SaveChanges();
        return e.Id;
    }

    public static void Delete(AppDb db, Staff me, int id)
    {
        me.Require(Perm.Admin);
        var e = db.Expenses.Find(id) ?? throw new BusinessException("Không tìm thấy", 404);
        db.Expenses.Remove(e); db.SaveChanges();
    }
}
