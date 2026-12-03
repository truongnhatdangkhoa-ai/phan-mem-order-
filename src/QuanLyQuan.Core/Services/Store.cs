using Microsoft.EntityFrameworkCore;
using QuanLyQuan.Data;

namespace QuanLyQuan.Services;

/// <summary>Nơi lưu dữ liệu (SQLite) – mở một AppDb mới cho mỗi thao tác.</summary>
public static class Store
{
    public static string DataDir { get; private set; } = "";
    public static string DbPath { get; private set; } = "";
    static DbContextOptions<AppDb>? _opts;

    public static void Init(string dataDir, bool seed = true)
    {
        DataDir = dataDir;
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(Path.Combine(dataDir, "images"));
        Directory.CreateDirectory(Path.Combine(dataDir, "backups"));
        DbPath = Path.Combine(dataDir, "quan.db");
        _opts = new DbContextOptionsBuilder<AppDb>().UseSqlite($"Data Source={DbPath}").Options;
        using var db = Open();
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
        SchemaUpgrade.Run(db);
        if (seed) Seed.Run(db);
    }

    public static DbContextOptions<AppDb> Options => _opts ?? throw new InvalidOperationException("Chưa khởi tạo dữ liệu");
    public static AppDb Open() => new(Options);

    public static T Use<T>(Func<AppDb, T> f) { using var db = Open(); return f(db); }
    public static void Use(Action<AppDb> f) { using var db = Open(); f(db); }

    public static string ImagesDir => Path.Combine(DataDir, "images");
    public static string RunBackup() => Backup.Run(DataDir, DbPath);
}

/// <summary>Thêm cột mới vào file dữ liệu cũ khi nâng cấp phần mềm (không mất dữ liệu).</summary>
public static class SchemaUpgrade
{
    public static void Run(AppDb db)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open) conn.Open();
        foreach (var et in db.Model.GetEntityTypes())
        {
            var table = et.GetTableName();
            if (table == null) continue;
            var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $"PRAGMA table_info(\"{table}\")";
                using var r = cmd.ExecuteReader();
                while (r.Read()) cols.Add(r.GetString(1));
            }
            if (cols.Count == 0) continue;
            foreach (var p in et.GetProperties())
            {
                var col = p.GetColumnName();
                if (cols.Contains(col)) continue;
                var clr = Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType;
                var nullable = p.IsNullable;
                string type = clr == typeof(string) ? "TEXT" : clr == typeof(double) || clr == typeof(float) ? "REAL" : clr == typeof(DateTime) ? "TEXT" : "INTEGER";
                string def = nullable ? "" : clr == typeof(string) ? " NOT NULL DEFAULT ''" : clr == typeof(bool) && p.Name is "AutoPrintKitchen" ? " NOT NULL DEFAULT 1" : clr == typeof(DateTime) ? " NOT NULL DEFAULT '0001-01-01 00:00:00'" : " NOT NULL DEFAULT 0";
                using var alter = conn.CreateCommand();
                alter.CommandText = $"ALTER TABLE \"{table}\" ADD COLUMN \"{col}\" {type}{def}";
                alter.ExecuteNonQuery();
            }
        }
    }
}
