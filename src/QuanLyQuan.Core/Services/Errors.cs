using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;

namespace QuanLyQuan.Services;

/// <summary>Lỗi nghiệp vụ: lời nhắn hiện thẳng cho người dùng.</summary>
public class BusinessException : Exception
{
    public int Status { get; }
    public BusinessException(string msg, int status = 400) : base(msg) { Status = status; }
}

public static class Security
{
    public static bool Has(this Staff s, int perm) => (s.Perms & perm) != 0;

    /// <summary>Tìm nhân viên đang làm theo mã PIN.</summary>
    public static Staff? ByPin(AppDb db, string? pin)
    {
        if (string.IsNullOrWhiteSpace(pin)) return null;
        var h = AppDb.HashPin(pin);
        return db.Staff.FirstOrDefault(x => x.PinHash == h && x.Active);
    }

    public static void Require(this Staff s, int perm)
    {
        if (!s.Has(perm)) throw new BusinessException("Bạn không có quyền làm việc này", 403);
    }
}
