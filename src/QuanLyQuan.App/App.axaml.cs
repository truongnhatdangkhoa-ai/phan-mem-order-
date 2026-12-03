using System.Net.Sockets;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using QuanLyQuan.Data;
using QuanLyQuan.Server;
using QuanLyQuan.Services;

namespace QuanLyQuan.App;

public partial class App : Application
{
    /// <summary>Nhân viên đang đăng nhập.</summary>
    public static Staff Me { get; set; } = null!;
    public static int PhonePort { get; private set; }
    public static string PhoneError { get; private set; } = "";
    static Microsoft.AspNetCore.Builder.WebApplication? _web;
    static Timer? _backupTimer;
    static Mutex? _single;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public static string DefaultDataDir()
    {
        var env = Environment.GetEnvironmentVariable("QLQ_DATA");
        return string.IsNullOrWhiteSpace(env) ? Path.Combine(AppContext.BaseDirectory, "data") : env;
    }

    /// <summary>Mở dữ liệu SQLite + chạy máy chủ nhỏ cho điện thoại khách.</summary>
    public static void InitServices(string dataDir, bool startPhoneServer = true)
    {
        Store.Init(dataDir);
        if (startPhoneServer) StartPhoneServer();
        _backupTimer = new Timer(_ => AutoBackup(), null, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10));
    }

    static void StartPhoneServer()
    {
        var portFile = Path.Combine(Store.DataDir, "port.txt");
        int port = 5000;
        if (int.TryParse(Environment.GetEnvironmentVariable("QLQ_PORT"), out var envPort)) port = envPort;
        else if (File.Exists(portFile) && int.TryParse(File.ReadAllText(portFile).Trim(), out var fp)) port = fp;
        if (!PortFree(port)) port = Enumerable.Range(port + 1, 50).FirstOrDefault(PortFree, port);
        try { File.WriteAllText(portFile, port.ToString()); } catch { }
        Net.Port = port; PhonePort = port;
        try
        {
            _web = PhoneServer.Build(port);
            _web.StartAsync().GetAwaiter().GetResult();
        }
        catch (Exception e)
        {
            PhoneError = "Không mở được cổng " + port + " cho điện thoại: " + e.Message;
            LogError(e);
        }
    }

    public static bool PortFree(int port)
    {
        try { var l = new TcpListener(System.Net.IPAddress.Any, port); l.Start(); l.Stop(); return true; } catch { return false; }
    }

    static void AutoBackup()
    {
        try
        {
            using var db = Store.Open();
            var s = db.GetSettings();
            var now = DateTime.Now;
            if (now.Hour >= s.BackupHour && (s.LastBackup == null || s.LastBackup.Value.Date < now.Date))
            {
                Store.RunBackup();
                s.LastBackup = now; db.SaveChanges();
            }
        }
        catch (Exception e) { LogError(e); }
    }

    public static void LogError(Exception? e)
    {
        if (e == null || Store.DataDir == "") return;
        try { File.AppendAllText(Path.Combine(Store.DataDir, "loi.log"), $"[{DateTime.Now:dd/MM/yyyy HH:mm:ss}] {e}\n\n"); } catch { }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var dataDir = DefaultDataDir();
            _single = new Mutex(true, "QuanLyQuan-" + Math.Abs(dataDir.ToLowerInvariant().GetHashCode()), out var first);
            if (!first)
            {
                var w = new Window { Title = "Quản Lý Quán", Width = 420, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = new TextBlock { Text = "Phần mềm Quản Lý Quán đang mở rồi (xem trên thanh tác vụ).", Margin = new Thickness(24), TextWrapping = Avalonia.Media.TextWrapping.Wrap } };
                w.Closed += (_, _) => desktop.Shutdown();
                desktop.MainWindow = w; w.Show();
                base.OnFrameworkInitializationCompleted();
                return;
            }
            try { InitServices(dataDir); }
            catch (Exception e)
            {
                LogError(e);
                var w = new Window { Title = "Lỗi mở dữ liệu", Width = 520, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = new TextBlock { Text = "Không mở được dữ liệu ở " + dataDir + "\n\n" + e.Message, Margin = new Thickness(24), TextWrapping = Avalonia.Media.TextWrapping.Wrap } };
                w.Closed += (_, _) => desktop.Shutdown();
                desktop.MainWindow = w; w.Show();
                base.OnFrameworkInitializationCompleted();
                return;
            }
            ShowLogin(desktop);
            desktop.ShutdownRequested += (_, _) => { try { _web?.StopAsync().Wait(2000); } catch { } };
        }
        base.OnFrameworkInitializationCompleted();
    }

    public static void ShowLogin(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var login = new LoginWindow();
        login.LoggedIn += staff =>
        {
            Me = staff;
            var main = new MainWindow();
            main.Closed += (_, _) => { if (!main.LoggingOut) desktop.Shutdown(); };
            main.LoggedOut += () => ShowLogin(desktop);
            desktop.MainWindow = main;
            main.Show();
            login.Close();
        };
        login.Closed += (_, _) => { if (Me == null || desktop.MainWindow == login) desktop.Shutdown(); };
        desktop.MainWindow = login;
        login.Show();
    }

    public static void Ui(Action a) => Dispatcher.UIThread.Post(a);
}
