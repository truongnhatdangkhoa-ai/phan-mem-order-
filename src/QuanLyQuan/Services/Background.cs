using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;
using QuanLyQuan.Data;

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

public class BackupService : BackgroundService
{
    readonly IServiceProvider _sp;
    public BackupService(IServiceProvider sp) { _sp = sp; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromMinutes(5), stop); } catch { return; }
            try
            {
                using var scope = _sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDb>();
                var s = await db.GetSettings();
                var now = DateTime.Now;
                if (now.Hour >= s.BackupHour && (s.LastBackup == null || s.LastBackup.Value.Date < now.Date))
                {
                    Backup.Run(scope.ServiceProvider.GetRequiredService<AppPaths>());
                    s.LastBackup = now;
                    await db.SaveChangesAsync(stop);
                }
            }
            catch { /* thử lại lần sau */ }
        }
    }
}

public static class Backup
{
    public static string Run(AppPaths paths)
    {
        var dir = Path.Combine(paths.DataDir, "backups");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"quan-{DateTime.Now:yyyyMMdd-HHmmss}.db");
        using (var src = new SqliteConnection($"Data Source={paths.DbPath}"))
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
