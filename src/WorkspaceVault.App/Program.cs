using Avalonia;
using System;
using WorkspaceVault.Core.Config;
using WorkspaceVault.Core.Logging;

namespace WorkspaceVault.App;

class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        AppLog.Init();
        AppLog.Info("Program", $"Startup. args=[{string.Join(' ', args)}] pid={Environment.ProcessId}");

        if (WvConfigLoader.EnsureDefaultExists())
            AppLog.Info("Program", $"Created starter config at {WvConfigLoader.DefaultPath}");

        AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
            AppLog.Debug("FirstChance", $"{e.Exception.GetType().Name}: {e.Exception.Message}");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            AppLog.Error("AppDomain", $"IsTerminating={e.IsTerminating}", e.ExceptionObject as Exception);
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            AppLog.Error("TaskScheduler", "UnobservedTaskException", e.Exception);
            e.SetObserved();
        };

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            AppLog.Info("Program", "Shutdown (normal).");
        }
        catch (Exception ex)
        {
            AppLog.Error("Program", "Startup/runtime crash.", ex);
            throw;
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .LogToTrace();
}
