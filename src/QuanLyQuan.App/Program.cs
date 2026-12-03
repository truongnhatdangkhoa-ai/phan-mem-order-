using System.Globalization;
using Avalonia;

namespace QuanLyQuan.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var vi = CultureInfo.GetCultureInfo("vi-VN");
        CultureInfo.DefaultThreadCurrentCulture = vi; CultureInfo.DefaultThreadCurrentUICulture = vi;
        CultureInfo.CurrentCulture = vi; CultureInfo.CurrentUICulture = vi;
        if (args.Contains("--tu-kiem")) return SelfTest.Run();
        AppDomain.CurrentDomain.UnhandledException += (_, e) => App.LogError(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { App.LogError(e.Exception); e.SetObserved(); };
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
