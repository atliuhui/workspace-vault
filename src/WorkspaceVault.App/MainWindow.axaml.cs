using System.Collections.Generic;
using Avalonia.Controls;
using FluentAvalonia.UI.Controls;
using WorkspaceVault.App.ViewModels;
using WorkspaceVault.App.Views;

namespace WorkspaceVault.App;

public partial class MainWindow : Window
{
    private static ClipboardView? s_clipboardView;

    private readonly Dictionary<string, Control> _pages;

    public MainWindow()
    {
        InitializeComponent();

        _pages = new Dictionary<string, Control>
        {
            ["vaults"]           = new VaultsView(),
            ["clipboard"]        = s_clipboardView = new ClipboardView(),
            ["scanner:gitrepo"]  = new GitRepoScannerView(),
            ["scanner:resilio"]  = new ResilioSyncScannerView(),
            ["scanner:pip"]      = new PipScannerView(),
            ["scanner:npm"]      = new NpmScannerView(),
            ["scanner:scoop"]    = new ScoopScannerView(),
            ["scanner:winget"]   = new WingetScannerView(),
            ["scanner:msstore"]  = new MsStoreScannerView(),
            ["scanner:macstore"] = MakeScanner("MacStore scanner",      "mas list",                                                 "Documents/MacStore/<name>.csv"),
            ["scanner:cask"]     = MakeScanner("Cask scanner",          "brew list --cask --versions",                              "Documents/Cask/<name>.csv"),
            ["scanner:brew"]     = MakeScanner("Homebrew scanner",      "brew list --formula --versions",                           "Documents/Homebrew/<name>.csv"),
        };

        // README specifies Clipboard as the default startup tab (most-used surface).
        Nav.SelectedItem = Nav.MenuItems[1];
    }

    internal static void AttachClipboardVm(ClipboardViewModel vm)
    {
        if (s_clipboardView is not null)
            s_clipboardView.DataContext = vm;
    }

    private static ScannerPageView MakeScanner(string title, string description, string outputPath) => new()
    {
        Title = title,
        Description = description,
        OutputPath = outputPath,
    };

    private void OnNavSelectionChanged(object? sender, FANavigationViewSelectionChangedEventArgs e)
    {
        if (e.SelectedItem is FANavigationViewItem { Tag: string tag } && _pages.TryGetValue(tag, out var page))
        {
            ContentHost.Content = page;
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!App.IsShuttingDown)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }
}
