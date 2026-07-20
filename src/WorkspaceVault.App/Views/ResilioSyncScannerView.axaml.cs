using System.Diagnostics;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using WorkspaceVault.App.ViewModels.Scanners;

namespace WorkspaceVault.App.Views;

public partial class ResilioSyncScannerView : UserControl
{
    public ResilioSyncScannerView()
    {
        InitializeComponent();
        DataContext = new ResilioSyncScannerViewModel();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private ResilioSyncScannerViewModel? Vm => DataContext as ResilioSyncScannerViewModel;

    private async void OnScanClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is null) return;
        await Vm.ScanAsync();
    }

    private void OnReloadClick(object? sender, RoutedEventArgs e) => Vm?.LoadConfig();

    private async void OnAddEntryClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is null) return;
        var picked = await DialogHelpers.PromptForPathAsync(
            "Add ResilioSync scan entry",
            "Enter the absolute path of a directory containing Resilio Sync folders.",
            initialValue: $"{WorkspaceVault.Core.Utils.PathVars.HomeToken}/syncs");
        if (string.IsNullOrWhiteSpace(picked)) return;
        if (!Directory.Exists(WorkspaceVault.Core.Utils.PathVars.Expand(picked)))
        {
            Vm.LoadConfig();
            return;
        }
        Vm.AddEntry(picked);
    }

    private void OnRevealEntryClick(object? sender, RoutedEventArgs e)
    {
        if (EntryFrom(sender) is not { } entry) return;
        try { Process.Start(new ProcessStartInfo(WorkspaceVault.Core.Utils.PathVars.Expand(entry.Path)) { UseShellExecute = true }); }
        catch { }
    }

    private void OnRemoveEntryClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is null || EntryFrom(sender) is not { } entry) return;
        if (!entry.IsPendingDelete)
        {
            // First click: arm and clear armed state on siblings.
            foreach (var other in Vm.Entries)
                if (!ReferenceEquals(other, entry)) other.IsPendingDelete = false;
            entry.IsPendingDelete = true;
            return;
        }
        entry.IsPendingDelete = false;
        Vm.RemoveEntry(entry);
    }

    private void OnRevealOutputClick(object? sender, RoutedEventArgs e)
    {
        var path = Vm?.OutputPath;
        if (string.IsNullOrEmpty(path)) return;
        var dir = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(dir)) return;
        try { Directory.CreateDirectory(dir); } catch { }
        try { Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); }
        catch { }
    }

    private static ResilioSyncEntryViewModel? EntryFrom(object? sender)
        => (sender as Control)?.DataContext as ResilioSyncEntryViewModel;
}



