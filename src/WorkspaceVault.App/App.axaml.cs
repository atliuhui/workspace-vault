using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using FluentIcons.Common;
using WorkspaceVault.App.Services;
using WorkspaceVault.App.ViewModels;
using WorkspaceVault.Core.Clipboard;
using WorkspaceVault.Core.Config;

namespace WorkspaceVault.App;

public partial class App : Application
{
    public static bool IsShuttingDown { get; private set; }

    private static ClipStore? s_clipStore;
    private static ClipboardWatcher? s_clipWatcher;

    public static ClipboardViewModel? ClipboardVm { get; private set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            InitClipboardCore();

            var appIcon = IconRenderer.RenderSymbol(Symbol.DocumentFolder, IconVariant.Color, 64);

            var window = new MainWindow { Icon = appIcon };
            window.Opened += (_, _) => StartClipboardWatcher(window.Clipboard);
            desktop.MainWindow = window;
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var trayIcon = new TrayIcon
            {
                Icon = appIcon,
                ToolTipText = "Workspace Vault",
                Menu = new NativeMenu
                {
                    Items =
                    {
                        BuildMenuItem("Show", (_, _) => ShowMainWindow()),
                        BuildMenuItem("Quit", (_, _) => Quit()),
                    },
                },
            };
            trayIcon.Clicked += (_, _) => ShowMainWindow();

            TrayIcon.SetIcons(this, new TrayIcons { trayIcon });
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Called by ClipboardView when the user toggles the pause button.</summary>
    public static void ToggleClipboardWatcher(bool running)
    {
        if (s_clipWatcher is null) return;
        if (running) s_clipWatcher.Start();
        else s_clipWatcher.Stop();
    }

    private static void InitClipboardCore()
    {
        var config = WvConfigLoader.LoadOrDefault();
        s_clipStore = new ClipStore(config.Clipboard);
        s_clipStore.PruneAutoSave();
    }

    private static void StartClipboardWatcher(IClipboard? clipboard)
    {
        if (clipboard is null || s_clipStore is null || s_clipWatcher is not null)
            return;

        ClipboardVm = new ClipboardViewModel(s_clipStore, clipboard);
        s_clipWatcher = new ClipboardWatcher(clipboard, s_clipStore);
        s_clipWatcher.ItemSaved += item =>
            Dispatcher.UIThread.Post(() => ClipboardVm?.OnItemSaved(item));
        s_clipWatcher.Start();

        MainWindow.AttachClipboardVm(ClipboardVm);
    }

    private static NativeMenuItem BuildMenuItem(string header, EventHandler handler)
    {
        var item = new NativeMenuItem(header);
        item.Click += handler;
        return item;
    }

    private static void ShowMainWindow()
    {
        if (Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            && desktop.MainWindow is { } win)
        {
            win.Show();
            win.WindowState = WindowState.Normal;
            win.Activate();
        }
    }

    private static void Quit()
    {
        IsShuttingDown = true;
        s_clipWatcher?.Dispose();
        if (Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }
}
