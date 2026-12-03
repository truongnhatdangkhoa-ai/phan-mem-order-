using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;

namespace QuanLyQuan.Services;

/// <summary>Khách bấm "Gọi nhân viên" trên điện thoại.</summary>
public class CallBell
{
    public record Call(int Id, string TableName, DateTime Time, string Note);
    readonly ConcurrentDictionary<int, Call> _calls = new();
    int _next;
    public void Ring(string table, string note) { var id = Interlocked.Increment(ref _next); _calls[id] = new Call(id, table, DateTime.Now, note); }
    public IEnumerable<Call> All() => _calls.Values.Where(c => c.Time > DateTime.Now.AddHours(-2)).OrderBy(c => c.Time);
    public void Done(int id) => _calls.TryRemove(id, out _);
}

public static class Backup
{
    public static string Run(string dataDir, string dbPath)
    {
        var dir = Path.Combine(dataDir, "backups");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"quan-{DateTime.Now:yyyyMMdd-HHmmss}.db");
        using (var src = new SqliteConnection($"Data Source={dbPath}"))
        using (var dst = new SqliteConnection($"Data Source={file}"))
        {
            src.Open(); dst.Open();
            src.BackupDatabase(dst);
        }
        SqliteConnection.ClearAllPools();
        // giữ 30 bản gần nhất
        foreach (var old in new DirectoryInfo(dir).GetFiles("quan-*.db").OrderByDescending(f => f.Name).Skip(30)) old.Delete();
        return file;
    }
}
