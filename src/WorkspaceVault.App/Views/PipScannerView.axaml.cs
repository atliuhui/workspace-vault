using System.Diagnostics;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using WorkspaceVault.App.ViewModels.Scanners;

namespace WorkspaceVault.App.Views;

public partial class PipScannerView : UserControl
{
    public PipScannerView()
    {
        InitializeComponent();
        DataContext = new PipScannerViewModel();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private PipScannerViewModel? Vm => DataContext as PipScannerViewModel;

    private async void OnScanClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is null) return;
        await Vm.ScanAsync();
    }

    private void OnReloadClick(object? sender, RoutedEventArgs e) => Vm?.LoadConfig();

    private async void OnAddEntryClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is null) return;
        var picked = await DialogHelpers.PromptForNamedCommandAsync(
            "Add Pip scan entry",
            "Give this python environment a name (used as the CSV filename). Leave 'Command' blank to auto-resolve `python` on PATH; set it to pin a specific interpreter.");
        if (picked is not { } entry) return;
        Vm.AddEntry(entry.Name, entry.Command);
    }

    private void OnRemoveEntryClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is null || EntryFrom(sender) is not { } entry) return;
        if (!entry.IsPendingDelete)
        {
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

    private static PipEntryViewModel? EntryFrom(object? sender)
        => (sender as Control)?.DataContext as PipEntryViewModel;
}
